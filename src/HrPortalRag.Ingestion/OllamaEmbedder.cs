namespace HrPortalRag.Ingestion;

using System.Net.Http.Json;
using System.Text.Json.Serialization;

class OllamaEmbedder(HttpClient httpClient, OllamaSettings settings)
{
    public async Task<float[]> EmbedAsync(string text)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"{settings.BaseUrl}/api/embeddings",
            new { model = settings.EmbeddingModel, prompt = text }
        );
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<OllamaEmbeddingResponse>();
        return result!.Embedding;
    }

    private record OllamaEmbeddingResponse(
        [property: JsonPropertyName("embedding")] float[] Embedding
    );
}
