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

There is no nightly or other scheduled build workflow, and none is planned: every pull request and every push to `main` runs
`ci.yml`, and releases are built from tags only. (`codeql.yml` has a weekly schedule for the security analysis; it builds nothing that
is published.)

## One-time repository setup (administrators)

### When the repository goes public

Work through this list in order; every step is in the GitHub web UI of the repository (*Settings* needs the admin role). Until the
last steps are done, every run of `release.yml` stays a dry run.

- [ ] 1. **Branch ruleset: no direct pushes, pull requests only** (below).
- [ ] 2. **Tag ruleset for `v*`** (below): only maintainers create release tags.
- [ ] 3. **Workflow permissions**: *Settings → Actions → General → Workflow permissions* "Read repository contents and packages
       permissions" (the workflows request what they need per job); leave *Allow GitHub Actions to create and approve pull requests*
       unchecked. Under *Fork pull request workflows from outside collaborators* keep *Require approval for first-time contributors*
       (or stricter), so code from unknown forks does not run before a maintainer looked at it.
- [ ] 4. **Code security**: *Settings → Code security* - enable Dependabot alerts and security updates, secret scanning with push
       protection, and code scanning; then set the repository variable `CODE_SCANNING_ENABLED` = `true` so `codeql.yml` uploads its
       results (they are free for public repositories).
- [ ] 5. **Create the `release` environment** (below) - *before* step 6: GitHub creates an unprotected environment automatically when a
       workflow refers to one that does not exist.
- [ ] 6. **Enable publishing**: *Settings → Secrets and variables → Actions → Variables → New repository variable*
       `RELEASE_PUBLISHING_ENABLED` = `true`. Without it every run is a dry run.
