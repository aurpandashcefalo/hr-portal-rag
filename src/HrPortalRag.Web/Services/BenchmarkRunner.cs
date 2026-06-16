namespace HrPortalRag.Web.Services;

using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HrPortalRag.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public class BenchmarkRunner(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    IOptions<OllamaSettings> ollamaOptions,
    IOptions<ChromaDbSettings> chromaOptions,
    ILogger<BenchmarkRunner> logger)
{
    private readonly OllamaSettings _ollama = ollamaOptions.Value;
    private readonly ChromaDbSettings _chroma = chromaOptions.Value;

    public async Task RunAsync(int runId, CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BenchmarkDbContext>();
        var judge = scope.ServiceProvider.GetRequiredService<LlmJudgeService>();

        var run = await db.BenchmarkRuns
            .Include(r => r.Configs)
            .FirstAsync(r => r.Id == runId, ct);

        var questions = await db.TestQuestions.ToListAsync(ct);

        run.Status = "Running";
        run.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var http = httpClientFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(600);

        try
        {
            for (int i = 0; i < run.Configs.Count; i++)
            {
                var config = run.Configs[i];

                if (!await CollectionExistsAsync(http, config.CollectionName, ct))
                {
                    logger.LogWarning("Skipping config {ConfigId}: collection {Collection} not found in ChromaDB",
                        config.Id, config.CollectionName);
                    run.CompletedConfigs = i + 1;
                    await db.SaveChangesAsync(ct);
                    continue;
                }

                foreach (var question in questions)
                {
                    ct.ThrowIfCancellationRequested();

                    var result = await RunSingleAsync(http, config, question, judge, ct);
                    db.BenchmarkResults.Add(result);
                }

                run.CompletedConfigs = i + 1;
                await db.SaveChangesAsync(ct);
            }

            run.Status = "Completed";
        }
        catch (OperationCanceledException)
        {
            run.Status = "Cancelled";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Benchmark run {RunId} failed", runId);
            run.Status = "Failed";
        }

        run.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<BenchmarkResult> RunSingleAsync(
        HttpClient http, BenchmarkConfig config, TestQuestion question,
        LlmJudgeService judge, CancellationToken ct)
    {
        var embedding = await EmbedAsync(http, question.Question, ct);
        var chunks = await QueryChromaAsync(http, config.CollectionName, embedding, config.TopK, ct);

        var context = string.Join("\n\n---\n\n", chunks);
        var prompt = $"""
            You are an HR Portal API documentation assistant. Answer ONLY what is asked — nothing more.

            Rules:
            - Use ONLY the context below. Never use outside knowledge.
            - If the answer is not in the context, respond with exactly: "I don't have information about that in the documentation."
            - Do NOT add preambles, restate the question, explain what you are about to do, or add closing remarks.

            Context:
            {context}

            Question: {question.Question}
            Answer:
            """;

        var sw = Stopwatch.StartNew();
        var genResult = await GenerateAsync(http, config.Model, prompt,
            config.Temperature, config.MaxTokens, ct);
        sw.Stop();

        var answer = StripThinkBlocks(genResult.Response);

        var scores = await judge.ScoreAsync(
            question.Question, question.ReferenceAnswer, answer, ct);

        return new BenchmarkResult
        {
            ConfigId = config.Id,
            QuestionId = question.Id,
            GeneratedAnswer = answer,
            RetrievedChunks = JsonSerializer.Serialize(chunks),
            Faithfulness = scores.Faithfulness,
            Relevance = scores.Relevance,
            Completeness = scores.Completeness,
            Conciseness = scores.Conciseness,
            LatencyFirstTokenMs = sw.ElapsedMilliseconds,
            LatencyTotalMs = sw.ElapsedMilliseconds,
            InputTokens = genResult.PromptEvalCount,
            OutputTokens = genResult.EvalCount
        };
    }

    private async Task<float[]> EmbedAsync(HttpClient http, string text, CancellationToken ct)
    {
        var response = await http.PostAsJsonAsync(
            $"{_ollama.BaseUrl}/api/embeddings",
            new { model = _ollama.EmbeddingModel, prompt = text }, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(ct);
        return result!.Embedding;
    }

    private async Task<GenerateResponse> GenerateAsync(
        HttpClient http, string model, string prompt,
        double temperature, int maxTokens, CancellationToken ct)
    {
        var response = await http.PostAsJsonAsync(
            $"{_ollama.BaseUrl}/api/generate",
            new
            {
                model,
                prompt,
                stream = false,
                options = new { temperature, num_predict = maxTokens }
            }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<GenerateResponse>(ct))!;
    }

    private async Task<bool> CollectionExistsAsync(HttpClient http, string collectionName, CancellationToken ct)
    {
        var url = $"{_chroma.BaseUrl}/api/v2/tenants/{_chroma.Tenant}/databases/{_chroma.Database}/collections/{collectionName}";
        var response = await http.GetAsync(url, ct);
        return response.IsSuccessStatusCode;
    }

    private async Task<List<string>> QueryChromaAsync(
        HttpClient http, string collectionName, float[] embedding,
        int topK, CancellationToken ct)
    {
        var baseUrl = $"{_chroma.BaseUrl}/api/v2/tenants/{_chroma.Tenant}/databases/{_chroma.Database}/collections";

        var colResponse = await http.GetAsync($"{baseUrl}/{collectionName}", ct);
        colResponse.EnsureSuccessStatusCode();
        var col = await colResponse.Content.ReadFromJsonAsync<ChromaCol>(ct);

        var queryResponse = await http.PostAsJsonAsync(
            $"{baseUrl}/{col!.Id}/query",
            new
            {
                query_embeddings = new[] { embedding },
                n_results = topK,
                include = new[] { "documents" }
            }, ct);
        queryResponse.EnsureSuccessStatusCode();
        var result = await queryResponse.Content.ReadFromJsonAsync<ChromaQueryResult>(ct);
        return result!.Documents[0];
    }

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

    private record EmbedResponse(
        [property: JsonPropertyName("embedding")] float[] Embedding);

    private record GenerateResponse(
        [property: JsonPropertyName("response")] string Response,
        [property: JsonPropertyName("prompt_eval_count")] int PromptEvalCount,
        [property: JsonPropertyName("eval_count")] int EvalCount);

    private record ChromaCol(
        [property: JsonPropertyName("id")] string Id);

    private record ChromaQueryResult(
        [property: JsonPropertyName("documents")] List<List<string>> Documents);
}
