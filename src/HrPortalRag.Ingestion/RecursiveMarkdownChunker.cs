namespace HrPortalRag.Ingestion;

static class RecursiveMarkdownChunker
{
    private static readonly string[] Separators =
    [
        "\n# ",
        "\n## ",
        "\n### ",
        "\n- ",
        "\n\n",
        ". ",
        "\n",
    ];

    public static List<Chunk> ChunkDirectory(string docsPath, ChunkingSettings settings)
    {
        var chunks = new List<Chunk>();

        foreach (var file in Directory.GetFiles(docsPath, "*.md").OrderBy(f => f))
        {
            var fileName = Path.GetFileName(file);
            var content = File.ReadAllText(file).ReplaceLineEndings("\n");
            var chunkIndex = 0;

            var rawChunks = RecursiveSplit(content, settings.MaxChunkLength, 0);
            var withOverlap = ApplyOverlap(rawChunks, settings.OverlapLength);

            foreach (var text in withOverlap)
            {
                if (string.IsNullOrWhiteSpace(text)) continue;

                var sectionTitle = ExtractSectionTitle(text);
                var fullText = $"[Source: {fileName}]\n{text.Trim()}";

                chunks.Add(new Chunk($"{fileName}_{chunkIndex}", fullText, fileName, sectionTitle));
                chunkIndex++;
            }
        }

        return chunks;
    }

    private static List<string> RecursiveSplit(string text, int maxLength, int separatorIndex)
    {
        if (text.Length <= maxLength)
            return [text];

        if (separatorIndex >= Separators.Length)
            return CharacterSplit(text, maxLength);

        var separator = Separators[separatorIndex];
        var parts = SplitKeepingSeparator(text, separator);

        if (parts.Count <= 1)
            return RecursiveSplit(text, maxLength, separatorIndex + 1);

        var result = new List<string>();
        var current = "";

        foreach (var part in parts)
        {
            if (current.Length + part.Length <= maxLength)
            {
                current += part;
            }
            else
            {
                if (current.Length > 0)
                {
                    result.AddRange(RecursiveSplit(current, maxLength, separatorIndex + 1));
                }
                current = part;
            }
        }

        if (current.Length > 0)
        {
            result.AddRange(RecursiveSplit(current, maxLength, separatorIndex + 1));
        }

        return result;
    }

    private static List<string> SplitKeepingSeparator(string text, string separator)
    {
        var parts = new List<string>();
        int start = 0;

        while (start < text.Length)
        {
            int idx = text.IndexOf(separator, start + 1, StringComparison.Ordinal);
            if (idx < 0)
            {
                parts.Add(text[start..]);
                break;
            }

            parts.Add(text[start..idx]);
            start = idx;
        }

        return parts;
    }

    private static string ExtractSectionTitle(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith('#'))
                return trimmed.TrimStart('#', ' ');
        }
        return lines.Length > 0 ? lines[0].Trim()[..Math.Min(lines[0].Trim().Length, 60)] : "Unknown";
    }

    private static List<string> CharacterSplit(string text, int maxLength)
    {
        var result = new List<string>();
        for (int i = 0; i < text.Length; i += maxLength)
            result.Add(text[i..Math.Min(i + maxLength, text.Length)]);
        return result;
    }

    private static List<string> ApplyOverlap(List<string> chunks, int overlapLength)
    {
        if (overlapLength <= 0 || chunks.Count <= 1)
            return chunks;

        var result = new List<string>(chunks.Count);
        for (int i = 0; i < chunks.Count; i++)
        {
            if (i == 0)
            {
                result.Add(chunks[i]);
                continue;
            }

            var prev = chunks[i - 1];
            var overlapText = prev[Math.Max(0, prev.Length - overlapLength)..];
            result.Add(overlapText + chunks[i]);
        }

        return result;
    }
}
