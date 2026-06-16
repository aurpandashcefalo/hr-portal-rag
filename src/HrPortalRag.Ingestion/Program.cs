using System.Text.Json;
using HrPortalRag.Ingestion;

// Load config
var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
var settings = JsonSerializer.Deserialize<AppSettings>(
    File.ReadAllText(configPath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
) ?? new AppSettings();

Console.WriteLine($"Embed model  : {settings.Ollama.EmbeddingModel}");
Console.WriteLine($"ChromaDB     : {settings.ChromaDb.BaseUrl}");

// Locate Docs/
var docsPath = args.Length > 0
    ? args[0]
    : ResolveDocsPath(settings.DocsPath)
        ?? throw new DirectoryNotFoundException(
            "Could not find the Docs folder. Set 'DocsPath' in appsettings.json or pass the path as an argument.");

Console.WriteLine($"Docs path    : {docsPath}");

using var ollamaHttp = new HttpClient();
var embedder = new OllamaEmbedder(ollamaHttp, settings.Ollama);
using var chromaHttp = new HttpClient();

if (settings.BenchmarkIngestion.Enabled && settings.BenchmarkIngestion.Profiles.Count > 0)
{
    await RunBenchmarkIngestion(docsPath, settings, embedder, chromaHttp);
}
else
{
    await RunSingleIngestion(docsPath, settings, embedder, chromaHttp);
}

Console.WriteLine("\nIngestion complete.");

async Task RunSingleIngestion(string docs, AppSettings cfg, OllamaEmbedder emb, HttpClient http)
{
    Console.WriteLine($"\nChunk size   : {cfg.Chunking.MaxChunkLength} chars (overlap: {cfg.Chunking.OverlapLength})");
    Console.WriteLine($"Collection   : {cfg.ChromaDb.CollectionName}");

    Console.WriteLine("\n[1/3] Chunking documents...");
    var chunks = MarkdownChunker.ChunkDirectory(docs, cfg.Chunking);
    Console.WriteLine($"      {chunks.Count} chunks from {chunks.Select(c => c.SourceFile).Distinct().Count()} files");

    Console.WriteLine($"\n[2/3] Embedding chunks via Ollama ({cfg.Ollama.EmbeddingModel})...");
    var embeddings = await EmbedChunks(chunks, emb);

    Console.WriteLine("\n[3/3] Storing in ChromaDB...");
    var chromaClient = new ChromaIngestionClient(http, cfg.ChromaDb);
    await chromaClient.UpsertChunksAsync(chunks, embeddings);
}

async Task RunBenchmarkIngestion(string docs, AppSettings cfg, OllamaEmbedder emb, HttpClient http)
{
    var profiles = cfg.BenchmarkIngestion.Profiles;
    Console.WriteLine($"\n=== Benchmark Ingestion Mode ===");
    Console.WriteLine($"    {profiles.Count} profiles to ingest\n");

    for (int p = 0; p < profiles.Count; p++)
    {
        var profile = profiles[p];
        Console.WriteLine($"\n--- Profile {p + 1}/{profiles.Count}: {profile.CollectionName} ---");
        Console.WriteLine($"    Strategy: {profile.Strategy}, Size: {profile.ChunkSize}, Overlap: {profile.Overlap}");

        var chunkSettings = new ChunkingSettings
        {
            MaxChunkLength = profile.ChunkSize,
            OverlapLength = profile.Overlap
        };

        Console.WriteLine("    [1/3] Chunking...");
        var chunks = profile.Strategy == "recursive"
            ? RecursiveMarkdownChunker.ChunkDirectory(docs, chunkSettings)
            : MarkdownChunker.ChunkDirectory(docs, chunkSettings);
        Console.WriteLine($"          {chunks.Count} chunks");

        Console.WriteLine($"    [2/3] Embedding {chunks.Count} chunks...");
        var embeddings = await EmbedChunks(chunks, emb);

        Console.WriteLine("    [3/3] Storing...");
        var chromaSettings = new ChromaDbSettings
        {
            BaseUrl = cfg.ChromaDb.BaseUrl,
            Tenant = cfg.ChromaDb.Tenant,
            Database = cfg.ChromaDb.Database,
            CollectionName = profile.CollectionName,
            BatchSize = cfg.ChromaDb.BatchSize
        };
        var chromaClient = new ChromaIngestionClient(http, chromaSettings);
        await chromaClient.UpsertChunksAsync(chunks, embeddings);

        Console.WriteLine($"    Done: {profile.CollectionName}");
    }
}

async Task<List<float[]>> EmbedChunks(List<Chunk> chunks, OllamaEmbedder emb)
{
    var embeddings = new List<float[]>(chunks.Count);
    for (int i = 0; i < chunks.Count; i++)
    {
        var embedding = await emb.EmbedAsync(chunks[i].Text);
        embeddings.Add(embedding);

        if ((i + 1) % 20 == 0 || i == chunks.Count - 1)
            Console.WriteLine($"      [{i + 1}/{chunks.Count}]");
    }
    return embeddings;
}

static string? ResolveDocsPath(string configuredPath)
{
    if (string.IsNullOrWhiteSpace(configuredPath))
        return null;

    var resolved = Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configuredPath));

    return Directory.Exists(resolved) ? resolved : null;
}
