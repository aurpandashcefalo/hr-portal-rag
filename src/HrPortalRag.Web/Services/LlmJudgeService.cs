namespace HrPortalRag.Web.Services;

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

public partial class LlmJudgeService(IHttpClientFactory httpClientFactory, IOptions<OllamaSettings> options)
{
    private readonly OllamaSettings _settings = options.Value;

    public record JudgeScores(double Faithfulness, double Relevance, double Completeness, double Conciseness);

    public async Task<JudgeScores> ScoreAsync(
        string question, string referenceAnswer, string generatedAnswer,
        CancellationToken ct = default)
    {
        var prompt = $$"""
            You are a STRICT and CRITICAL judge evaluating a RAG system's answer quality. You must be harsh — most answers deserve 2-3, not 4-5. A score of 5 is exceptional and rare.

            Score the Generated Answer against the Reference Answer on these 4 metrics (1-5 scale):

            1. Faithfulness (1-5): Does the answer contain ONLY facts from the reference? Any hallucinated detail = 1-2. Minor extrapolation = 3.
            2. Relevance (1-5): Does it directly answer the question? Partially relevant = 2-3. Off-topic filler = 1.
            3. Completeness (1-5): Does it cover ALL key points from the reference? Missing any key point = 3 or below. Only partial coverage = 2.
            4. Conciseness (1-5): Is every sentence necessary? Any filler, repetition, or unnecessary preamble = 3 or below.

            Scoring guide:
            - 1 = Completely wrong or missing
            - 2 = Major issues, barely acceptable
            - 3 = Average, has notable gaps or problems
            - 4 = Good with minor issues
            - 5 = Near perfect (RARE — most answers are NOT 5)

            Question: {{question}}

            Reference Answer: {{referenceAnswer}}

            Generated Answer: {{generatedAnswer}}

            Respond with ONLY a JSON object, no explanation:
            {"faithfulness": N, "relevance": N, "completeness": N, "conciseness": N}
            """;

        var http = httpClientFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(120);

        var response = await http.PostAsJsonAsync(
            $"{_settings.BaseUrl}/api/generate",
            new
            {
                model = _settings.JudgeModel,
                prompt,
                stream = false,
                options = new { temperature = 0.0, num_predict = 500 }
            }, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<JudgeResponse>(ct);
        return ParseScores(result!.Response);
    }

    private static JudgeScores ParseScores(string raw)
    {
        raw = StripThinkBlocks(raw);

        var match = JsonPattern().Match(raw);
        if (match.Success)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<RawScores>(match.Value);
                if (parsed is not null)
                    return new JudgeScores(
                        Clamp(parsed.Faithfulness), Clamp(parsed.Relevance),
                        Clamp(parsed.Completeness), Clamp(parsed.Conciseness));
            }
            catch (JsonException) { }
        }

        return new JudgeScores(3, 3, 3, 3);
    }

    private static double Clamp(double v) => Math.Clamp(v, 1, 5);

    private static string StripThinkBlocks(string text)
    {
        while (true)
        {
            var open = text.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
            if (open < 0) break;
            var close = text.IndexOf("</think>", open, StringComparison.OrdinalIgnoreCase);
            if (close < 0) break;
            text = string.Concat(text.AsSpan(0, open), text.AsSpan(close + "</think>".Length));
        }
        return text.Trim();
    }

    [GeneratedRegex(@"\{[^{}]*\}", RegexOptions.Singleline)]
    private static partial Regex JsonPattern();

    private record RawScores(
        [property: JsonPropertyName("faithfulness")] double Faithfulness,
        [property: JsonPropertyName("relevance")] double Relevance,
        [property: JsonPropertyName("completeness")] double Completeness,
        [property: JsonPropertyName("conciseness")] double Conciseness);

    private record JudgeResponse(
        [property: JsonPropertyName("response")] string Response);
}
