namespace HrPortalRag.Ingestion;

static class MarkdownChunker
{
    public static List<Chunk> ChunkDirectory(string docsPath, ChunkingSettings settings)
    {
        var chunks = new List<Chunk>();

        foreach (var file in Directory.GetFiles(docsPath, "*.md").OrderBy(f => f))
        {
            var fileName = Path.GetFileName(file);
            var content = File.ReadAllText(file).ReplaceLineEndings("\n");
            var chunkIndex = 0;

            // Split on H2 headers. parts[0] is the H1 intro; parts[1+] are ## sections.
            var rawParts = content.Split("\n## ", StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < rawParts.Length; i++)
            {
                var part = rawParts[i].Trim();
                if (string.IsNullOrWhiteSpace(part)) continue;

                // Restore the ## prefix for H2 sections (not the H1 intro)
                var sectionText = i == 0 ? part : $"## {part}";

                // First line is the section title
                var firstLine = sectionText.Split('\n')[0];
                var sectionTitle = firstLine.TrimStart('#', ' ');

                // Prepend source file context so the LLM knows where the answer came from
                var fullText = $"[Source: {fileName}]\n{sectionText}";

                if (fullText.Length <= settings.MaxChunkLength)
                {
                    chunks.Add(new Chunk($"{fileName}_{chunkIndex}", fullText, fileName, sectionTitle));
                    chunkIndex++;
                }
                else
                {
                    var subChunks = SlidingWindowSplit(fullText, fileName, sectionTitle, chunkIndex, settings);
                    chunks.AddRange(subChunks);
                    chunkIndex += subChunks.Count;
                }
            }
        }

        return chunks;
    }

    private static List<Chunk> SlidingWindowSplit(
        string text, string fileName, string sectionTitle, int startIndex, ChunkingSettings settings)
    {
        var result = new List<Chunk>();
        int start = 0;
        int index = startIndex;

        while (start < text.Length)
        {
            int end = Math.Min(start + settings.MaxChunkLength, text.Length);
            result.Add(new Chunk($"{fileName}_{index}", text[start..end], fileName, sectionTitle));
            index++;

            if (end == text.Length) break;
            start += settings.MaxChunkLength - settings.OverlapLength;
        }

        return result;
    }
}
