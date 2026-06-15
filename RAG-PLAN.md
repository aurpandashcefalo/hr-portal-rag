# HR Portal RAG System — Implementation Plan

**Stack:** C#/.NET 8 · Mistral via Ollama · nomic-embed-text via Ollama · ChromaDB in Docker · Blazor Server  
**Goal:** Chat interface that answers questions about the HR Portal API using the `/Docs` markdown files as the knowledge base.

---

## Overview of the Pipeline

```
Docs/*.md
    └── [Step 1] Read & Chunk (plain C#, no framework)
            └── [Step 2] Embed via Ollama (nomic-embed-text)
                    └── [Step 3] Store in ChromaDB (ChromaDB.Client NuGet)
                                └── [Step 4] Chat UI (Blazor Server)
                                            Embed question → Retrieve → Augment → Generate
```

---

## Step 1 — Document Loading & Chunking

### Approach
Plain C# — no NuGet packages, no framework. `System.IO` is all that's needed.

The `/Docs` files share a consistent markdown structure:
- `## Feature Overview` — high-level description
- `## Data Model` — tables of fields
- `## Endpoints` — individual HTTP routes with behaviour notes

**Strategy: header-based splitting.** Split each file on `\n## ` — every H2 section becomes one chunk. This keeps each chunk semantically coherent (overview in one chunk, data model in another, each endpoint group in another).

**Secondary split:** A few docs (`users.md`, `leave-applications.md`) have large tables. Any section over ~800 characters gets a sliding-window fallback split (800-char window, 200-char overlap).

### Chunk record
```csharp
record Chunk(string Text, string SourceFile, string SectionTitle, int Index);
```

### Implementation
```csharp
// Read all .md files
var files = Directory.GetFiles("Docs", "*.md");

// Split on H2 headers
var sections = File.ReadAllText(filePath).Split("\n## ", StringSplitOptions.RemoveEmptyEntries);

// Build Chunk records with metadata
```

**Libraries:** None. Pure `System.IO` and `System.String`.

---

## Step 2 — Embedding via Ollama

### Model choice
Use **`nomic-embed-text`**, not `mistral`.

| Model | Type | Dimensions | Purpose |
|---|---|---|---|
| `mistral` | Generative | 4096 | Text generation (chat) |
| `nomic-embed-text` | Embedding | 768 | Semantic similarity search |

`mistral` is a chat model — using it for embeddings works but produces lower-quality vectors. `nomic-embed-text` is purpose-built for embeddings, smaller, and faster. Pull it once: `ollama pull nomic-embed-text`.

Both chunk embedding (ingestion) and question embedding (query time) use the **same model**. This is required — vectors must live in the same space to be comparable.

### Ollama REST API
```
POST http://localhost:11434/api/embeddings
Body:     { "model": "nomic-embed-text", "prompt": "<text>" }
Response: { "embedding": [0.123, -0.456, ...] }   // float[768]
```

### Implementation
```csharp
var response = await httpClient.PostAsJsonAsync(
    "http://localhost:11434/api/embeddings",
    new { model = "nomic-embed-text", prompt = chunk.Text }
);
var result = await response.Content.ReadFromJsonAsync<OllamaEmbeddingResponse>();
// result.Embedding is float[]
```

**Libraries:** `System.Net.Http.Json` (built into .NET 8, no install needed).

---

## Step 3 — Storing in ChromaDB

### Why use the NuGet package here
ChromaDB's REST API returns a UUID when you create a collection. All subsequent calls (`/add`, `/query`) require that UUID — not the collection name. Managing this manually with raw `HttpClient` adds accidental complexity. The `ChromaDB.Client` package handles it internally.

```
dotnet add package ChromaDB.Client
```

### What gets stored per chunk
| Field | Content |
|---|---|
| `id` | `"leave-applications_2"` — unique per chunk |
| `embedding` | `float[768]` from nomic-embed-text |
| `document` | raw chunk text — returned at retrieval time |
| `metadata` | `{ source_file, section_title, chunk_index }` |

### Implementation
```csharp
var collection = await chromaClient.GetOrCreateCollection("hr-portal-docs");

await collection.Add(
    ids:        new[] { $"{sourceFile}_{index}" },
    embeddings: new[] { embedding },
    documents:  new[] { chunk.Text },
    metadatas:  new[] { new Dictionary<string, object> {
        { "source_file", chunk.SourceFile },
        { "section",     chunk.SectionTitle }
    }}
);
```

**Libraries:** `ChromaDB.Client` (NuGet).

---

## Step 4 — Chat: Query → Retrieve → Generate

This runs on every user message.

### 4a. Embed the question
Same Ollama call as ingestion, same model (`nomic-embed-text`):
```
"How do I apply for leave?"  →  float[768]
```

### 4b. Retrieve top-5 chunks from ChromaDB
ChromaDB compares the question vector against all stored vectors using cosine similarity and returns the 5 closest chunks (the most relevant doc sections).

