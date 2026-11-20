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

**Embedding models (not distributed, downloaded on demand by an administrator, pinned revisions, verified by SHA-256):**

| Model (catalog id) | Source repository @ revision | License |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (ONNX conversion of `intfloat/multilingual-e5-small`; `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` for the optional GPU model) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (of `google/embeddinggemma-300m`) | [Gemma Terms of Use](https://ai.google.dev/gemma/terms) and [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) – shown in the UI; downloading requires explicit acceptance (audited) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (of `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |
