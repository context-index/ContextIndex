# Third-party notices

ContextIndex is source-available under the ContextIndex Source Available License (CISAL) 1.0 (`LICENSE.md`). It uses the following third-party components:

| Component | License | Use |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | runtime, web, persistence |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | PostgreSQL provider |
| Dapper | Apache-2.0 | data access |
| ModelContextProtocol (C# SDK) | MIT (Apache-2.0 for some files) | MCP server |
| MudBlazor | MIT | UI components |
| Scalar.AspNetCore | MIT | interactive API docs |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | OAuth 2.1 authorization server for remote MCP clients, identity data model |
| Markdig | BSD-2-Clause | Markdown parsing |
| YamlDotNet | MIT | front matter |
| AngleSharp | MIT | HTML/SVG parsing |
| Microsoft.CodeAnalysis (Roslyn) | MIT | C# analysis |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | T-SQL parsing |
| Microsoft.ML.OnnxRuntime | MIT | local embedding inference |
| PDFsharp / MigraDoc 6.2.x | MIT | PDF reports (6.5 and later are AGPL-3.0 or commercial; do not upgrade without a license decision) |
| OpenTelemetry .NET | Apache-2.0 | telemetry (optional) |
| Noto Sans fonts (embedded in reports) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | PDF rendering |

**Embedding model (not distributed, downloaded on demand):** `intfloat/multilingual-e5-small` (MIT), ONNX conversion by
`Xenova/multilingual-e5-small` (MIT), pinned revision `761b726dd34fb83930e26aab4e9ac3899aa1fa78`, verified by SHA-256.
