# Third-party notices

ContextIndex is source-available under the ContextIndex Source Available License (CISAL) 1.0 (`LICENSE.md`). It uses the following third-party components:

| Component | License | Use |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | runtime, web, persistence |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | PostgreSQL provider |
| Dapper | Apache-2.0 | data access |
| ModelContextProtocol (C# SDK) | MIT (Apache-2.0 for some files) | MCP server |
| Scalar.AspNetCore | MIT | interactive API docs |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | OAuth 2.1 authorization server for remote MCP clients, identity data model |
| Markdig | BSD-2-Clause | Markdown parsing |
| YamlDotNet | MIT | front matter |
| AngleSharp | MIT | HTML/SVG parsing |
| Microsoft.CodeAnalysis (Roslyn) | MIT | C# analysis |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | T-SQL parsing |
| Microsoft.ML.OnnxRuntime | MIT | local embedding inference |
| Microsoft.ML.OnnxRuntime.DirectML (only in Windows builds with `-p:ContextIndexDirectML=true`) | MIT | GPU embedding inference; uses the `DirectML.dll` that ships with Windows. The DirectML redistributable package (`Microsoft.AI.DirectML`, Microsoft Software License Terms) is restored but excluded from the output and not distributed. |
| PDFsharp / MigraDoc 6.2.x | MIT | PDF reports (6.5 and later are AGPL-3.0 or commercial; do not upgrade without a license decision) |
| OpenTelemetry .NET | Apache-2.0 | telemetry (optional) |
| Noto Sans fonts (embedded in reports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | PDF rendering |
| Inter, JetBrains Mono, Space Grotesk (variable web-font subsets, latin and latin-ext, as distributed by Google Fonts) | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | self-hosted web UI fonts (`src/ContextIndex.Web/wwwroot/fonts`) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` of the npm package, unmodified, as `cytoscape.esm.min.js`; SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | graph canvas of the architecture and graph explorer, self-hosted under `src/ContextIndex.Web/wwwroot/lib/cytoscape` (no CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | local chat inference (`src/ContextIndex.Infrastructure.LlamaCpp`), loaded only when the AI chat generates with a local model |
| LLamaSharp.Backend.Cpu 0.30.0: native llama.cpp and ggml libraries (ggml-org) built by the LLamaSharp project | MIT | CPU inference (AVX-512/AVX2/AVX/no-AVX variants on x64, ARM64, Metal on Apple Silicon); only the target runtime's files are copied |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (dependencies of LLamaSharp) | MIT | chat runtime |
| libgomp1 (GCC OpenMP runtime, Debian package installed in the container image) | GPL-3.0 with the GCC Runtime Library Exception | required by the Linux llama.cpp libraries; not bundled in the application archives (system package) |
| Syntax highlighting of chat answers (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | own code (CISAL 1.0) | no third-party highlighter is used |

**Embedding models (not distributed, downloaded on demand by an administrator, pinned revisions, verified by SHA-256):**

| Model (catalog id) | Source repository @ revision | License |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (ONNX conversion of `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` for the optional GPU model) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (of `google/embeddinggemma-300m`) | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) and [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) – shown in the UI; downloading requires explicit acceptance (audited) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (of `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Chat models (not distributed, downloaded on demand by an administrator after accepting the license (audited), pinned revisions, verified by SHA-256; ContextIndex executes nothing from these repositories):**

| Model (catalog id) | Source repository @ revision, file | License |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2,497,280,256 bytes) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2,489,757,856 bytes; conversion of `google/gemma-3-4b-it`) | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) and [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2,491,874,272 bytes; quantization of `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2,099,502,528 bytes) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1,545,303,328 bytes) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491,400,032 bytes) | Apache-2.0 |
