using System.Text.Json;
using HrPortalRag.Web.Components;
using HrPortalRag.Web.Data;
using HrPortalRag.Web.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var dbPath = Path.Combine(builder.Environment.ContentRootPath, "Data", "benchmark.db");
builder.Services.AddDbContext<BenchmarkDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

builder.Services.Configure<OllamaSettings>(builder.Configuration.GetSection("Ollama"));
builder.Services.Configure<ChromaDbSettings>(builder.Configuration.GetSection("ChromaDb"));
builder.Services.Configure<RagSettings>(builder.Configuration.GetSection("Rag"));

var generationTimeout = builder.Configuration
    .GetValue<int>("Ollama:GenerationTimeoutSeconds", 300);

builder.Services.AddHttpClient<OllamaClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(generationTimeout);
});
builder.Services.AddHttpClient<ChromaQueryClient>();
builder.Services.AddScoped<RagService>();
builder.Services.AddScoped<LlmJudgeService>();
builder.Services.AddSingleton<BenchmarkRunner>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BenchmarkDbContext>();
    db.Database.EnsureCreated();

    if (!db.TestQuestions.Any())
    {
        var jsonPath = Path.Combine(app.Environment.ContentRootPath, "Data", "test-questions.json");
        if (File.Exists(jsonPath))
        {
            var questions = JsonSerializer.Deserialize<List<TestQuestion>>(
                File.ReadAllText(jsonPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            db.TestQuestions.AddRange(questions);
            db.SaveChanges();
        }
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
