---
title: "System requirements"
description: "Operating systems, processor, memory and disk for indexing and local AI models, optional GPU acceleration and databases, with measured numbers."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex runs on an ordinary developer machine. Nothing but the program itself is required: no .NET installation (the release
archives include the runtime), no database server, no GPU, no Docker and no cloud service. This page lists what each part needs, with
the numbers measured during development.

## At a glance {#at-a-glance}

| | Minimum | Recommended |
|---|---|---|
| Operating system | Windows x64 or ARM64, Linux x64 or ARM64, macOS on Apple Silicon (see [below](#operating-systems)) | Windows 10/11 x64 or a current Linux x64 distribution |
| Processor | Any x64 or ARM64 processor | 8 cores or more for large repositories and the local AI chat |
| Memory (RAM) | 4 GB for indexing and search | 16 GB with the local AI chat (4B models) |
| Disk | About 1 GB for the program, the default embedding model and small projects | Several GB per large repository, plus the chat models (0.5 to 5 GB each) |
| GPU | None | A GPU with Vulkan 1.2 and a current driver speeds up the local AI chat 5 to 6 times |
| Database | None (SQLite is built in) | PostgreSQL 13 or later with pgvector for team servers and very large projects |
| Browser | A current browser | – |

## Operating systems {#operating-systems}

| Platform | Release archive | Status |
|---|---|---|
| Windows x64 | `win-x64` (`.zip`) | Verified: full build and test suites |
| Linux x64 (glibc) | `linux-x64` (`.tar.gz`) | Verified on Ubuntu 26.04 |
| Linux ARM64 | `linux-arm64` (`.tar.gz`) | Built and tested in continuous integration |
| macOS on Apple Silicon | `osx-arm64` (`.tar.gz`) | Built and tested in continuous integration |
| Windows ARM64 | `win-arm64` (`.zip`) | Built, installed and started in continuous integration (Windows 11 on ARM); [limits](#windows-arm64-and-intel-macs) |
| macOS on Intel | None: only the [client agent](../installation/client-agent.md) (`osx-x64`) | The server does not run on Intel Macs; [why](#windows-arm64-and-intel-macs) |
| Docker | Image for `linux/amd64` and `linux/arm64` | Built and tested in continuous integration |

Linux with musl (such as Alpine) has no release archive. It can be built from source with `dotnet publish -r <runtime>` and the .NET 11
SDK; it is not tested.

### Windows ARM64 and Intel Macs {#windows-arm64-and-intel-macs}

| | Windows ARM64 (`win-arm64`) | macOS on Intel (`osx-x64`) |
|---|---|---|
| Server and CLI | Yes: archive, MSI and CLI .NET tool | No |
| Embeddings (ONNX) | GPU through DirectML, as on Windows x64, or the CPU | - |
| Local AI chat (llama.cpp) | CPU only: llama.cpp has no Vulkan build for ARM64 | - |
| Client agent | Archive, MSI and .NET tool | Archive, pkg and .NET tool |

**Windows ARM64** has every feature: indexing, search, the MCP tools, embeddings and the local AI chat. Only the local AI chat runs on
the CPU. The dashboard says so: under **AI → Local AI models**, the GPU status shows that GPU acceleration is not available on this
system and that models run on the CPU. Windows on ARM also runs the `win-x64` archive through emulation; the native `win-arm64` archive
is faster and uses less memory.

**Intel Macs** get only the client agent. ONNX Runtime, which computes the embeddings, has no Intel Mac build after version 1.23.2, and
ContextIndex does not ship an old ONNX Runtime without security updates. The agent needs no ONNX Runtime: it only uploads files, and the
server indexes them. Run the server on another computer (Windows, Linux, a Mac with Apple Silicon or Docker) and connect the Intel Mac
with the [client agent](../installation/client-agent.md).

The release archives are **self-contained**: they contain the .NET 11 runtime. A build from source that is not self-contained needs
the ASP.NET Core 11 runtime on the machine. The optional [CLI as a .NET tool](../cli/index.md#net-tool) is framework-dependent too: it
needs the .NET 11 SDK (which includes the .NET 11 and ASP.NET Core 11 runtimes it runs on) and exists for `win-x64`, `win-arm64`,
`linux-x64`, `linux-arm64` and `osx-arm64`.

On Linux, a few system libraries are used:

| Library | Needed for | Package (Debian/Ubuntu) |
|---|---|---|
| ICU | .NET globalization (always) | `libicu*` (installed on almost every distribution) |
| OpenMP runtime | The local AI chat (optional) | `libgomp1` |
| Vulkan loader and a GPU driver | GPU acceleration of the local AI chat (optional) | `libvulkan1` and Mesa or the NVIDIA driver |
| Git | Git-aware indexing: branches, commits, uncommitted changes, Git refs and remote mirrors (optional, recommended) | `git` |

Git is also optional on Windows and macOS. Without it, folders are read as plain folders: the page reads
<span class="ci-ui" data-key="GitNotAvailableHint">Install Git and make it available on the PATH to index Git refs and show repository information.</span>

## Processor {#processor}

There is no minimum instruction set. The local AI runtime selects the fastest CPU variant at start (AVX-512, AVX2, AVX or none on x64;
ARM64 has its own build).

How the processor is used:

- **Indexing** uses at most a share of the processor threads, by default **50 %** (setting <span class="ci-ui" data-key="IndexingMaxCpuPercent">Indexing CPU
  limit</span> under Administration → Settings, 10 to 100 %). Search, chat and the interface are not limited, so the machine stays
  responsive while a large repository is indexed.
- **Embedding** (computing the vectors for semantic search) is CPU-bound and runs one worker per physical core within that limit.
- **The local AI chat** uses half of the logical processors by default when there are more than 4 (setting *Threads*).
- **Idle**, the web host uses about 1 % CPU.

## Memory {#memory}

### Indexing and search {#indexing-and-search}

Measured with a large repository (dotnet/efcore: 6,386 files, 5,530 indexed; SQLite; AMD Ryzen AI 9 HX 370 with 12 cores):

| Operation | Time | Peak memory of the process |
|---|---|---|
| Full index, without an embedding model | 180 to 220 s | 2.0 GB |
| Incremental run, no changes | 11 to 13 s | 0.36 GB |
| Incremental run, 10 changed C# files | 18 s | 1.2 GB |
| Embedding with the default model (multilingual-e5-small int8) on the CPU | ≈ 56 chunks/s | 0.8 GB |

As a starting point for a server: **2 vCPU and 4 GB RAM** for tens of thousands of documents and about 20 concurrent users. This is an
estimate, not a measurement at that scale; measure with your own sources before sizing a team server.

On SQLite, the vectors of a project are loaded into memory at the first semantic search: about a quarter of their float size (int8),
for example ≈ 90 MB for 117,000 vectors of 768 dimensions. They are released after 15 minutes without semantic searches, or after one
minute under memory pressure. Very large projects are better on [PostgreSQL with pgvector](../installation/postgresql), which keeps the
vectors in the database.

### Local AI chat (optional) {#local-ai-chat-optional}

A language model needs memory for its file and its context cache, **on top of** ContextIndex. The estimates at the default context of
8,192 tokens:

| Model (catalog) | Parameters | Download | Memory at 8k context |
|---|---|---|---|
| Qwen2.5 0.5B Instruct Q4_K_M | 0.5 B | 0.46 GB | ≈ 1.0 GB |
| IBM Granite 3.3 2B Instruct Q4_K_M | 2.5 B | 1.44 GB | ≈ 2.5 GB |
| Qwen3-VL 2B Instruct Q4_K_M | 2 B | 1.45 GB | ≈ 2.8 GB |
| Qwen3 1.7B Q8_0 | 1.7 B | 1.71 GB | ≈ 3.0 GB |
| IBM Granite 4.0 Micro Q4_K_M | 3 B | 1.96 GB | ≈ 3.0 GB |
| Gemma 3 4B Instruct Q4_K_M | 3.9 B | 2.32 GB | ≈ 3.1 GB |
| Phi-4-mini Instruct Q4_K_M | 3.8 B | 2.32 GB | ≈ 3.8 GB |
| Qwen3 4B Q4_K_M (recommended) | 4.0 B | 2.33 GB | ≈ 3.9 GB |
| Qwen3 8B Q4_K_M | 8.2 B | 4.68 GB | ≈ 6.2 GB |
| Qwen3-VL 8B Instruct Q4_K_M | 8 B | 5.38 GB | ≈ 6.9 GB |

- **16 GB of RAM** is a comfortable minimum for the 4B models next to ContextIndex itself; Qwen3 8B wants 16 GB or more.
- Each additional parallel chat of a model needs one more context cache (for example 0.75 GB for Qwen3 1.7B at 8,192 tokens).
- ContextIndex checks the memory before it loads a model. By default loaded models may use **75 %** of the memory (setting <span class="ci-ui" data-key="AiRtBudget">Memory
  budget for models</span>, 20 to 95 %), at most 2 models are loaded at the same time. In a container, the container's memory limit
  counts, not the host's memory.
- The model catalog marks each model with <span class="ci-ui" data-key="AiFits">Fits this machine</span>, <span class="ci-ui" data-key="AiTight">Tight on memory</span>
  (more than 75 % of the available memory) or <span class="ci-ui" data-key="AiTooLarge">Too large for this machine</span>.

## GPU (optional) {#gpu-optional}

A GPU is **never required**. ContextIndex uses one in two places:

| Part | GPU support | Without a GPU |
|---|---|---|
| **Local AI chat** (llama.cpp) | Windows x64, Linux x64 · Vulkan / macOS (Apple Silicon) · Metal. [GPU support by operating system](../plugins/gpu-support.mdx) | CPU |
| **Embeddings** (ONNX) | Windows (x64 and ARM64) · DirectML / macOS (Apple Silicon) · CoreML / Linux (glibc) · WebGPU (Vulkan). [GPU support by operating system](../plugins/gpu-support.mdx) | CPU |

Measured with a reference laptop (AMD Ryzen AI 9 HX 370, 32 GB, NVIDIA GeForce RTX 5080 Laptop GPU with 16 GB):

| Model | Generation on the CPU | Generation on the GPU | Video memory |
|---|---|---|---|
| Qwen3 1.7B Q8_0 | 25 to 28 tokens/s | 144 to 156 tokens/s | 2.5 GB |
| Qwen3 4B Q4_K_M | 21 to 23 tokens/s | 116 tokens/s | 3.3 GB |
| Qwen3 8B Q4_K_M | 12 to 13 tokens/s | 61 to 63 tokens/s | 5.4 GB |

- **Integrated GPUs** share the system memory. They are used only when no discrete GPU is usable, or when you choose them, and only
  if a short self-test shows they are at least 90 % as fast as the CPU. Some integrated GPUs are slower than the CPU or fail with their
  driver; ContextIndex then stays on the CPU and says why.
- **Small GPUs** (2 to 4 GB) run part of a model when at least half of its layers fit into the free video memory.
- The first answer after installing ContextIndex or a new driver is slower once (about 13 s measured), while the driver compiles its
  shaders.

When the GPU is not used although one is installed, see [The GPU is not used](../troubleshooting/gpu-not-used).

## Disk {#disk}

| What | Size |
|---|---|
| The program (release archive, extracted) | Self-contained .NET application with the native libraries of its platform. The local AI runtime adds 6 MB (macOS ARM64) to 30 MB (Linux x64); the Vulkan GPU backend adds 52 MB (Windows x64) or 55 MB (Linux x64). |
| Default embedding model (multilingual-e5-small, int8) | About 135 MB download |
| Other embedding models of the catalog | 217 MB (EmbeddingGemma 300M) to 2.4 GB (Qwen3-Embedding 0.6B) |
| Chat models | 0.46 GB to 4.68 GB each (see the table above) |
| Index of a project | Depends on the sources and the embedding model. Measured: dotnet/efcore with 5,530 documents and 72,340 chunks (384-dimensional vectors) = **853 MB** SQLite database; a project with 16,000 documents and 117,000 chunks (768-dimensional vectors) = **1.4 GB** |
| Backups | A backup before every database upgrade, and every `contextindex backup`: a full copy of the SQLite databases. Backups are never deleted automatically. |

Everything is stored in the [data directory](../administration/data-directory). Make sure its drive has room for the indexes, the
models and at least one more copy of the databases: an upgrade does not run without a verified backup, and the message says how much
space is missing.

## Databases {#databases}

| | SQLite (default) | PostgreSQL with pgvector |
|---|---|---|
| Installation | None: built in | PostgreSQL **13 or later** with the **pgvector** extension |
| Role | – | A role with **CREATEDB** (each project gets its own database) |
| Suited for | One machine; projects up to about 50,000 chunks or 1 GB per project database | Team servers, many users, very large projects |

ContextIndex recommends PostgreSQL for a SQLite project that grows past 50,000 chunks or 1 GB (it shows this on the project page and
notifies administrators once). See [SQLite](../installation/sqlite) and [PostgreSQL with pgvector](../installation/postgresql).

## Network {#network}

- **Local mode** (the default) listens only on `127.0.0.1:5184`: nothing is reachable from other computers, no firewall rule is
  needed.
- **A team server** runs in Central mode behind a reverse proxy with HTTPS. The web interface keeps a live connection (WebSocket);
  the proxy must pass WebSocket upgrades.
- **Downloads** of models need HTTPS access to `huggingface.co` and its CDN (`*.hf.co`), or a mirror configured by an administrator.
  Models can also be copied in by hand on machines without internet access.

## Related pages {#related-pages}

- [Quick start](./quick-start)
- [Installation](../installation/)
- [Local AI models](../user-guide/local-ai-models)
- [The GPU is not used](../troubleshooting/gpu-not-used)
