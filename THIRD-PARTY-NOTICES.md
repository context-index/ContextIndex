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

**Embedding model (not distributed, downloaded on demand):** `intfloat/multilingual-e5-small` (MIT), ONNX conversion by
`Xenova/multilingual-e5-small` (MIT), pinned revision `761b726dd34fb83930e26aab4e9ac3899aa1fa78`, verified by SHA-256
(`onnx/model_quantized.onnx` for the int8 default model, `onnx/model_fp16.onnx` for the optional fp16 GPU model).
