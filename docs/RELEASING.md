# Releasing

How a ContextIndex release is built, verified and published. Nothing is ever published from a branch push or a pull request.

## Architecture

```
tag vX.Y.Z (on main) ──► release.yml
                          ├─ prepare     validate tag (SemVer, exists, on main), version, build time, image name, release notes
                          ├─ ci          the complete CI (ci.yml via workflow_call) on the tagged commit: 4 OS, Docker, Aspire
                          ├─ archives    win-x64 · linux-x64 · linux-arm64 · osx-arm64, self-contained; binaries must report the tag version
                          ├─ sdk-package ContextIndex.Plugins.Sdk.<version>.nupkg (attached to the release; never pushed to a feed)
                          ├─ sbom        SPDX SBOM per archive/package (Syft)
                          ├─ image       linux/amd64 build + Trivy scan (fixable High/Critical fail), linux/amd64+arm64 build (no push)
                          └─ publish     ONLY with RELEASE_PUBLISHING_ENABLED=true and approval in the "release" environment:
                                         SHA256SUMS, artifact attestations (build provenance), multi-arch push to GHCR with
                                         BuildKit SBOM + provenance, image attestation, keyless cosign signature, GitHub Release
```

Other workflows:

| Workflow | Trigger | Purpose |
|---|---|---|
| `ci.yml` | push to `main`/`feature/**`, pull requests, manual, `workflow_call` | build and all test suites on Windows, Linux x64/arm64, macOS arm64; Docker image + Compose (development and production files); workflow policy; vulnerable packages; release-script self-test; SDK pack |
| `codeql.yml` | push/PR to `main`, weekly | CodeQL C# (`build-mode: none`, security-and-quality); results go to Code scanning only when the repository variable `CODE_SCANNING_ENABLED` is `true` (requires code scanning to be enabled; GitHub Code Security for private repositories), otherwise they are kept as the `codeql-csharp-sarif` artifact |
| `release.yml` | tag `v*`, manual (`tag`, `publish`) | above; a manual run without `publish` is a full dry run |
| Dependabot | weekly | NuGet, GitHub Actions, Dockerfile and Compose digests (pull requests only) |

## One-time repository setup (administrators)

1. **Protect release tags**: *Settings → Rules → Rulesets → New tag ruleset*, target `v*`, restrict creation/update/deletion to
   maintainers. Tags are the approval of a release: only commits on `main` are accepted by the workflow.
2. **Create the `release` environment**: *Settings → Environments → New environment* `release` with *Required reviewers* (at least one
   maintainer other than the tagger), *Prevent self-review*, and *Deployment branches and tags* limited to the tag pattern `v*`.
   GitHub creates an unprotected environment automatically if it does not exist, which is why step 3 is required as well.
3. **Enable publishing**: *Settings → Secrets and variables → Actions → Variables* `RELEASE_PUBLISHING_ENABLED` = `true`. Without it every
   run is a dry run.
4. **Workflow permissions**: *Settings → Actions → General → Workflow permissions* "Read repository contents" (the workflows request
   what they need per job) and allow GitHub Actions to create releases only through these workflows.
5. **GHCR**: the first publish creates `ghcr.io/<owner>/contextindex` (owner = the repository owner, from the GitHub context). Make the
   package public if it should be pullable without credentials and link it to the repository (*Package settings*).
6. **Code scanning / Dependabot alerts**: enable in *Settings → Code security*.

No secrets are needed: GHCR, attestations and cosign use the workflow's `GITHUB_TOKEN` and its OIDC identity.

## Cutting a release

1. Make sure `main` is green.
2. Move the `## [Unreleased]` entries of `CHANGELOG.md` into `## [X.Y.Z] - YYYY-MM-DD` (the workflow publishes exactly this section and
   fails without it). Note migrations and manual upgrade steps prominently.
3. Merge to `main`, then tag the merge commit: `git tag -a vX.Y.Z -m "ContextIndex X.Y.Z" && git push origin vX.Y.Z`.
4. Wait for the dry-run part of `release.yml`; review the scan, approve the `release` environment deployment.
5. After the release: raise `ContextIndexVersionPrefix` in `Directory.Build.props` to the next planned version.

Prereleases: tag `vX.Y.Z-rc.N`. They are published as GitHub prereleases and as image tag `X.Y.Z-rc.N` only (no `X.Y`, no `latest`).

Dry run on GitHub: *Actions → Release → Run workflow* with an existing tag and `publish` unchecked.

## Artifacts and verification

| Asset | Contents |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` | `web/` (web host), `cli/` (CLI + stdio MCP), `LICENSE`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION` |
| `ContextIndex.Plugins.Sdk.<version>.nupkg` | plugin SDK package (install from the file or a private feed; not on nuget.org) |
| `*.spdx.json` | SPDX 2.3 SBOM of each archive/package |
| `SHA256SUMS` | SHA-256 of every asset |
| image `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 + linux/arm64; tags `X.Y.Z`, and for stable releases `X.Y` and `latest`; SBOM and provenance attestations; cosign signature |

Archives are **self-contained** (no .NET installation needed) and not single-file (plugins and the ONNX Runtime native libraries load
from disk). The container image is framework-dependent on `mcr.microsoft.com/dotnet/aspnet:10.0` (pinned digest).

```bash
sha256sum -c SHA256SUMS --ignore-missing
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/<owner>/<repo>/' --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

macOS: the `osx-arm64` binaries are ad-hoc signed by the SDK, not notarized; Gatekeeper requires `xattr -dr com.apple.quarantine <folder>`
(or running from a terminal). Windows binaries are not Authenticode-signed. Both are documented limitations.

## Supply chain policy

- Third-party actions are pinned to full commit SHAs with the version as a comment; `scripts/ci/check-workflows.py` (CI) refuses unpinned
  actions, missing top-level `permissions` and write permissions outside `release.yml`. Dependabot proposes updates; review the diff of the
  action before merging.
- Every job starts with `contents: read`; only the `publish` job gets `contents`, `packages`, `attestations` and `id-token` write.
  Checkouts never persist credentials.
- Base images (`docker/Dockerfile`) and the PostgreSQL image of `compose.release.postgres.yaml` are pinned by digest.
- `scripts/ci/check-vulnerable-packages.sh` fails CI on High/Critical NuGet advisories (direct and transitive); restore audits as well.
- PDFsharp-MigraDoc stays on the MIT 6.2.x line (6.5+ is AGPL); Dependabot ignores the newer versions.

## Local dry run

```bash
scripts/release/validate-tag.sh v1.2.3
scripts/release/changelog-notes.sh 1.2.3
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist     # any valid version; nothing leaves the machine
scripts/release/checksums.sh dist
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

Building a test version writes it into the shared `bin/obj` folders; run a normal `dotnet build` afterwards.
