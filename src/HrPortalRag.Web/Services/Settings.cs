namespace HrPortalRag.Web.Services;

public class OllamaSettings
{
    public string BaseUrl { get; init; } = "http://localhost:11434";
    public string EmbeddingModel { get; init; } = "nomic-embed-text";
    public string GenerationModel { get; init; } = "qwen3:1.7b";
    public string JudgeModel { get; init; } = "llama3.1:8b";
    public int GenerationTimeoutSeconds { get; init; } = 300;
}

public class ChromaDbSettings
{
    public string BaseUrl { get; init; } = "http://localhost:8000";
    public string Tenant { get; init; } = "default_tenant";
    public string Database { get; init; } = "default_database";
    public string CollectionName { get; init; } = "hr-portal-docs";
}

public class RagSettings
{
    public int TopK { get; init; } = 5;
}
