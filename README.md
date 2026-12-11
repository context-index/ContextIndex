<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/contextindex-lockup-horizontal-dark.svg">
    <img src="docs/brand/contextindex-lockup-horizontal-light.svg" alt="ContextIndex" width="376" height="80">
  </picture>
</h1>

**ContextIndex is a source-available, offline-first knowledge engine for developers and AI coding agents.** It indexes code, documentation and configuration from read-only folders and Git repositories. Search results cite files and lines, and the knowledge graph shows relationships between projects. You can query the index from the web UI, HTTP API, CLI or Model Context Protocol (MCP).

**Status: beta.** [Project website](https://contextindex.ch) ? [Documentation site](https://docs.contextindex.ch/) ? [Read the documentation in this repository](docs-site/docs/getting-started/index.md)

<p align="center">
  <a href="https://youtu.be/CbO4Fdy7XvA">
    <img src="https://huggingface.co/datasets/context-index/media/resolve/main/videos/intro/2026-12-06/en/contextindex-intro-v5.en.poster.webp" alt="ContextIndex intro video: select to play" width="800">
  </a>
  <br>
  <a href="https://youtu.be/CbO4Fdy7XvA">▶ Watch the intro on YouTube (1:48)</a> · <a href="https://huggingface.co/datasets/context-index/media/resolve/main/videos/intro/2026-12-06/en/contextindex-intro-v5.en.mp4">MP4 file</a>
</p>

## Quick start

**From source today.** Install the .NET 11 SDK, open a terminal at the root of this checkout and run:

```sh
dotnet run --project src/ContextIndex.Web
```

Open `http://127.0.0.1:5184` and complete first-run setup using the one-time setup token shown in the host log. Add a project, register a read-only source folder and start indexing. Once indexing finishes, search for a symbol you know and open its file citation. The [quick start](docs-site/docs/getting-started/quick-start.mdx) walks through the same steps.

**From a release archive.** When the beta is published, download the archive for your platform and `SHA256SUMS.txt` from [GitHub Releases](https://github.com/context-index/ContextIndex/releases). [Verify the download](docs-site/docs/installation/verify-download.md), extract it and open a terminal in the extracted folder containing `web` and `cli`.

| Platform | Archive | Start the web host |
| --- | --- | --- |
| Windows x64 or ARM64 | `contextindex-<version>-win-x64.zip` or `contextindex-<version>-win-arm64.zip` | `.\web\ContextIndex.Web.exe` |
| Linux x64 or ARM64 | `contextindex-<version>-linux-x64.tar.gz` or `contextindex-<version>-linux-arm64.tar.gz` | `./web/ContextIndex.Web` |
| macOS Apple Silicon | `contextindex-<version>-osx-arm64.tar.gz` | `./web/ContextIndex.Web` |

The archives include the .NET runtime and use the same local address and setup flow. On Windows ARM64 the local AI chat runs on the CPU only; Intel Macs get only the client agent, not the server (see [System requirements](docs-site/docs/getting-started/system-requirements.md#windows-arm64-and-intel-macs)).

**From the Docker image.** After publication, run these commands from the folder you want to index. Set `VERSION` to the published version without the leading `v`. The example uses a POSIX shell.

```sh
docker run -d --name contextindex -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data -v "$PWD:/sources/project:ro" \
  "ghcr.io/context-index/contextindex:${VERSION:?Set VERSION to the published version}"
docker logs contextindex
```

Open the same local address, complete setup and register `/sources/project` as the source folder. The [Docker installation guide](docs-site/docs/installation/docker.md) covers Compose, PostgreSQL and upgrades.

The archive also includes the CLI in `cli/`. See [Installing the CLI](docs-site/docs/cli/install.md) for adding it to your path or installing the .NET tool.

## How it works

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/diagrams/how-it-works-dark.svg">
  <img src="docs/images/diagrams/how-it-works-light.svg" width="100%"
       alt="How ContextIndex works: your code, documentation and database schemas are analyzed, embedded and indexed into a knowledge graph on your machine; you and AI coding agents (through MCP and the HTTP API) get answers with sources cited to file and line.">
</picture>

Step by step: [How indexing works](docs-site/docs/getting-started/how-indexing-works.mdx), animated on the website in
[How indexing works](https://contextindex.ch/how-indexing-works) and [Indexing pipeline](https://contextindex.ch/indexing-pipeline).
More detail: [Architecture](docs-site/docs/developer-guide/architecture.md).

## Key features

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

See the [release notes](CHANGELOG.md) for changes by version.

## Support

For installation questions or bug reports, see [Getting help](SUPPORT.md). Report suspected vulnerabilities through the [security policy](SECURITY.md).

If ContextIndex saves you time, you can support its development.

- **GitHub Sponsors:** https://github.com/sponsors/husam-ebish (monthly or one-time)

| Buy Me a Coffee | Card payment (Stripe) | PayPal |
| :---: | :---: | :---: |
| <img src="docs/brand/support/buymeacoffee-qr.svg" width="123" height="123" alt="QR code for Buy Me a Coffee"> | <img src="docs/brand/support/stripe-qr.svg" width="123" height="123" alt="QR code for card payment with Stripe"> | <img src="docs/brand/support/paypal-qr.svg" width="147" height="147" alt="QR code for PayPal"> |
| [buymeacoffee.com/Husam](https://buymeacoffee.com/Husam) | [Pay by card](https://buy.stripe.com/00wbIU2k696t9nB3XM4Vy00) | Scan with the PayPal app |

Administrators can hide the app’s *Support ContextIndex* page with `ContextIndex:Support:Enabled=false`.

## Contributing

We welcome contributions under our [Contributing Guidelines](CONTRIBUTING.md). ContextIndex Core uses the
[CISAL source-available license](LICENSE.md), not an OSI-approved license. Before externally authored code or
documentation may be incorporated into the official project, the relevant rights holder(s) must accept the reviewed
[Contributor Copyright Assignment Agreement](CONTRIBUTOR_ASSIGNMENT.md) through the project's separately recorded electronic
acceptance workflow. Merely opening a Pull Request or merging it does not by itself transfer copyright.

> [!NOTE]
> External contributions are accepted once the electronic acceptance workflow for the agreement is enabled.

## License

Source-available under the **ContextIndex Source Available License (CISAL) 1.1**: see [LICENSE.md](LICENSE.md). It is **not** an
OSI-approved license. In short: personal, educational, research, nonprofit and internal business use are allowed;
selling ContextIndex, paid hosting and developing plugins require a separate written permission. No use is allowed by persons or
entities subject to Swiss sanctions, by residents of countries under Swiss sanctions measures, or for prohibited purposes (weapons,
harmful or prohibited substances including narcotics, pornographic or sexual content, unlawful purposes): see Sections 2.6–2.9.
Third-party components keep their own licenses: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

"ContextIndex" and its logos are names and marks of Husam Ebish; see Section 13 of the license.

## Disclaimer

ContextIndex is provided **as is, without warranties of any kind**, and you use it **at your own risk**. As the operator of a
self-hosted installation you are responsible for what you index, for securing the deployment, for your backups and for complying with
the law and the third-party terms (such as AI model licenses) that apply to you. Answers and code suggestions from AI models can be
wrong: check them before you act on them. To the maximum extent allowed by law, the authors and contributors are not liable for any
damage or data loss. The full text is in [DISCLAIMER.md](DISCLAIMER.md); the license ([LICENSE.md](LICENSE.md), Sections 15 and 16)
prevails.
