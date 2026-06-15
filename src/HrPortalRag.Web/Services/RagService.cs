namespace HrPortalRag.Web.Services;

using System.Text;
using Microsoft.Extensions.Options;

public class RagService(OllamaClient ollama, ChromaQueryClient chroma, IOptions<RagSettings> options)
{
    private readonly RagSettings _settings = options.Value;

    public async IAsyncEnumerable<string> AskStreamAsync(string question)
    {
        var questionVector = await ollama.EmbedAsync(question);
        var chunks = await chroma.QueryAsync(questionVector, _settings.TopK);

        var context = string.Join("\n\n---\n\n", chunks);
        var prompt = $"""
            You are an HR Portal API documentation assistant. Answer ONLY what is asked — nothing more.

            Rules:
            - Use ONLY the context below. Never use outside knowledge.
            - If the answer is not in the context, respond with exactly: "I don't have information about that in the documentation."
            - Do NOT add preambles, restate the question, explain what you are about to do, or add closing remarks.
            - Do NOT add caveats or notes unless they are critical to correctness.
            - Format your response in Markdown. Use bullet points, numbered lists, and fenced code blocks where appropriate.

            Context:
            {context}

            Question: {question}
            Answer:
            """;

        await foreach (var token in FilterThinkBlocksAsync(ollama.GenerateStreamAsync(prompt)))
            yield return token;
    }

    // Strips <think>...</think> blocks emitted by reasoning models like qwen3.
    private static async IAsyncEnumerable<string> FilterThinkBlocksAsync(IAsyncEnumerable<string> source)
    {
        const string openTag = "<think>";
        const string closeTag = "</think>";
        var buffer = new StringBuilder();
        var inThink = false;

        await foreach (var token in source)
        {
            buffer.Append(token);

            process:
            var text = buffer.ToString();

            if (!inThink)
            {
                var openIdx = text.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
                if (openIdx < 0)
                {
                    // Guard against a partial opening tag sitting at the tail of the buffer.
                    var safeLen = Math.Max(0, text.Length - (openTag.Length - 1));
                    if (safeLen > 0)
                    {
                        yield return text[..safeLen];
                        buffer.Remove(0, safeLen);
                    }
                }
                else
                {
                    if (openIdx > 0) yield return text[..openIdx];
                    inThink = true;
                    buffer.Clear();
                    buffer.Append(text[(openIdx + openTag.Length)..]);
                    goto process;
                }
            }
            else
            {
                var closeIdx = text.IndexOf(closeTag, StringComparison.OrdinalIgnoreCase);
                if (closeIdx >= 0)
                {
                    inThink = false;
                    var after = text[(closeIdx + closeTag.Length)..].TrimStart('\n');
                    buffer.Clear();
                    buffer.Append(after);
                    goto process;
                }
                // Still inside <think> — keep buffering and discard.
            }
        }

        if (!inThink && buffer.Length > 0)
            yield return buffer.ToString();
    }
}
