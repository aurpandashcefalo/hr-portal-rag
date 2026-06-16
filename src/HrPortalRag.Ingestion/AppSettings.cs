namespace HrPortalRag.Ingestion;

class AppSettings
{
    public string DocsPath { get; init; } = "";
    public ChunkingSettings Chunking { get; init; } = new();
    public OllamaSettings Ollama { get; init; } = new();
    public ChromaDbSettings ChromaDb { get; init; } = new();
    public BenchmarkIngestionSettings BenchmarkIngestion { get; init; } = new();
}

class ChunkingSettings
{
    public int MaxChunkLength { get; init; } = 1500;
    public int OverlapLength { get; init; } = 300;
}

class BenchmarkIngestionSettings
{
    public bool Enabled { get; init; } = false;
    public List<BenchmarkChunkProfile> Profiles { get; init; } = [];
}

class BenchmarkChunkProfile
{
    public string Strategy { get; init; } = "sliding";
    public int ChunkSize { get; init; } = 1500;
    public int Overlap { get; init; } = 300;

    public string CollectionName => $"hr-{Strategy}-{ChunkSize}-{Overlap}";
}

class OllamaSettings
{
    public string BaseUrl { get; init; } = "http://localhost:11434";
    public string EmbeddingModel { get; init; } = "nomic-embed-text";
}

class ChromaDbSettings
{
    public string BaseUrl { get; init; } = "http://localhost:8000";
    public string Tenant { get; init; } = "default_tenant";
    public string Database { get; init; } = "default_database";
    public string CollectionName { get; init; } = "hr-portal-docs";
    public int BatchSize { get; init; } = 50;
}
