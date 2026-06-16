# RAG Benchmarking System — Implementation Plan

**Goal:** Benchmark different combinations of LLM models, chunking strategies, and generation parameters to find the optimal RAG configuration. Results displayed in a Blazor web dashboard with charts and tables.

---

## Tunable Parameters

| Parameter | Values to Test |
|---|---|
| **Generation model** | qwen3:1.7b, llama3.2, mistral, gemma3, phi4-mini (Ollama only) |
| **Temperature** | 0.0, 0.3, 0.7, 1.0 |
| **Max output tokens** | 256, 512, 1024 |
| **TopK (retrieval)** | 3, 5, 10 |
| **Chunk strategy** | Sliding window, Recursive (markdown-aware) |
| **Chunk size** | 500, 1000, 1500, 2000 |
| **Chunk overlap** | 100, 200, 300, 500 |

---

## Parameter Switching at Runtime

Each parameter is a per-request option — no restarts or reconfiguration between runs:

| Parameter | How it's switched |
|---|---|
| **Model** | `"model": "llama3.2"` in Ollama `/api/generate` body |
| **Temperature** | `"options": { "temperature": 0.3 }` per Ollama request |
| **Max tokens** | `"options": { "num_predict": 512 }` per Ollama request |
| **TopK** | `"n_results": 5` per ChromaDB query |
| **Chunk config** | Query the matching pre-computed ChromaDB collection |

---

## Pre-computed ChromaDB Collections (14 total)

Each combination of chunk strategy + size + overlap is ingested into its own collection upfront. During benchmarking, the runner just queries the right collection.

### Sliding Window

| Chunk Size | Overlap | Collection Name |
|---|---|---|
| 500 | 100 | `hr-sliding-500-100` |
| 500 | 200 | `hr-sliding-500-200` |
| 1000 | 200 | `hr-sliding-1000-200` |
| 1000 | 300 | `hr-sliding-1000-300` |
| 1500 | 300 | `hr-sliding-1500-300` |
| 2000 | 300 | `hr-sliding-2000-300` |
| 2000 | 500 | `hr-sliding-2000-500` |

### Recursive (Markdown-Aware)

| Chunk Size | Overlap | Collection Name |
|---|---|---|
| 500 | 100 | `hr-recursive-500-100` |
| 500 | 200 | `hr-recursive-500-200` |
| 1000 | 200 | `hr-recursive-1000-200` |
| 1000 | 300 | `hr-recursive-1000-300` |
| 1500 | 300 | `hr-recursive-1500-300` |
| 2000 | 300 | `hr-recursive-2000-300` |
| 2000 | 500 | `hr-recursive-2000-500` |

**Collection naming convention:** `hr-{strategy}-{chunkSize}-{overlap}`

---

## Recursive Chunker (Markdown-Aware)

Split hierarchy — tries each separator in order, falls through to the next if the chunk is still too large:

```
\n#      → H1 headers
\n##     → H2 headers
\n###    → H3 headers
\n-      → List items
\n\n     → Paragraphs
". "     → Sentences
character → Last resort
```

This respects markdown document structure at each level before resorting to arbitrary splits.

---

## Evaluation Metrics

### Quality Metrics (LLM-as-judge + human override)

| Metric | What it measures | Scale |
|---|---|---|
| **Faithfulness** | Does the answer stick to the retrieved context? No hallucination? | 1–5 |
| **Relevance** | Does the answer actually address the question? | 1–5 |
| **Completeness** | Does it cover all parts of the question? | 1–5 |
| **Conciseness** | Is it free of filler/repetition? | 1–5 |

### Performance Metrics (measured)

| Metric | What it measures | Unit |
|---|---|---|
| **Latency (first token)** | Time to first token | ms |
| **Latency (total)** | Total generation time | ms |
| **Input tokens** | Tokens in the augmented prompt | count |
| **Output tokens** | Tokens in the generated answer | count |

**Judge LLM:** A larger Ollama model (e.g., llama3 or mistral) scores each answer against the reference answer. Human can override any score in the dashboard.

---

## Test Dataset

~15–20 questions spanning HR Portal domains, with reference answers. Created from the `Docs/` folder.

Domains to cover: leave applications, attendance, authentication, users, profiles, remote work, certifications, skills, departments, teams, fund management.

---

## Storage — SQLite (EF Core)

