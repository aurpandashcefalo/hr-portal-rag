namespace HrPortalRag.Web.Services;

using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

public class OllamaClient(HttpClient httpClient, IOptions<OllamaSettings> options)
{
    private readonly OllamaSettings _settings = options.Value;

    public async Task<float[]> EmbedAsync(string text)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"{_settings.BaseUrl}/api/embeddings",
            new { model = _settings.EmbeddingModel, prompt = text }
        );
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>();
        return result!.Embedding;
    }

    public async IAsyncEnumerable<string> GenerateStreamAsync(
        string prompt,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_settings.BaseUrl}/api/generate")
        {
            Content = JsonContent.Create(new { model = _settings.GenerationModel, prompt, stream = true })
        };

        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        string? line;
        while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            var chunk = JsonSerializer.Deserialize<GenerateStreamChunk>(line);
            if (chunk?.Response is { Length: > 0 } token)
                yield return token;

            if (chunk?.Done == true) break;
        }
    }

    private record EmbeddingResponse(
        [property: JsonPropertyName("embedding")] float[] Embedding
    );

    private record GenerateStreamChunk(
        [property: JsonPropertyName("response")] string Response,
        [property: JsonPropertyName("done")] bool Done
    );
}
