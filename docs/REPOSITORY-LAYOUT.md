# Repository layout

Build the product with `dotnet build ContextIndex.sln`. The nine-language Docusaurus site lives in `docs-site/`. Its Pages workflow installs dependencies, checks the documentation screenshots and uploads `docs-site/build/`.

| Folder or tool | Destination | Why |
| --- | --- | --- |
| `tools/benchmarks/` | Public | The real-hardware workflow runs the benchmark and the release script ships its client. |
| `tools/release/` | Public | The release workflow signs the file inventory of the web and CLI distributions. |
| `tools/media/ContextIndex.Media/`, `catalog/`, `dependencies/`, `screenshots/`, hooks and launchers | Public | Unit tests and contributor checks match stable UI IDs, resource keys, documentation quotes, dependency fingerprints and screenshot metadata against the source. |
| `tools/showcase/Docs/`, documentation templates, shared fixtures and capture helpers | Public | The registry scanner reads capture calls and the documentation generator needs their host and fixtures. |
| Plugin publisher tool and publisher tests | Premium | Package signing, license issuance and seat management run in the publisher checkout. |
| Marketing captures and templates, Remotion scenes, video registry, narration, production plans and render inputs | Media production | These produce promotional images and narrated tours. The documentation build consumes published images and metadata. |
| `scripts/ci/`, `scripts/release/` and package/verification scripts | Public | Workflows call these for checks, packaging, artifact verification and releases. |
| `scripts/perf/` | Public | Contributors can reproduce the load test. |
| `scripts/dev/` local relay | Public | Supports local product development. |
| Attested-development fixture and its end-to-end driver | Premium | Exercises the public attestation format alongside a privately signed plugin fixture. |
| Operator credentials, deployment-specific instructions and release administration | Ops | Installation-specific maintenance belongs with the operator. The public tree carries reproducible build and installation instructions. |

Run `dotnet run --project tools/media/ContextIndex.Media -- validate` and `dotnet run --project tools/media/ContextIndex.Media -- catalog validate` from the product root. The feature catalog, translations and documentation screenshot definitions are inputs to these checks.
