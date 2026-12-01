<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/contextindex-lockup-horizontal-dark.svg">
    <img src="docs/brand/contextindex-lockup-horizontal-light.svg" alt="ContextIndex" width="376" height="80">
  </picture>
</h1>

<p align="center"><em>Project knowledge, ready for your AI agents.</em></p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase/hero-dark.png">
    <img src="docs/images/showcase/hero-light.png" width="100%"
         alt="ContextIndex: project knowledge, ready for your AI agents. The overview dashboard in a browser window: hybrid search box, indexed files, chunks, entities, relationships and search latency for seven projects.">
  </picture>
</p>

**ContextIndex is a source-available, offline-first knowledge and context engine for software developers and AI coding agents.** It
indexes your code, documentation and configuration from read-only folders and Git repositories, builds a knowledge graph of what
connects to what, and answers people and coding agents with sources cited to file and line, through a web UI, an HTTP API, a CLI and
the Model Context Protocol (MCP).

<details>
<summary>Watch the ContextIndex introduction (1:48, English audio)</summary>

<video controls playsinline preload="none" width="960" src="artifacts/media/renders/contextindex-intro-v5.en.mp4"></video>

[Open the local MP4](artifacts/media/renders/contextindex-intro-v5.en.mp4) · [Preview the editable source](tools/media/remotion/narration/intro-v5/STORYBOARD.md#studio-and-asset-preparation)

</details>

Instead of reading thousands of files, an agent asks *"Which services, tables and triggers are affected if I change the Orders table?"*
and gets a grouped answer with dependency paths, certainty and exact citations.

## Why ContextIndex

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase/devices-dark.png">
  <img src="docs/images/showcase/devices-light.png" width="100%"
       alt="The ContextIndex dashboard on a desktop monitor and the AI chat on a laptop, both running locally.">
</picture>

- **It runs where your code lives.** One process with SQLite files or your PostgreSQL server with pgvector, on a laptop, a workstation
  or a server. Sources are read-only; only ContextIndex's own databases change.
- **Your knowledge stays yours.** Embeddings and local chat models run on your machine. Nothing goes online unless you ask for a model
  download, an update check or web search.
- **Agents get facts, not guesses.** Every answer carries its file, lines, branch and commit, and every relationship says whether it is
  *verified*, *documented* or *inferred*.

## How it works

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/diagrams/how-it-works-dark.svg">
  <img src="docs/images/diagrams/how-it-works-light.svg" width="100%"
       alt="How ContextIndex works: your code, documentation and database schemas are analyzed, embedded and indexed into a knowledge graph on your machine; you and AI coding agents (through MCP and the HTTP API) get answers with sources cited to file and line.">
</picture>

More detail: [Architecture](docs-site/docs/developer-guide/architecture.md).

## Key features

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase/bento-dark.png">
  <img src="docs/images/showcase/bento-light.png" width="100%"
       alt="Feature overview in eight tiles: the dashboard, a cited hybrid search result, the knowledge graph of a payments database, an AI chat answer with citations, the MCP tool directory for coding agents, a curated local model, the dashboard in Arabic, and offline-first storage with SQLite or PostgreSQL and local embeddings.">
</picture>

| | |
|---|---|
| **Code and document indexing** | C# (Roslyn), SQL and Dart semantically; TypeScript, Python, Java, Go, Rust and 20 more languages structurally; Markdown, HTML/SVG and Mermaid diagrams; configuration and build manifests. Incremental, Git-aware, secret files never indexed. |
| **Hybrid search** | BM25 keyword search and local multilingual embeddings fused into one ranking, with filters for project, kind, branch and path. |
| **Knowledge graph** | Applications, services, classes, endpoints, tables, columns and triggers, with dependency paths, impact analysis and an interactive graph explorer across projects. |
| **Local AI chat** | Optional models on llama.cpp (CPU or Vulkan GPU) answer from your projects' evidence and cite it. |
| **MCP server** | Read-only tools for coding agents over stdio or Streamable HTTP, with revocable API keys or OAuth. |
| **HTTP API and CLI** | A versioned API with a localized interactive reference, and a CLI for headless indexing and administration. |
| **One database per project** | SQLite files with zero configuration, or PostgreSQL + pgvector for team servers. |
| **Nine languages** | English, German, French, Spanish, Italian, Portuguese, Turkish, Greek and Arabic (right-to-left), light and dark. |

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase/highlight-dark.png">
  <img src="docs/images/showcase/highlight-light.png" width="100%"
       alt="The overview dashboard with three magnified callouts: relationships with their verified and inferred shares, the p95 search latency, and the embedding coverage of the local ONNX model.">
</picture>

## Quick install

> [!NOTE]
> The first public release (`v0.9.0-beta.1`) has not been published yet. Until it is, build from source:
> `dotnet run --project src/ContextIndex.Web` with the .NET 11 SDK, then open `http://127.0.0.1:5184`.

**Docker** (SQLite in a volume, reachable only from this machine):

```bash
docker run -d --name contextindex -p 127.0.0.1:5184:8080 -v contextindex-data:/data ghcr.io/context-index/contextindex:<version>
docker logs contextindex     # the one-time setup token for the first-run setup
```

For production use the Compose files (`compose.release.yaml`, with `compose.release.postgres.yaml` for PostgreSQL): they add a
read-only root file system, a separate model volume and read-only source mounts.

**Windows, Linux, macOS**: download `contextindex-<version>-<rid>.zip` (Windows) or `.tar.gz` (Linux, macOS) for `win-x64`,
`linux-x64`, `linux-arm64` or `osx-arm64` from the release, check it against `SHA256SUMS`, unpack it and start the web host:

```bash
./web/ContextIndex.Web          # Windows: web\ContextIndex.Web.exe
```

The archives are self-contained (no .NET installation needed). The web host listens on `http://127.0.0.1:5184`; the browser shows the
first-run setup. The CLI and the local MCP server are in `cli/` (`cli/contextindex mcp`).

**CLI as a .NET tool** (needs the .NET 11 SDK): check the downloads with the release's `SHA256SUMS.txt` and its signature first
([Verify a download](docs-site/docs/installation/verify-download.md); it also explains the Windows SmartScreen and macOS Gatekeeper
warnings for the unsigned archives), then download the release's `ContextIndex.Cli*.nupkg` files into one folder, then

```bash
dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>   # then: contextindex mcp
dotnet tool update -g ContextIndex.Cli --version <new-version> --source <folder>
```

`--add-source <folder>` also works but queries nuget.org as well; the packages are not published there. Details:
[CLI installation](docs-site/docs/cli/index.md).

> [!TIP]
> Connect a coding agent after the first indexing run: the *Integrations & MCP* page of your instance generates the configuration for
> Claude Code, Codex CLI, VS Code, Cursor and other MCP clients.

## Documentation

The documentation is a Docusaurus site in [`docs-site/`](docs-site/README.md), in English first and translated into the product's
languages. Until it is published, the links below open its source pages.

| | |
|---|---|
| [Getting started](docs-site/docs/getting-started/index.md) | What ContextIndex is, system requirements, quick start, the first-run setup. |
| [Installation](docs-site/docs/installation/index.md) | Windows, Linux, macOS, Docker, SQLite or PostgreSQL, upgrading, backup and restore. |
| [User guide](docs-site/docs/user-guide/index.md) | Every screen: projects, search, knowledge and graph explorer, AI chat, models, monitoring. |
| [Administration](docs-site/docs/administration/index.md) | Deployment modes, users and single sign-on, security, databases, plugins, the configuration reference. |
| [MCP](docs-site/docs/mcp/index.md) | Connecting coding agents, remote MCP with OAuth or API keys, the tool reference. |
| [HTTP API](docs-site/docs/http-api/index.md) and [CLI](docs-site/docs/cli/index.md) | Authentication, errors, limits; every command. |
| [Developer guide](docs-site/docs/developer-guide/index.md) | Run from Visual Studio, architecture, tests, migrations, localization, contributing and releases. |
| [Troubleshooting](docs-site/docs/troubleshooting/index.md) | Problems with their causes and solutions. |

Release notes: [CHANGELOG.md](CHANGELOG.md).

## Support

ContextIndex is free to use and source-available. If it saves you time, you can support its development:

- **GitHub Sponsors:** https://github.com/sponsors/husam-ebish (monthly or one-time)

| Buy Me a Coffee | Card payment (Stripe) | PayPal |
| :---: | :---: | :---: |
| <img src="docs/brand/support/buymeacoffee-qr.svg" width="123" height="123" alt="QR code for Buy Me a Coffee"> | <img src="docs/brand/support/stripe-qr.svg" width="123" height="123" alt="QR code for card payment with Stripe"> | <img src="docs/brand/support/paypal-qr.svg" width="147" height="147" alt="QR code for PayPal"> |
| [buymeacoffee.com/Husam](https://buymeacoffee.com/Husam) | [Pay by card](https://buy.stripe.com/00wbIU2k696t9nB3XM4Vy00) | Scan with the PayPal app |

The app's *Support ContextIndex* page shows the same channels with their QR codes; administrators can hide it with `ContextIndex:Support:Enabled=false`.

## Contributing

We welcome contributions under our [Contributing Guidelines](CONTRIBUTING.md). ContextIndex Core uses the
[CISAL source-available license](LICENSE.md), not an OSI-approved license. Before externally authored code or
documentation may be incorporated into the official project, the relevant rights holder(s) must accept the reviewed
[Contributor Copyright Assignment Agreement](CONTRIBUTOR_ASSIGNMENT.md) through the project's separately recorded electronic
acceptance workflow. Merely opening a Pull Request or merging it does not by itself transfer copyright.

> [!NOTE]
> External contributions are accepted once the electronic acceptance workflow for the agreement is enabled.

## License

Source-available under the **ContextIndex Source Available License (CISAL) 1.0**: see [LICENSE.md](LICENSE.md). It is **not** an
OSI-approved license. In short: personal, educational, research, nonprofit and internal business use are allowed;
selling ContextIndex, paid hosting and developing plugins require a separate written permission. Third-party components keep their own
licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

"ContextIndex" and its logos are names and marks of Husam Ebish; see Section 13 of the license.

## Disclaimer

ContextIndex is provided **as is, without warranties of any kind**, and you use it **at your own risk**. As the operator of a
self-hosted installation you are responsible for what you index, for securing the deployment, for your backups and for complying with
the law and the third-party terms (such as AI model licenses) that apply to you. Answers and code suggestions from AI models can be
wrong: check them before you act on them. To the maximum extent allowed by law, the authors and contributors are not liable for any
damage or data loss. The full text is in [DISCLAIMER.md](DISCLAIMER.md); the license ([LICENSE.md](LICENSE.md), Sections 15 and 16)
prevails.