```
BenchmarkRun
├── Id (int, PK)
├── StartedAt (DateTime)
├── CompletedAt (DateTime?)
├── Status (string: Running, Completed, Failed)
│
├── BenchmarkConfig (one-to-many)
│   ├── Id (int, PK)
│   ├── RunId (FK)
│   ├── Model (string)
│   ├── Temperature (float)
│   ├── MaxTokens (int)
│   ├── TopK (int)
│   ├── ChunkStrategy (string)
│   ├── ChunkSize (int)
│   ├── ChunkOverlap (int)
│   │
│   └── BenchmarkResult (one-to-many)
│       ├── Id (int, PK)
│       ├── ConfigId (FK)
│       ├── QuestionId (FK)
│       ├── GeneratedAnswer (string)
│       ├── RetrievedChunks (string, JSON)
│       ├── Faithfulness (float, LLM score)
│       ├── Relevance (float)
│       ├── Completeness (float)
│       ├── Conciseness (float)
│       ├── HumanFaithfulness (float?, nullable override)
│       ├── HumanRelevance (float?)
│       ├── HumanCompleteness (float?)
│       ├── HumanConciseness (float?)
│       ├── LatencyFirstTokenMs (long)
│       ├── LatencyTotalMs (long)
│       ├── InputTokens (int)
│       └── OutputTokens (int)

TestQuestion
├── Id (int, PK)
├── Question (string)
├── ReferenceAnswer (string)
└── Domain (string)
```

**Package:** `Microsoft.EntityFrameworkCore.Sqlite`

---

## Dashboard (Blazor Web)

### Config Form Page

```
┌─────────────────────────────────────────────────┐
│  NEW BENCHMARK RUN                              │
├─────────────────────────────────────────────────┤
│  Models          ☑ qwen3:1.7b                   │
│                  ☑ llama3.2                      │
│                  ☑ mistral                       │
│                  ☐ gemma3                        │
│                  ☐ phi4-mini                     │
│                                                 │
│  Temperature     ☑ 0.0  ☑ 0.3  ☐ 0.7  ☐ 1.0   │
│                                                 │
│  Max Tokens      ☑ 256  ☑ 512  ☐ 1024           │
│                                                 │
│  TopK            ☑ 3    ☑ 5    ☐ 10             │
│                                                 │
│  Chunk Config    ☑ recursive-1000-200            │
│                  ☑ sliding-1500-300              │
│                  ☐ ...                           │
│                                                 │
│  Questions       ☑ All (15)  ☐ Custom subset     │
│                                                 │
│  Total combos: N configs × M questions = X runs │
│  Est. time: ~Y min                              │
│                                                 │
│            [ ▶ Run Benchmark ]                   │
└─────────────────────────────────────────────────┘
```

### Results Dashboard

- **Comparison table** — sortable/filterable by any parameter or metric
- **Bar charts** — score comparisons across models/configs
- **Radar charts** — multi-metric comparison per config
- **Drill-down view** — click any row to see:
  - Question text
  - Reference answer
  - Generated answer
  - Retrieved chunks
  - Per-metric scores (LLM + human)
- **Human override** — edit LLM-assigned scores in the detail view

---

## Runtime Flow

```
foreach config in allCombos:
    collectionName = $"hr-{config.Strategy}-{config.ChunkSize}-{config.Overlap}"

    foreach question in testQuestions:
        // 1. Embed question (same embedding model always)
        embedding = ollama.Embed(question.Text)

        // 2. Retrieve from the right collection
        chunks = chromadb.Query(collectionName, embedding, config.TopK)

        // 3. Build augmented prompt
        prompt = BuildPrompt(chunks, question.Text)

        // 4. Generate with this config's params
        startTime = now()
        answer = ollama.Generate(prompt,
            model: config.Model,
            temperature: config.Temperature,
            maxTokens: config.MaxTokens)
        latency = now() - startTime

        // 5. Judge the answer
        scores = judgeLLM.Score(question.Text, question.ReferenceAnswer, answer)

        // 6. Persist
        db.Save(config.Id, question.Id, answer, chunks, scores, latency)
```

---

## Embedding Model

Fixed at **nomic-embed-text** for all benchmark runs (generation-side benchmarking only). This ensures all collections use the same vector space and results are comparable.

---

## Implementation Order

| # | Task | Notes |
|---|---|---|
| 1 | Add recursive markdown-aware chunker | New chunking strategy alongside existing sliding window |
| 2 | Update ingestion to support multiple collection targets | Loop over all 14 strategy/size/overlap combos |
| 3 | Create test Q&A dataset | ~15 questions with reference answers from Docs/ |
| 4 | Add SQLite + EF Core schema | BenchmarkRun, BenchmarkConfig, BenchmarkResult, TestQuestion |
| 5 | Build benchmark runner service | Cartesian product loop, Ollama generation with per-request params |
| 6 | Build LLM-as-judge service | Score answers against reference on 4 quality metrics |
| 7 | Build config form page | Multi-select UI for all parameters, combo counter |
| 8 | Build results dashboard | Tables, charts, drill-down, human override |
| 9 | End-to-end test | Run a small benchmark, verify data flow through to dashboard |
