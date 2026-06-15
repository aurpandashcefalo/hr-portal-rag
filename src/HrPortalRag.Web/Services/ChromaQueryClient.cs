namespace HrPortalRag.Web.Services;

using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

public class ChromaQueryClient(HttpClient httpClient, IOptions<ChromaDbSettings> options)
{
    private readonly ChromaDbSettings _settings = options.Value;
    private string? _collectionId;

    private string CollectionsUrl =>
        $"{_settings.BaseUrl}/api/v2/tenants/{_settings.Tenant}/databases/{_settings.Database}/collections";

    public async Task<List<string>> QueryAsync(float[] embedding, int topK)
    {
        var collectionId = await GetCollectionIdAsync();

        var response = await httpClient.PostAsJsonAsync(
            $"{CollectionsUrl}/{collectionId}/query",
            new
            {
                query_embeddings = new[] { embedding },
                n_results = topK,
                include = new[] { "documents", "metadatas" }
            }
        );
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ChromaQueryResult>();
        return result!.Documents[0];
    }

    private async Task<string> GetCollectionIdAsync()
    {
        if (_collectionId is not null) return _collectionId;

        var response = await httpClient.GetAsync($"{CollectionsUrl}/{_settings.CollectionName}");
        response.EnsureSuccessStatusCode();
        var collection = await response.Content.ReadFromJsonAsync<ChromaCollection>();
        _collectionId = collection!.Id;
        return _collectionId;
    }

    private record ChromaCollection(
        [property: JsonPropertyName("id")] string Id
    );

    private record ChromaQueryResult(
        [property: JsonPropertyName("documents")] List<List<string>> Documents
    );
}
