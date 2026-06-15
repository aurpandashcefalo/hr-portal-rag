using HrPortalRag.Web.Components;
using HrPortalRag.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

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

var app = builder.Build();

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
