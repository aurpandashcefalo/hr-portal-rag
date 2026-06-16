namespace HrPortalRag.Web.Data;

using Microsoft.EntityFrameworkCore;

public class BenchmarkDbContext(DbContextOptions<BenchmarkDbContext> options) : DbContext(options)
{
    public DbSet<TestQuestion> TestQuestions => Set<TestQuestion>();
    public DbSet<BenchmarkRun> BenchmarkRuns => Set<BenchmarkRun>();
    public DbSet<BenchmarkConfig> BenchmarkConfigs => Set<BenchmarkConfig>();
    public DbSet<BenchmarkResult> BenchmarkResults => Set<BenchmarkResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BenchmarkConfig>()
            .HasMany(c => c.Results)
            .WithOne(r => r.Config)
            .HasForeignKey(r => r.ConfigId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BenchmarkRun>()
            .HasMany(r => r.Configs)
            .WithOne(c => c.Run)
            .HasForeignKey(c => c.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class TestQuestion
{
    public int Id { get; set; }
    public string Question { get; set; } = "";
    public string ReferenceAnswer { get; set; } = "";
    public string Domain { get; set; } = "";
}

public class BenchmarkRun
{
    public int Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string Status { get; set; } = "Pending";
    public int TotalConfigs { get; set; }
    public int CompletedConfigs { get; set; }

    public List<BenchmarkConfig> Configs { get; set; } = [];
}

public class BenchmarkConfig
{
    public int Id { get; set; }
    public int RunId { get; set; }
    public string Model { get; set; } = "";
    public double Temperature { get; set; }
    public int MaxTokens { get; set; }
    public int TopK { get; set; }
    public string ChunkStrategy { get; set; } = "";
    public int ChunkSize { get; set; }
    public int ChunkOverlap { get; set; }

    public BenchmarkRun Run { get; set; } = null!;
    public List<BenchmarkResult> Results { get; set; } = [];

    public string CollectionName => ChunkStrategy == "default" ? "hr-portal-docs" : $"hr-{ChunkStrategy}-{ChunkSize}-{ChunkOverlap}";
    public string DisplayLabel => ChunkStrategy == "default"
        ? $"{Model} | t={Temperature} | tok={MaxTokens} | k={TopK} | default"
        : $"{Model} | t={Temperature} | tok={MaxTokens} | k={TopK} | {ChunkStrategy}-{ChunkSize}-{ChunkOverlap}";
}

public class BenchmarkResult
{
    public int Id { get; set; }
    public int ConfigId { get; set; }
    public int QuestionId { get; set; }

    public string GeneratedAnswer { get; set; } = "";
    public string RetrievedChunks { get; set; } = "";

    // LLM judge scores (1-5)
    public double Faithfulness { get; set; }
    public double Relevance { get; set; }
    public double Completeness { get; set; }
    public double Conciseness { get; set; }

    // Human override scores (nullable)
    public double? HumanFaithfulness { get; set; }
    public double? HumanRelevance { get; set; }
    public double? HumanCompleteness { get; set; }
    public double? HumanConciseness { get; set; }

    // Performance metrics
    public long LatencyFirstTokenMs { get; set; }
    public long LatencyTotalMs { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }

    public BenchmarkConfig Config { get; set; } = null!;
    public TestQuestion Question { get; set; } = null!;

    public double EffectiveFaithfulness => HumanFaithfulness ?? Faithfulness;
    public double EffectiveRelevance => HumanRelevance ?? Relevance;
    public double EffectiveCompleteness => HumanCompleteness ?? Completeness;
    public double EffectiveConciseness => HumanConciseness ?? Conciseness;
    public double AverageScore => (EffectiveFaithfulness + EffectiveRelevance + EffectiveCompleteness + EffectiveConciseness) / 4.0;
}
