namespace HrPortalRag.Ingestion;

using System.Net.Http.Json;
using System.Text.Json.Serialization;

class ChromaIngestionClient(HttpClient httpClient, ChromaDbSettings settings)
{
    private string CollectionsUrl =>
        $"{settings.BaseUrl}/api/v2/tenants/{settings.Tenant}/databases/{settings.Database}/collections";

    public async Task UpsertChunksAsync(List<Chunk> chunks, List<float[]> embeddings)
    {
        var collectionId = await GetOrCreateCollectionAsync();
        var addUrl = $"{CollectionsUrl}/{collectionId}/add";

        for (int i = 0; i < chunks.Count; i += settings.BatchSize)
        {
            var batchChunks = chunks.Skip(i).Take(settings.BatchSize).ToList();
            var batchEmbeddings = embeddings.Skip(i).Take(settings.BatchSize).ToList();

            var body = new
            {
                ids = batchChunks.Select(c => c.Id).ToArray(),
                embeddings = batchEmbeddings.ToArray(),
                documents = batchChunks.Select(c => c.Text).ToArray(),
                metadatas = batchChunks.Select(c => new Dictionary<string, string>
                {
                    ["source_file"] = c.SourceFile,
                    ["section_title"] = c.SectionTitle
                }).ToArray()
            };

            var response = await httpClient.PostAsJsonAsync(addUrl, body);
            response.EnsureSuccessStatusCode();

            int batchNumber = i / settings.BatchSize + 1;
            int totalBatches = (int)Math.Ceiling(chunks.Count / (double)settings.BatchSize);
            Console.WriteLine($"  Batch {batchNumber}/{totalBatches} stored ({batchChunks.Count} chunks)");
        }
    }

    private async Task<string> GetOrCreateCollectionAsync()
    {
        var getResponse = await httpClient.GetAsync($"{CollectionsUrl}/{settings.CollectionName}");
        if (getResponse.IsSuccessStatusCode)
        {
            var existing = await getResponse.Content.ReadFromJsonAsync<ChromaCollection>();
            Console.WriteLine($"  Using existing collection '{settings.CollectionName}' (id: {existing!.Id})");
            return existing.Id;
        }

        var createResponse = await httpClient.PostAsJsonAsync(CollectionsUrl, new { name = settings.CollectionName });
        createResponse.EnsureSuccessStatusCode();
        var created = await createResponse.Content.ReadFromJsonAsync<ChromaCollection>();
        Console.WriteLine($"  Created collection '{settings.CollectionName}' (id: {created!.Id})");
        return created.Id;
    }

    private record ChromaCollection(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name
    );
}
