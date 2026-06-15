using System.Text.Json;
using HrPortalRag.Ingestion;

// Load config
var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
var settings = JsonSerializer.Deserialize<AppSettings>(
    File.ReadAllText(configPath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
) ?? new AppSettings();

Console.WriteLine($"Chunk size   : {settings.Chunking.MaxChunkLength} chars (overlap: {settings.Chunking.OverlapLength})");
Console.WriteLine($"Embed model  : {settings.Ollama.EmbeddingModel}");
Console.WriteLine($"ChromaDB     : {settings.ChromaDb.BaseUrl} / {settings.ChromaDb.CollectionName}");

// Locate Docs/
var docsPath = args.Length > 0
    ? args[0]
    : ResolveDocsPath(settings.DocsPath)
        ?? throw new DirectoryNotFoundException(
            "Could not find the Docs folder. Set 'DocsPath' in appsettings.json or pass the path as an argument.");

Console.WriteLine($"Docs path    : {docsPath}");

// Step 1 — Chunk
Console.WriteLine("\n[1/3] Chunking documents...");
var chunks = MarkdownChunker.ChunkDirectory(docsPath, settings.Chunking);
Console.WriteLine($"      {chunks.Count} chunks from {chunks.Select(c => c.SourceFile).Distinct().Count()} files");

// Step 2 — Embed
Console.WriteLine($"\n[2/3] Embedding chunks via Ollama ({settings.Ollama.EmbeddingModel})...");
using var ollamaHttp = new HttpClient();
var embedder = new OllamaEmbedder(ollamaHttp, settings.Ollama);
var embeddings = new List<float[]>(chunks.Count);

for (int i = 0; i < chunks.Count; i++)
{
    var embedding = await embedder.EmbedAsync(chunks[i].Text);
    embeddings.Add(embedding);
    Console.WriteLine($"  [{i + 1}/{chunks.Count}] {chunks[i].SourceFile} / {chunks[i].SectionTitle}");
}

// Step 3 — Store
Console.WriteLine("\n[3/3] Storing in ChromaDB...");
using var chromaHttp = new HttpClient();
var chromaClient = new ChromaIngestionClient(chromaHttp, settings.ChromaDb);
await chromaClient.UpsertChunksAsync(chunks, embeddings);

Console.WriteLine("\nIngestion complete.");

static string? ResolveDocsPath(string configuredPath)
{
    if (string.IsNullOrWhiteSpace(configuredPath))
        return null;

    // Resolve relative paths against the appsettings.json location (AppContext.BaseDirectory)
    var resolved = Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configuredPath));

    return Directory.Exists(resolved) ? resolved : null;
}