- [ ] 7. **Dry run**: *Actions → Release → Run workflow* with the tag and `publish` unchecked (see [Cutting a release](#cutting-a-release)).
- [ ] 8. **GHCR** (after the first publish): the first publish creates `ghcr.io/<owner>/contextindex` (owner = the repository owner, from
       the GitHub context). Make the package public (*Package settings → Change visibility*) if it should be pullable without credentials
       and link it to the repository (*Package settings → Manage Actions access / Connect repository*).

No secrets are needed: GHCR, attestations and cosign use the workflow's `GITHUB_TOKEN` and its OIDC identity.

### Branch ruleset (all branches)

Nobody pushes directly to any branch of the repository; every change arrives as a pull request that passed CI.

1. *Settings → Rules → Rulesets → New ruleset → New branch ruleset*.
2. *Ruleset name* `all-branches-pull-requests-only`, *Enforcement status* **Active**.
3. *Bypass list*: leave it **empty** (recommended; see the trade-off below).
4. *Target branches → Add target → Include all branches* (the ruleset shows `~ALL`; equivalent: *Include default branch* plus
   *Include by pattern* `**`). Then *Add target → Exclude by pattern* `dependabot/**`: Dependabot creates, rebases (force-pushes) and
   deletes its own branches; its pull requests into `main` are still protected by this ruleset.
5. *Branch rules* - check:
   - **Restrict deletions**.
   - **Require a pull request before merging** with *Required approvals* **0 while there is a single maintainer** (GitHub never lets
     the author approve their own pull request, so 1 would block every change of a solo maintainer; the pull request and the status
     checks are still required). Set it to **1** as soon as a second maintainer exists, and then also check *Dismiss stale pull request
     approvals when new commits are pushed*, *Require approval of the most recent reviewable push* and *Require conversation
     resolution before merging*.
   - **Require status checks to pass** with *Require branches to be up to date before merging*; *Add checks*, source *GitHub Actions*,
     the jobs of `.github/workflows/ci.yml` (the check names are the job names; a check is offered only after it has run once, so open a
     first pull request before this step):

     | Check | Job id in `ci.yml` |
     |---|---|
     | `Build & test (ubuntu-latest)` | `build-test` |
     | `Build & test (windows-latest)` | `build-test` |
     | `Build & test (macos-latest)` | `build-test` |
     | `Build & test (ubuntu-24.04-arm)` | `build-test` |
     | `Dependencies, release scripts, plugin SDK package` | `supply-chain` |
     | `Docker image + Compose (SQLite and PostgreSQL)` | `docker` |
     | `Aspire AppHost (PostgreSQL profile)` | `aspire-postgres` |

     Do not add `CodeQL (C#)` here: `codeql.yml` runs only for pull requests into `main`, so requiring it on all branches would block
     pull requests into any other branch. To require it for `main`, create a second branch ruleset targeting *Include default branch*
     with only that check.
   - **Block force pushes**.
   - Optional: **Require linear history** (then allow only *Squash* and/or *Rebase* merges under *Settings → General → Pull Requests*).
     It keeps `main` easy to bisect but changes the current merge-commit workflow; leave it off to keep merge commits.
   - Optional for more assurance: *Require signed commits*.
6. *Create*. Check it under *Rules → Insights* after the first pull requests.

**Bypass list - the trade-off.** Empty means the rules hold for everybody, including the owner and organization admins: no emergency
push or force-push, no accidental push to `main` from a stale clone, and a stolen maintainer token cannot rewrite history without a
pull request. The cost: the owner works like every contributor, through pull requests from a fork (pushing commits to an existing branch
of this repository is refused), and a broken CI blocks merging until it is fixed by another pull request. Adding only the owner
(*Add bypass → Repository admin* role, or the owner's account) with mode *For pull requests only* lets the owner merge their own pull
request when a check is stuck, while direct pushes stay blocked; mode *Always* also allows direct and force pushes and removes most of
the protection. Every bypass is recorded in *Rules → Insights*. Recommendation: empty while things work; if a solo maintainer is
blocked, add the owner *for pull requests only*, never *Always*.

### Tag ruleset (release tags)

Tags are the approval of a release: the release workflow accepts only tags on commits of `main`.

1. *Settings → Rules → Rulesets → New ruleset → New tag ruleset*, name `release-tags`, *Enforcement status* **Active**.
2. *Target tags → Add target → Include by pattern* `v*`.
3. *Bypass list*: the maintainers who may cut releases (for a solo maintainer the *Repository admin* role, mode *Always*) - only they can
   create release tags.
4. *Tag rules*: **Restrict creations**, **Restrict updates**, **Restrict deletions**, **Block force pushes**.

### `release` environment

*Settings → Environments → New environment* `release`:

- *Required reviewers*: at least one maintainer other than the tagger, with *Prevent self-review*. With a single maintainer, add the
  owner and leave *Prevent self-review* unchecked (otherwise nobody can approve the deployment); turn it on when a second maintainer
  exists.
- *Deployment branches and tags*: *Selected branches and tags*, add the tag pattern `v*` (no branches).
- No environment secrets are needed.

## Cutting a release

Releases are tags on `main` (workflow in [CONTRIBUTING.md](../CONTRIBUTING.md#workflow-pull-requests-into-main-releases-are-tags)):
a beta first, then the stable tag on **the same commit** once the beta has proven itself. Nothing is merged for a release.

1. Make sure `main` is green.
2. Move the `## [Unreleased]` entries of `CHANGELOG.md` into `## [X.Y.Z] - YYYY-MM-DD` (the workflow publishes exactly this section and
   fails without it; for a prerelease the heading carries the full version, e.g. `## [0.9.0-beta.1] - YYYY-MM-DD`). Note migrations
   and manual upgrade steps prominently, and review the `### Highlights` (first, plain language; see
   [Release notes and highlights](#release-notes-and-highlights)).
3. Merge that change to `main` through a pull request, then tag the merge commit:
   `git tag -a vX.Y.Z -m "ContextIndex X.Y.Z" && git push origin vX.Y.Z`.
4. Wait for the dry-run part of `release.yml`; review the scan, approve the `release` environment deployment.
5. After a stable release: raise `ContextIndexVersionPrefix` in `Directory.Build.props` to the next planned version (a pull request).
   After a prerelease it stays: `0.9.0` covers `v0.9.0-beta.1` … `v0.9.0-rc.N` and `v0.9.0`.

Prereleases: tag `vX.Y.Z-beta.N` or `vX.Y.Z-rc.N` (any SemVer prerelease is accepted by `scripts/release/validate-tag.sh`). They are
published as GitHub prereleases (`gh release create --prerelease`, so they never become the repository's *Latest release*) and as image
tag `X.Y.Z-beta.N` only - the `X.Y` and `latest` image tags move only with stable releases. The update check offers them only to
installations on the *prerelease* channel ([UPDATES.md](UPDATES.md)).

### Release notes and highlights

`CHANGELOG.md` follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): one `## [X.Y.Z(-PRE)] - YYYY-MM-DD` heading per
version (`## [Unreleased]` for the work in progress) with `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` and
`### Security` sections of `-` list items. The entries are written for developers and administrators: precise, technical, with
settings, APIs, migrations and measurements.

Each version may also have a **`### Highlights`** section, placed **first** (directly below the version heading):

- 3 to 10 bullets in plain language for the people who use ContextIndex, not for its developers: what they can do now, what got
  better for them. No class names, settings keys, endpoints or migrations; one sentence or two each, a short bold lead-in is fine.
- Only user-visible changes; anything a user would not notice stays in the technical sections only.
- Inline Markdown only (`**bold**`, `*italics*`, `code`, http(s) links); no HTML, no images (they are not rendered).
- Keep adding to the `[Unreleased]` highlights while working, like the other sections; when a release is cut they move with the version.

Where the notes appear:

- **GitHub release:** `scripts/release/changelog-notes.sh` publishes the whole section of the version, the highlights included and
  first, as the body of the release (the release workflow appends the container image and verification lines). The self-test
  (`scripts/release/self-test.sh`) checks that a section with highlights is accepted and printed with them.
- **In the app:** *Release notes* (`/release-notes`, for every signed-in user) reads the `CHANGELOG.md` compiled into the web host (an
  embedded resource of `ContextIndex.Web`, so it works offline): the versions up to the installed one, newest first; a development
  build shows `[Unreleased]` as *In development*. Highlights are shown first and prominently; the technical sections are behind
  *All changes*. After an upgrade each user sees a dot on the user menu and a one-time notice until they open the page
  ([UPDATES.md](UPDATES.md#release-notes-in-the-app)).
- **Update check:** administrators see the GitHub release body (with its highlights) of newer releases on *Administration → Updates*.

The parser (`ContextIndex.Core.Versioning.ChangelogParser`) is tolerant: unknown `###` headings are shown as written, malformed version
headings and dates are skipped with a warning in the web host's log; `ChangelogParserTests` checks that the repository's
`CHANGELOG.md` parses without warnings.

### First release and the road to 1.0

The planned versions are in [VERSIONING.md](VERSIONING.md#version-plan).

1. **`v0.9.0-beta.1`** (first public release): `ContextIndexVersionPrefix` is `0.9.0` already. CHANGELOG heading
   `## [0.9.0-beta.1] - YYYY-MM-DD`; tag `git tag -a v0.9.0-beta.1 -m "ContextIndex 0.9.0-beta.1"`. Result: archives
   `contextindex-0.9.0-beta.1-<rid>.*`, `ContextIndex.Plugins.Sdk.0.9.0-beta.1.nupkg`, image `ghcr.io/<owner>/contextindex:0.9.0-beta.1`
   (no `0.9`, no `latest`), a GitHub prerelease; every binary, the UI, the API and MCP report `0.9.0-beta.1`.
2. **More betas / release candidates**: `v0.9.0-beta.2`, `v0.9.0-rc.1`, each with its own CHANGELOG section; prefix unchanged.
3. **`v0.9.0`** (stable): CHANGELOG `## [0.9.0]` (it may summarize the betas); first image with `0.9` and `latest`. Then raise the prefix
   to the next planned version.
4. **`v1.0.0`**: set the prefix to `1.0.0` (development builds become `1.0.0-dev+<commit>`), optionally tag `v1.0.0-rc.N` first, then
   `v1.0.0`. Plugins keep loading as long as the plugin API version stays `1`; their `host.minVersion "0.9.0"` is still satisfied.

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