```csharp
var results = await collection.Query(
    queryEmbeddings: new[] { questionVector },
    nResults: 5
);
// results contains the raw chunk texts + metadata
```

### 4c. Build the augmented prompt
```
You are an assistant for the HR Portal API.
Answer using only the context below. If the answer is not in the context, say so.

Context:
--- leave-applications.md / Data Model ---
<chunk text>

--- leave-applications.md / Feature Overview ---
<chunk text>

Question: How do I apply for leave?
Answer:
```

### 4d. Generate with Mistral
`mistral` is used here — this is where the generative model belongs.

```
POST http://localhost:11434/api/generate
Body: { "model": "mistral", "prompt": "<augmented prompt>", "stream": false }
→    { "response": "To apply for leave, POST to /Api/LeaveApplications with..." }
```

---

## Project Structure

Two projects in one solution. Separate because ingestion is a one-time operation and the chat UI is a long-running web app.

```
hr-portal-rag/
├── Docs/                              ← source markdown files
├── RAG-PLAN.md                        ← this file
├── HrPortalRag.sln
└── src/
    ├── HrPortalRag.Ingestion/         ← Console App  (run once to populate ChromaDB)
    │   ├── MarkdownChunker.cs         ← reads Docs/, splits on ##
    │   ├── OllamaEmbedder.cs          ← POST to /api/embeddings
    │   ├── ChromaDbClient.cs          ← create collection, batch upsert
    │   └── Program.cs                 ← wires the pipeline
    │
    └── HrPortalRag.Web/               ← Blazor Server App  (chat UI)
        ├── Components/Pages/Chat.razor ← chat UI component
        ├── Services/RagService.cs      ← embed → retrieve → augment → generate
        ├── Services/OllamaClient.cs    ← shared Ollama HTTP calls
        ├── Services/ChromaDbClient.cs  ← shared ChromaDB retrieval
        └── Program.cs
```

### Why Blazor Server for the UI
- Pure C# — no JavaScript needed
- Built-in real-time connection (SignalR) — chat responses update live
- One `.razor` file gives a working chat page: input box, send button, message history

### Shared code note
`OllamaClient` and `ChromaDbClient` are used by both projects. Start by duplicating them. Once both projects work, extract to a `HrPortalRag.Core` class library.

---

## Step-by-Step Build Order

| # | Task | Project |
|---|---|---|
| 1 | Create solution + Ingestion console + Web Blazor project | — |
| 2 | Implement `MarkdownChunker` — reads Docs/, splits on `##`, secondary split for long sections | Ingestion |
| 3 | Implement `OllamaEmbedder` — POST to `/api/embeddings` with `nomic-embed-text` | Ingestion |
| 4 | Implement `ChromaDbClient` — `GetOrCreateCollection`, batch upsert | Ingestion |
| 5 | Wire `Program.cs`, run ingestion once, verify chunks appear in ChromaDB | Ingestion |
| 6 | Implement `OllamaClient` — `/api/embeddings` + `/api/generate` | Web |
| 7 | Implement `ChromaDbClient` — query top-5 by vector | Web |
| 8 | Implement `RagService` — embed → retrieve → build prompt → generate | Web |
| 9 | Build `Chat.razor` — input box, send button, scrolling message list | Web |
| 10 | Test end-to-end with questions from each doc area | Web |
| 11 | (Optional) Extract shared clients to `HrPortalRag.Core` class library | Both |

---

## Prerequisites Checklist

- [ ] Ollama running: `ollama serve`
- [ ] Pull models: `ollama pull mistral` and `ollama pull nomic-embed-text`
- [ ] ChromaDB Docker: `docker run -p 8000:8000 -v chroma-data:/chroma/chroma chromadb/chroma`
- [ ] .NET 8 SDK installed
- [ ] Verify Ollama: `curl http://localhost:11434/api/tags`
- [ ] Verify ChromaDB: `curl http://localhost:8000/api/v1/heartbeat`

---

## NuGet Dependencies Summary

| Project | Package | Purpose |
|---|---|---|
| Ingestion | *(none)* | Chunking is plain C# |
| Ingestion | `ChromaDB.Client` | Insert chunks into ChromaDB |
| Web | `ChromaDB.Client` | Query ChromaDB at chat time |
| Both | *(none)* | Ollama calls use built-in `System.Net.Http.Json` |

---

## Notes

- **Ingestion is idempotent.** Chunk IDs are deterministic (`filename_index`). Re-running ingestion upserts safely — no duplicates.
- **ChromaDB persistence.** The `-v chroma-data:/chroma/chroma` volume mount keeps data between container restarts. Without it, you must re-ingest every time the container restarts.
- **Context window.** Mistral's context is ~32k tokens. 5 chunks × ~500 tokens + prompt overhead is well within limit.
- **No SemanticKernel or LangChain.** Everything uses plain HTTP. SemanticKernel can be added later for convenience but is not needed to get a working system.
