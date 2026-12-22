---
title: "Contributing and releases"
description: "The license and the Contributor Copyright Assignment Agreement, the CCA check, the branch and pull-request workflow, code guidelines, versioning, the Release pipeline with betas, promotion and hotfixes, release notes and the one-time repository setup."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

This page is for everyone who changes ContextIndex and for the maintainers who release it. The binding texts are in the repository:
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) and
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). Where this
page and those files differ, the files win.

## License and contributor agreement {#license-and-contributor-agreement}

ContextIndex Core is distributed under the **ContextIndex Source Available License (CISAL) 1.1**. It is source-available, **not** an
OSI-approved license. Read `LICENSE.md` before contributing.

:::warning[No contribution is incorporated without an accepted agreement]

Externally authored code or documentation can be incorporated into the official repository only after the actual rights holder(s) have
validly accepted the **Contributor Copyright Assignment Agreement** (CCA). The CCA provides for a conditional transfer of the
contributor's transferable economic rights to Husam Ebish **at the moment an accepted contribution is incorporated** into the official
repository. Opening a pull request or a maintainer clicking *Merge* does not by itself transfer anything. Until the electronic acceptance
workflow is enabled, externally authored contributions are not incorporated.

:::

Before you submit:

- Confirm whether an employer, contracting client, company, co-author or other third party owns or controls rights in your code or
  documentation; if so, obtain their authorization, or ask them to accept through an authorized representative.
- Identify every contributor whose copyright-protected material is in the pull request, including co-authors and the authors of commits
  you import or cherry-pick. The acceptance of the person who opens the pull request does not cover everyone automatically.
- Disclose third-party material and its license, and material of uncertain provenance (including code created with external tools).
- Never submit confidential material without authority, trade secrets, passwords, tokens, other secrets or unlawfully disclosed personal
  information.

ContextIndex only accepts plugins signed by ContextIndex.

### The CCA check {#the-cca-check}

`.github/workflows/cla.yml` runs **CLA Assistant Lite** (`contributor-assistant/github-action`, pinned to the commit of v2.6.1) on every
pull request:

1. When an author has not accepted the current agreement, the check fails and the bot comments with a link to the agreement.
2. The author reads `CONTRIBUTOR_ASSIGNMENT.md` and posts **exactly** this sentence as a separate comment on the pull request:

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Nothing may be added, removed or changed, not a word and not a character; spaces and empty lines around the sentence do not
   matter. A comment such as `I do not agree with Section 5: I have read …` is not an acceptance: no record is stored and the check
   stays red. An edited comment does not count; post a new one.

3. The maintainers store the acceptance record in a private repository. It includes the contributor’s GitHub username and ID, the pull request, the comment ID and the time of acceptance. Comment `recheck` on the pull request to run the check again.
4. When all authors have accepted, the bot confirms it. Maintainers still verify co-authors and employer rights by hand before merging
   (CCA Section 9); the check cannot see them. The pull request is locked after the merge.

The sentence names the agreement's version and the SHA-256 of `CONTRIBUTOR_ASSIGNMENT.md` (LF line endings), so every record is bound to
the exact text. A changed agreement needs a new version, a new hash in the workflow and a new signatures folder;
`RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` fails otherwise. Accepting an unchanged version once
is normally enough for later pull requests, but every pull request must pass the check. The workflow needs the secret
`PERSONAL_ACCESS_TOKEN` (a fine-grained token limited to the signatures repository, *Contents: read and write*), and it runs with GitHub
Actions.

Earlier versions of the agreement stay in the repository byte for byte (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`), and their acceptance
records stay in their own signatures folder. Since CCA 1.1 (12 December 2026; it names CISAL 1.1 instead of 1.0 and changes nothing else),
the check accepts only the sentence of the current version: an author who accepted 1.0 accepts 1.1 once.

## Workflow {#workflow}

- **Nobody pushes to `main` directly**: not maintainers, not automation, not Dependabot. Every change is a branch and a pull request
  into `main`. Contributors work in a fork; maintainers push their branches to this repository under `maintainer/…`, the only prefix
  the branch ruleset lets them create ([one-time setup](#one-time-setup)); Dependabot uses `dependabot/…`. For substantial changes,
  open an issue first.
- **Before review, the full verification runs** on the branch merged with the current `main`: a Release build without warnings and the
  four test suites (unit, integration including PostgreSQL, bUnit, end-to-end; [Tests](./testing.md)). GitHub Actions runs it for every
  pull request on Linux x64, Linux ARM and Windows (macOS too for pushes to `main`, the release gate and manual runs), and the pull
  request description summarizes it: counts, reruns of known flaky tests ([policy](./testing.md#flaky-tests)), screenshots of UI
  changes in the light theme.
- **The pull request template** (`.github/pull_request_template.md`) asks for a summary, the verification, and *Authorship and
  provenance*: the authors, an employer or client that may own rights, third-party material, material from external tools. Its
  checkboxes are informational only; they are not acceptance of the CCA.
- **A maintainer approves and merges**, with merge commits (`--no-ff`); the branch is deleted afterwards. A pull request is a proposal,
  not an accepted contribution: without the required agreement or authority, maintainers do not incorporate it by merge, squash, rebase
  or cherry-pick. New commits or authors may need a renewed check.
- **Dependency updates** (Dependabot) are grouped weekly per ecosystem (`.github/dependabot.yml`), verified like any other change and
  reach a stable release only through a beta. Major updates come as separate pull requests and need an explicit decision; action
  updates change pinned commit SHAs and base-image updates change pinned digests, so review their diff.
- Commit messages are in English and describe the change.

### Setup {#setup}

1. Install the .NET 11 SDK (`global.json` pins 11.0.100 and accepts later 11.0 feature bands) and Git. Optional: PostgreSQL with
   pgvector, Docker. Details: [Run from Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (warnings are errors).
3. Run the tests ([Tests](./testing.md#running-the-tests)).

### Code guidelines {#code-guidelines}

- Keep modules decoupled: Core has no dependencies, modules depend on Core ports, infrastructure implements them
  ([Architecture](./architecture.md#project-dependencies)).
- Never write to indexed sources; never present inferred relationships as verified; keep MCP tools read-only and token-efficient.
- Analyzer changes: raise the analyzer `Version` so existing documents are analyzed again, keep entity keys stable, and add tests with
  exact line numbers and certainty ([Analyzers and languages](./analyzers.md)).
- Database changes: migrations for both providers and the recorded history ([Database migrations](./database-migrations.md)).
- Licence header: every new file starts with the licence header. Enable the tracked pre-commit hook once (`git config core.hooksPath scripts/git-hooks`) and every commit adds it to the staged files; by hand: `python3 tools/release/licence_headers.py --fix <paths>`. The licence check (`LicenceHeaderTests` and CI) fails without it.
- UI texts: in `SharedResource.resx` and all eight translations ([Localization](./localization.md)); UI components follow the
  [design system](./design-system.md).
- Every package version is in `Directory.Packages.props` (central package management); new dependencies need a compatible license and an
  entry in `THIRD-PARTY-NOTICES.md`.
- User-visible changes get a `CHANGELOG.md` entry under `## [Unreleased]` ([release notes](#release-notes)).

## Versioning {#versioning}

ContextIndex follows [Semantic Versioning 2.0.0](https://semver.org). One version describes the whole product: every assembly, the web
UI, the HTTP API, both MCP transports, the CLI (archive and .NET tool packages) and the container image of a
build carry the same version.

| Build | Version | Channel | How |
|---|---|---|---|
| Prerelease `vX.Y.Z-beta.N` / `-rc.N` (any SemVer prerelease), built by the Release pipeline | `X.Y.Z-beta.N` | `prerelease` | The pipeline validates the version and passes `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Stable release `vX.Y.Z`, promoted from a tested beta | `X.Y.Z` | `stable` | Built from the same commit as the tested beta with `-p:ContextIndexReleaseVersion=X.Y.Z`; reproducible except for the version. |
| Everything else (local builds, CI, `docker build` from source) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` in `Directory.Build.props` plus the commit. |

- The single source of truth is `Directory.Build.props` (`ContextIndexVersionPrefix`, the version the next release is planned as) and,
  for releases, the tag. Only the Release pipeline sets `ContextIndexReleaseVersion`; a local build of a tagged commit is still a
  development build. Development versions are SemVer prereleases (`0.9.0-dev+f75f9a4244c8` sorts before `0.9.0`), so they can never be
  mistaken for a release. MSBuild rejects a `ContextIndexReleaseVersion` that is not `MAJOR.MINOR.PATCH[-PRERELEASE]`
  (`Directory.Build.targets`).
- The commit comes from the .NET SDK's Source Link support (`SourceRevisionId`, read from `.git`). Builds without `.git` (the container
  build context excludes it) pass `-p:SourceRevisionId=<sha>`. Only the repository's own `.git` counts: a source ZIP extracted inside
  another Git repository builds as `X.Y.Z-dev` without a commit.
- The pipeline also passes `ContextIndexBuildTimestamp` (the commit time, so rebuilds are reproducible) and `ContextIndexRepository`
  (`owner/name`, used by the optional update check). Development builds show the assembly file time, marked "(file time)".
- `AssemblyVersion` is `MAJOR.0.0.0` for the product assemblies; the plugin contract assemblies (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) use the **plugin API version** (`ContextIndexPluginApiVersion`) instead, so plugins keep binding across product
  releases. `FileVersion` is `MAJOR.MINOR.PATCH.0`; `InformationalVersion` is the full SemVer with the commit.

At runtime `ContextIndex.Core.Versioning.ProductInfo.Current` exposes version, channel, commit, build time and repository:

| Surface | Shows |
|---|---|
| `contextindex --version` | The version only (scriptable). |
| `contextindex version` | Version, channel, commit, build time, runtime and RID, plugin API version ([`info` and `version`](../cli/info.md)). |
| `contextindex info` | JSON with `version`, `channel`, `commit` and the installation facts. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio and HTTP) | `serverInfo.version` |
| Web UI | *Administration → Updates*, *Diagnostics*, the sidebar instance card |
| Container image | OCI labels `org.opencontainers.image.version` and `.revision` |

The tests in `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` and the MCP protocol tests check
that all of these agree.

### Version plan {#version-plan}

| Step | Tag | Version | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Now (development builds) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| First public release (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (channel `prerelease`) | stays `0.9.0` |
| Further betas and release candidates | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | stays `0.9.0` |
| Stable 0.9 | `v0.9.0`, promoted from the proven beta or RC | `0.9.0` (channel `stable`) | raised afterwards (`0.9.1`, `0.10.0` or `1.0.0`) |
| First stable major | `v1.0.0`, promoted from `v1.0.0-rc.N` | `1.0.0` | `1.0.0` before its prereleases |

- The tag decides the release version; the prefix only names development builds. Keep the prefix equal to the `MAJOR.MINOR.PATCH` of
  the next tag and raise it once that version is released.
- Prereleases get the image tag `X.Y.Z-PRE` only; the tags `X.Y` and `latest` move only with a stable release.
- While the major version is `0`, the product is a public beta: incompatible changes are still possible in a MINOR release and are called
  out in the changelog. `0.9.x` → `1.0.0` is a major upgrade for the update check. The plugin API version (`1`) has its own rules
 .

### Release numbering {#release-numbering}

- **MAJOR**: incompatible changes of the HTTP API, the MCP tools, the configuration or the plugin API; changes that need manual
  migration.
- **MINOR**: new features; new schema migrations are allowed.
- **PATCH**: fixes only; a migration only when it fixes data or schema problems.
- **Prereleases** (`-alpha.N`, `-beta.N`, `-rc.N`) are published on the prerelease channel; the update check offers them only to
  installations that opted into that channel.
- **Downgrades** are not supported once a newer version has changed a schema ([Database migrations](./database-migrations.md#policy)).

## Releases {#releases}

Releases are **tags on `main`** (or on a `release/X.Y` hotfix branch), never merges of a release branch, and they are made only by the
**Release pipeline** (`.github/workflows/release.yml`) in three stages with approval buttons. A version is first published as a **beta**
`vX.Y.Z-beta.N`; when it has proven itself, it is **promoted** to the stable `vX.Y.Z`, built from **the same commit** with the stable
version and tested again. A stable release therefore never contains a change that was not first shipped and tested as a beta.

Until the [one-time setup](#one-time-setup) enables publishing, every run of the pipeline is a dry run.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Stage | Environment | Starts | Permissions |
|---|---|---|---|
| test | `test` (no reviewers) | automatically | `contents: read` (verification also `packages: read`, `attestations: read`; the signing job of `SHA256SUMS.txt` also `id-token: write`) |
| prerelease | `prerelease` (required reviewers) | after **Approve** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (required reviewers) | after **Approve** in a separate *promote* run | the same |

Publishing happens only when **all** of these hold; otherwise the run stops after the test stage and is a **dry run**: *Dry run* is not
checked, the repository variable `RELEASE_PUBLISHING_ENABLED` is `true`, and a required reviewer approves the deployment.

A run is started with **Run workflow** in the Actions tab (always for betas and promotions) or by pushing a prerelease tag `vX.Y.Z-PRE`
(the tag is reused, not created). Stable tags never start the workflow; they are created only by a promotion.

### Cutting the documentation version {#documentation-version}

The documentation exists once per minor release (`0.9` for 0.9.0-beta.2, 0.9.0 and 0.9.1) and as *Next* for `main` ([Versions](./documentation.md#versions)). Cut or update the version of a release **in the pull request that adds its release notes**: the first step of [Publishing a beta](#publishing-a-beta) and of [Promoting a beta to stable](#promoting-a-beta-to-stable), and the fix of a [hotfix](#hotfixes). The commit the pipeline builds then carries its own documentation. Run it on the commit that is being released (for a hotfix on its `release/X.Y` branch, not on `main`):

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Commit `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` and the `version-0.9` folders below `i18n/`. Also commit `docs-images.config.json`: the command enters the tag of the images repository the version shows (the one of *Next*, or `--images-tag <tag>`). That tag must exist before the site is built, and it is never moved, so that the images stay available to this version. The Help icon of a release build opens `docs/0.9/…`, the one of a development build `docs/next/…`.

### Publishing a beta {#publishing-a-beta}

1. **Release notes.** In a pull request into `main`, move the `## [Unreleased]` entries of `CHANGELOG.md` into
   `## [0.9.0-beta.2] - YYYY-MM-DD`, `### Highlights` first; call out migrations and manual upgrade steps. Merge it.
2. **Start the pipeline**: *Actions → Release pipeline → Run workflow* with *Use workflow from* `main` (or `release/X.Y` for a hotfix),
   *action* `prerelease`, *version* `0.9.0-beta.2`, *commit* empty (the head of the branch) or an older commit of that branch, *Dry run*
   unchecked. The run is listed as "Prerelease 0.9.0-beta.2".
3. **Stage test runs on its own**: the plan; the whole CI on that commit; the self-contained archives of all four platforms, server and client agent (each must
   report the version); the CLI's .NET tool packages (job *Test · CLI .NET tool packages*: packed, checked by
   `scripts/release/check-cli-tool-packages.py`, installed from these packages alone and run); SPDX SBOMs; the container image (built, checked for version and non-root user, scanned by
   Trivy; fixable High or Critical findings fail). Then `SHA256SUMS.txt` is written for every asset, checked to list exactly the
   complete release (`scripts/release/check-checksums.py`), signed keyless with cosign (`SHA256SUMS.txt.sigstore.json`) and the
   signature verified right away ([Checksums and signatures](#checksums-and-signatures)). The files, the checksum file and its signature
   are uploaded as run artifacts; exactly these files are published later. Nothing else leaves the run (the signature is recorded in
   Sigstore's public transparency log).
4. **Review** the run's summary (the release plan and the exact release notes), the jobs, the Trivy table and the artifacts.
5. **Approve**: *Review deployments* → check **prerelease** → **Approve and deploy**. *Reject* ends the run; nothing is published.
6. **Stage prerelease** checks the assets against the signed `SHA256SUMS.txt` of the test stage again and verifies its signature,
   attests the build provenance of every asset, creates the annotated tag on the tested commit (or reuses a pushed one), pushes the
   multi-arch image `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (never `latest`, never `0.9`) from the test stage's build cache, checks
   that it reports the version and runs as non-root, attests it, signs it by digest (cosign, keyless) and verifies that signature, and
   publishes the GitHub prerelease: created as a draft, its attached assets downloaded again and checked against `SHA256SUMS.txt`,
   published only when they match, with the notes (highlights first) and the verification commands.

The prefix in `Directory.Build.props` stays (`0.9.0` covers every `v0.9.0-*` and `v0.9.0`; the plan warns when it does not match).

### Promoting a beta to stable {#promoting-a-beta-to-stable}

1. **Stable release notes (required).** In a pull request into the branch, add `## [0.9.0] - YYYY-MM-DD`, highlights first; it may
   summarize the betas. The plan fails without it.
2. **Start the promotion**: *Run workflow* from `main` (or the `release/X.Y` branch of the beta), *action* `promote`, *version*
   `v0.9.0-beta.2` (the beta tag).
3. **Stage test verifies the beta, then rebuilds and retests.** The beta exists and is a published prerelease, its commit is on the branch,
   `v0.9.0` does not exist yet (or points at the same commit after a failed run), the `## [0.9.0]` section exists, the beta's assets are
   complete and match its `SHA256SUMS.txt`, whose Sigstore signature is this pipeline's, every asset has a valid build-provenance
   attestation of this repository, and the image digest recorded in the beta's release is signed by this pipeline and has its
   attestation too. Then the beta's commit is built again as `0.9.0` and tested exactly like a beta, including a new signed
   `SHA256SUMS.txt`.
4. **Approve** the deployment to **release**.
5. **Stage release** tags `v0.9.0` on the **same commit**, publishes exactly the files built in this run (with the `SHA256SUMS.txt` and
   signature of this run's test stage, checked again), pushes the image as `0.9.0` (plus `0.9` when it is the newest `0.9.x` and
   `latest` when it is the newest stable version), checks, attests, signs and verifies it, and publishes the stable release (draft first,
   attached assets checked). It becomes the repository's *Latest release* only when it is the newest stable version.
6. **Afterwards** raise `ContextIndexVersionPrefix` to the next planned version (a pull request).

Every program of a promoted release reports the stable version (`--version`, the UI, `/api/v1/health`, MCP `serverInfo.version`, the
image label, the archive names `contextindex-0.9.0-<rid>.*`). The in-app release notes come from the `CHANGELOG.md` of that commit; the
GitHub release shows the new `## [0.9.0]` section and names the beta whose commit was built.

### Hotfixes from a release branch {#hotfixes}

1. Create `release/0.9` once from the stable tag `v0.9.0` (branch names `release/X.Y`; the pipeline accepts only versions `X.Y.*`
   from it).
2. Fix by pull request into `release/0.9`, including `ContextIndexVersionPrefix` `0.9.1` and a section `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Bring the fix to `main` with a second pull request.
3. Beta: *Run workflow* from `release/0.9`, `prerelease`, `0.9.1-beta.1`; approve.
4. Stable: *Run workflow* from `release/0.9`, `promote`, `v0.9.1-beta.1`; approve. `0.9` moves to `0.9.1`; `latest` only if `0.9.1` is
   the newest stable version overall.

The pipeline always requires the beta, also for hotfixes. A `release/X.Y` branch keeps the workflow and the release scripts it was cut
with.

### Rules the pipeline enforces {#rules-the-pipeline-enforces}

| Rule | Where |
|---|---|
| The version is SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, without build metadata | `scripts/release/validate-tag.sh` |
| A *prerelease* run takes a prerelease version only; stable versions come only from *promote* | `scripts/release/plan.sh` |
| Releases come from `main` or `release/X.Y` with a matching `X.Y`, and the commit is on that branch | `plan.sh`, the environments' deployment rules |
| An existing tag is never moved; a re-run continues with the tag's commit | `plan.sh`, `create-tag.sh` |
| No prerelease of a version that is already released | `plan.sh` |
| The promoted commit is the beta's commit | `plan.sh` |
| A prerelease needs its `## [X.Y.Z-PRE]` section in the commit's `CHANGELOG.md`; a promotion a `## [X.Y.Z]` section at the head of the branch | `plan.sh` |
| `latest`, `X.Y` and *Latest release* move only for the newest version (version order) | `plan.sh`, `github-release.sh` |
| The changelog section is not empty and starts with `### Highlights` when it has highlights | `scripts/release/changelog-notes.sh` |
| A published GitHub release is never changed; a draft of a failed run is replaced | `scripts/release/github-release.sh` |
| Only a published beta whose assets and image carry this repository's checksums, signatures and build provenance is promoted | *Test · verify the beta* |
| `SHA256SUMS.txt` lists every asset with its SHA-256, nothing missing, nothing extra, and the release is complete (4 archives, 4 client agent archives, CLI tool packages, one SBOM each) | `scripts/release/check-checksums.py`: test stage, again in the publishing job, on the draft's attached assets before publishing (`github-release.sh`), and on the beta before a promotion |
| `SHA256SUMS.txt` and the image (by digest) are signed keyless and verified in the same run with the identity users check; a broken signature fails the run before anything is published | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, the publishing jobs |
| Every built program, package and image reports the release version | `build-artifact.sh`, the SDK and image jobs |
| One publication per tag at a time | workflow and job `concurrency` |

`scripts/release/self-test.sh` (run by CI) tests these scripts against a scratch Git repository and a stub of `gh`: also the checksum
check (a complete release folder passes; a changed, extra or missing asset, a missing or invalid signature bundle, an incomplete release
and each malformed `SHA256SUMS.txt` fail), the signing identity (accepted and refused workflow refs), and that a draft whose attached
assets differ from the signed ones is never published.

| In a dry run | |
|---|---|
| **runs** | every build and test of the test stage; `SHA256SUMS.txt` and the completeness check; the keyless signature of `SHA256SUMS.txt` and its verification (also that a changed file fails). The checksum file and its bundle are run artifacts (`integrity`); the signature is recorded in Sigstore's public transparency log with the repository, workflow and ref, which is intended. |
| **skipped** (they publish) | build-provenance attestations, the image push, the image signature and its verification, the tag, the GitHub release and the check of its attached assets |

### Dry runs {#dry-runs}

On GitHub: *Run workflow* with **Dry run** checked runs the whole test stage and stops; until `RELEASE_PUBLISHING_ENABLED` is `true`, every
run is a dry run. Locally, nothing leaves the machine:

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

Building a test version writes it into the shared `bin` and `obj` folders; run a normal `dotnet build` afterwards.

### Release notes {#release-notes}

`CHANGELOG.md` follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): one `## [X.Y.Z(-PRE)] - YYYY-MM-DD` heading per version
(`## [Unreleased]` for the work in progress) with `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` and
`### Security` sections of `-` list items, written for developers and administrators. A non-empty `### Security` section marks the
release as a security release in the update check: the update notification of administrators becomes a warning
([Updates](../administration/updates#security-releases)). Use it only for real security fixes, so the warning keeps its meaning.

Each version may have a **`### Highlights`** section, directly below the version heading (the pipeline refuses it elsewhere):

- 3 to 10 bullets in plain language for the people who use ContextIndex: what they can do now, what got better. No class names, settings
  keys, endpoints or migrations; one or two sentences each.
- Only user-visible changes. Inline Markdown only (bold, italics, code, http(s) links); no HTML, no images.
- Keep adding to the `[Unreleased]` highlights while working; they move with the version when a release is cut.

The notes appear in the GitHub release (`changelog-notes.sh` plus `release-body.sh`, which appends the image tag and digest and the
verification commands), in the app (*Release notes*, `/release-notes`, from the `CHANGELOG.md` embedded in `ContextIndex.Web`, so it works
offline; [Release notes](../user-guide/release-notes.mdx)) and on *Administration → Updates* for newer releases. The parser
(`ContextIndex.Core.Versioning.ChangelogParser`) is tolerant; `ChangelogParserTests` checks that the repository's `CHANGELOG.md` parses
without warnings and that `[0.9.0-beta.1]` starts with 3 to 10 highlights.

For the first beta, review the notes for `0.9.0-beta.1` and run the prerelease workflow on the reviewed commit of `main` with **Dry run** selected. After all checks pass, run it on the same commit with publishing enabled and approve the protected stage. The workflow creates `v0.9.0-beta.1`. Verify the downloaded checksums, signature and provenance. Start the extracted web host and the published image by digest. Confirm that administrator diagnostics report `official` for both before enabling `REQUIRE_BUILD_ATTESTATION=true` in production.

### Release artifacts {#release-artifacts}

| Asset | Contents |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (web host), `cli/` (CLI and stdio MCP), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Self-contained (no .NET installation needed), not single-file. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | The [client agent](../installation/client-agent): `contextindex-agent` (`.exe` on Windows), one self-contained, trimmed single-file executable, with `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` and `VERSION` (`scripts/release/build-agent-artifact.sh`, built by the archives job, which checks the version it reports). `/account/agent` links to these names. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | The client agent's installer packages ([Client agent packages for macOS and Linux](../installation/client-agent-macos-linux)), built by the installers job from the agent archive of their platform (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) and tested by `installer-agent-pkg.yml`, `installer-agent-deb.yml` and `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | The CLI as a .NET tool (command `contextindex`): a pointer package plus one framework-dependent package per RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) with only that platform's native libraries (about 32 MB each; one platform-neutral package would carry every platform's native libraries, about 230 MB). No apphost: it runs with `dotnet contextindex.dll`. Installed with `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([CLI reference](../cli/index.md#net-tool)); not on nuget.org. |
| `*.spdx.json` | SPDX 2.3 SBOM of each archive and package. |
| `SHA256SUMS.txt` | SHA-256 of every asset (`sha256sum` format, sorted); `scripts/release/check-checksums.py` checks that it lists exactly the attached files. |
| `SHA256SUMS.txt.sigstore.json` | The keyless Sigstore signature of `SHA256SUMS.txt` (cosign bundle: signature, certificate, transparency log entry). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 and linux/arm64; BuildKit SBOM and provenance, GitHub provenance attestation, cosign signature by digest. |



The user guide, with Windows, macOS and Linux commands, SmartScreen and Gatekeeper, the .NET tool and Docker, is
[Verify a download](../installation/verify-download); each release body repeats the commands with the image digest. For maintainers:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

The `osx-arm64` binaries are ad-hoc signed, not notarized; Windows binaries are not Authenticode-signed. Both are documented
limitations (no paid code signing; checksums and keyless signatures instead).

### Checksums and signatures {#checksums-and-signatures}

- **One checksum file, one signature.** The test stage writes `SHA256SUMS.txt` (`scripts/release/checksums.sh`) for all assets: the four
  archives, the four client agent archives, the CLI tool packages and their SBOMs. `scripts/release/check-checksums.py --version <version>`
  requires exactly that set: every file listed with a matching SHA-256, no file without a line, no line without a file, nothing that is
  not part of the release. cosign signs the checksum file (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); one signature
  covers every listed file.
- **Keyless.** cosign gets a short-lived certificate from Sigstore's Fulcio for the job's GitHub OIDC token; there is no key to store,
  rotate or leak, and the signature is recorded in the public Rekor log. The certificate names the workflow at the ref the run was started
  from. Releases are started from `main`, a `release/X.Y` branch (*Run workflow*) or a pushed prerelease tag, so the identity users check
  is the regular expression of `scripts/release/sigstore.sh identity` (for this repository:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  with the issuer `https://token.actions.githubusercontent.com`. An identity restricted to `refs/tags/v…` would reject every release
  started with *Run workflow*, which runs on a branch. Before signing, the job checks that its own identity (`GITHUB_WORKFLOW_REF`)
  matches that expression.
- **Verified in the same run.** Right after signing, the test stage verifies the bundle with that identity and the run's commit
  (`--certificate-github-workflow-sha`) and checks that a changed `SHA256SUMS.txt` fails. The publishing job checks the downloaded
  assets and verifies the signature again before it attests or tags anything, signs the pushed image by digest (`cosign sign --yes
  <image>@sha256:<digest>`, never a tag) and verifies it with `cosign verify`, and `scripts/release/github-release.sh` publishes the draft
  only when its attached assets match the signed checksum file byte for byte. Any failure stops the run; nothing is published.
- **Tools.** `sigstore/cosign-installer` (pinned by commit SHA, installs cosign 3.x and checks its checksum);
  `actions/attest-build-provenance` for the GitHub attestations (publishing jobs only).

### GPU embeddings in the release archives {#gpu-embeddings-in-the-release-archives}

What each archive gets (owner decision: GPU embeddings wherever they work without extra installs):

| Archive | ONNX Runtime | GPU embeddings |
|---|---|---|
| `win-x64` (and `win-arm64` when built) | DirectML build, 1.24.4 (`-p:ContextIndexDirectML=true`, also the default of every build on Windows) | DirectML on any DirectX 12 GPU. Windows 11 brings a recent enough `DirectML.dll`; Windows 10 (and older Windows 11 versions) can install Microsoft's redistributable from the Hardware tab. |
| `osx-arm64` | CPU package, 1.32 (it contains the CoreML execution provider) | CoreML (*Apple GPU / Neural Engine*), only when an administrator chooses it; **not verified on real hardware yet**, every failure falls back to the CPU. |
| `linux-x64`, the container image for `linux/amd64` | The core and its provider-bridge library (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) of the CUDA-capable build, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, the default on Linux x64); that package's CUDA and TensorRT providers and every CUDA library are not shipped | CUDA through the NVIDIA acceleration plugin, which downloads the CUDA provider and the CUDA runtime when an administrator asks for it and pairs the provider with this core. Without the plugin, or without an NVIDIA GPU, the same files run on the CPU (the core depends on no CUDA library). |
| `linux-arm64`, the container image for `linux/arm64` | CPU package, 1.32 (there is no GPU-core package for arm64) | None: there is no CUDA build of ONNX Runtime for Linux arm64 to pair a plugin with. |
| CLI .NET tool packages | CPU package, 1.32 | None (RID-agnostic packages). |

**Why the core must be of the CUDA-capable build.** A vendor's execution provider, such as the CUDA provider of the NVIDIA plugin, is a *provider-bridge* library: it calls back into the host's ONNX Runtime core through a table that only a core of the same build configuration lays out the same way. The CPU package's 1.32.0 core and the 1.32.0 core of `Microsoft.ML.OnnxRuntime.Gpu.Linux` have the same version but not the same build (the second one also exports `OrtSessionOptionsAppendExecutionProvider_CUDA` and `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, and its `libonnxruntime_providers_shared.so` has other content). With the CPU package's core the server ended with a memory access fault (SIGSEGV) in the first CUDA session (reproduced on a machine with two Tesla T4 GPUs, 2026-12-02); with the other pair the same run embeds on the GPU. The pair is 3.2 MB larger than the CPU package's, has the same dependencies (only the C and C++ runtime libraries, no CUDA library: `readelf -d`), starts on a machine without an NVIDIA GPU and runs CPU sessions like the CPU build (`OnnxRuntimeCoreTests` and the release self-test check it).

`scripts/release/onnx-flavor.sh <rid>` decides (`directml` for `win-*`, `gpu-core` for `linux-x64`, `cpu` otherwise); `build-artifact.sh` passes `-p:ContextIndexDirectML=true|false` and `-p:ContextIndexOnnxGpuCore=true|false` (always explicitly: the build's own defaults follow the build machine, not the archive's runtime identifier, and a restore does not see the runtime identifier) and then runs `scripts/release/check-onnx-runtime.sh`, which fails the build when `web/` or `cli/` has the other build of the native library, when any `DirectML*.dll` is part of the archive, when a Linux archive ships a CUDA or TensorRT provider or a CUDA library, when the Linux x64 core does not export `OrtSessionOptionsAppendExecutionProvider_CUDA` (it is the CPU package's core), depends on a CUDA library or lacks its `libonnxruntime_providers_shared.so`. The Dockerfile runs the same check on the published folders of the image. `CONTEXTINDEX_DIRECTML` in the environment of `build-artifact.sh`: `auto` (default; what `release.yml` sets), `true` (the same) or `false` (the CPU build for `win-*` too, for example a local developer archive). `CONTEXTINDEX_ONNX_GPU_CORE`: `auto` (default), `true` (the same) or `false` (the CPU package's core for `linux-x64` too, for an archive that never gets the NVIDIA plugin). `scripts/release/self-test.sh` covers both scripts.

**Builds from source follow the same split** (`Directory.Build.props`): a build on Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) and a build for a `win-*` runtime identifier use the DirectML build; a build on Linux x64 and a build for `linux-x64` use the CUDA-capable core (`ContextIndexOnnxGpuCore`, so a development build carries the same files as the release; `-p:ContextIndexOnnxGpuCore=false` gives it the CPU package's core; the first restore downloads the 246 MB package, of which only the two core files are copied); every other build uses the CPU build. The CPU still works through the DirectML build and through the CUDA-capable core, so a machine without a usable GPU embeds on the CPU as before. `-p:ContextIndexDirectML=false` switches a Windows build to the CPU build; a build for Linux or macOS made on Windows needs it too, and a build for `linux-x64` made on Windows also needs `-p:ContextIndexOnnxGpuCore=true` (the libraries are restored without the runtime identifier; such a build stops with that hint instead of producing an archive without a native ONNX Runtime). The code compiles against both ONNX Runtime versions (1.24.4 and 1.32).

**`DirectML.dll` is never shipped.** The redistributable (`Microsoft.AI.DirectML`, 18.5 MB per architecture) is not MIT-licensed
(`THIRD-PARTY-NOTICES.md` in the repository); it is referenced with `ExcludeAssets="all"` only so that NuGet does not copy it.
ONNX Runtime loads `DirectML.dll` by name when it creates the first DirectML session, so Windows' own copy is used, unless a module with
that name is already loaded.

**Minimum DirectML version: 1.14.0**, measured with ONNX Runtime 1.24.4 on the catalog models: 1.9.0 to 1.13.1 create the session but fail
the first inference (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1, 1.15.0 and Windows 11's in-box 1.15.6 work. Windows 10 ships
DirectML 1.0/1.1, Windows 11 21H2 1.4. The Hardware tab reads the version of the DLL that would be used and shows `directml-outdated` below
1.14.0: the GPUs are listed but cannot be chosen, and the model runs on the CPU.

**Windows 10: the redistributable, installed at runtime** ([user guide](../user-guide/models-and-embeddings#directml-on-windows-10)):

1. *Download* (`POST /api/v1/admin/embedding-hardware/directml/download`, audited `embedding-hardware.directml-downloaded`): the package
   `Microsoft.AI.DirectML` 1.15.4 (the version ONNX Runtime 1.24.4 is built against, about 193 MB) comes from the NuGet feed
   (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org by default; an internal mirror, or `off`). Its SHA-512 is read from the feed's catalog
   entry (on nuget.org it must also equal the pinned hash), the download is hashed while it is written and deleted when it does not match.
   The license is read from the package and returned with its SHA-256; the package waits in `<data>/native/directml/download`.
2. *Install* (`POST …/directml/install` with `licenseAccepted` and the `licenseSha256` that was shown; audited
   `embedding-hardware.directml-installed`): the package is hashed again, only `bin/<arch>-win/DirectML.dll` and the license are extracted
   into `<data>/native/directml/1.15.4` with an `install.json`, and the DLL is loaded by its full path. GPU embeddings then work without a
   restart, unless another DirectML was loaded earlier in the process.
3. *Remove* (`DELETE …/directml`, audited `embedding-hardware.directml-removed`): deletes it and a waiting download; a loaded copy is
   deleted at the next start.

Nothing outside the data directory changes, the package is verified against the catalog, the license is the one in the verified package
and accepted by its hash, and every GPU failure still falls back to the CPU.

Measured on one laptop (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; other programs were running):

| | CPU build (1.32.0) | DirectML build (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20.6 MB | 17.3 MB (no extra download on Windows 11) |
| int8 model on the CPU | 50–55 chunks/s | 46–50 chunks/s |
| fp16 model on the CPU | 25–32 chunks/s | 25–26 chunks/s |
| int8 model on the RTX 5080 | – | 146–160 chunks/s (selectable, with a warning) |
| fp16 model on the RTX 5080 | – | 320–470 chunks/s |
| int8 model on the Radeon 890M | – | 12–13 chunks/s (selectable, with a warning) |
| fp16 model on the Radeon 890M | – | the GPU resets (`887A0006`); **disabled**: half-precision models are never put on an integrated GPU used through DirectML |

The remaining costs: ONNX Runtime 1.24.4 is the last DirectML release, so Windows stays on it while the other platforms move on (CI runs
the Windows tests on the DirectML build and compiles the CPU-only build there); and CoreML is untested (offered as one device, never chosen
automatically, marked `coreml-unverified` in the UI and API, falls back to the CPU on any failure).

**Checking the DirectML build locally** (Windows, where it is the default build):

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

Alternatives checked: the WebGPU plugin execution provider (preview; on the measured machine it ended the process while creating a session
for the fp16 model; worth re-testing when it leaves preview, it would also give Linux a GPU without CUDA), CUDA/TensorRT (several hundred
MB and CUDA/cuDNN installed by the user) and Windows ML (needs Windows 11 24H2 and the Windows App SDK).

### Security of the pipeline {#security-of-the-pipeline}

- **Fork pull requests never reach publishing.** `release.yml` has no `pull_request` trigger; `ci.yml` runs pull requests with a read-only
  token and no secrets. `scripts/ci/check-workflows.py` (CI) enforces that and refuses unpinned actions, missing top-level `permissions`,
  write permissions outside the protected jobs of `release.yml`, self-hosted runners and the `pull_request_target` / `workflow_run`
  triggers, with one exception below.
- **The contributor agreement check is the only `pull_request_target` workflow.** `cla.yml` needs it to comment on pull requests from
  forks and set a status, which the read-only `pull_request` token cannot do. Because `pull_request_target` runs with the base
  repository's token, `scripts/ci/check-workflows.py` allows it only while `cla.yml` cannot run pull request code: triggers
  `issue_comment` and `pull_request_target` only (never `workflow_run`); one job on `ubuntu-latest` with exactly one step,
  `contributor-assistant/github-action` pinned to a commit SHA; no `actions/checkout`, no `run:` steps, no reference to the pull
  request's head (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`); no `contents: write` (the signatures go to the
  private signatures repository with `PERSONAL_ACCESS_TOKEN`). Any other workflow with `pull_request_target` fails the check.
  `scripts/ci/test-check-workflows.py` (CI) proves that the real `cla.yml` passes and that each forbidden change fails.
- **Credentials are scoped per job**: the top-level token is `contents: read`; only the prerelease and release jobs, in protected
  environments, get write permissions. One test-stage job, *Test · SHA256SUMS.txt and its keyless signature*, gets `id-token: write` and
  nothing else: the OIDC token is all a keyless signature needs, and signing in the test stage lets a dry run sign and verify too. It runs
  in the environment `test` (its deployment rules admit only `main`, `release/*` and `v*`), uses no stored secrets and publishes nothing;
  it refuses to sign when the run's identity would not match the documented one. `scripts/ci/check-workflows.py` allows
  `id-token: write` outside the protected environments only for such a job (no other write permission, environment `test`, no secrets,
  `cosign sign-blob` and `cosign verify-blob`), and `scripts/ci/test-check-workflows.py` proves that each widening fails. The release
  pipeline uses no stored secrets: GHCR, attestations and cosign use `GITHUB_TOKEN` and the
  workflow's OIDC identity (the only secret, `PERSONAL_ACCESS_TOKEN`, belongs to the contributor agreement check).
- **No secrets in logs**, no script injection (inputs reach scripts as validated environment variables), checkouts without persisted
  credentials, third-party actions pinned to full commit SHAs with the version as a comment.
- **What was tested ships**: the published files are the ones built and tested earlier in the same run; the image is pushed from the test
  stage's build cache and checked again before it is attested and signed.
- **Supply chain**: base images and the PostgreSQL image of `compose.release.postgres.yaml` are pinned by digest;
  `scripts/ci/check-vulnerable-packages.sh` fails CI on High or Critical NuGet advisories; PDFsharp-MigraDoc stays on the MIT 6.2.x line
  (6.5 and later are AGPL), and Dependabot ignores the newer versions.

| Workflow | Trigger | Purpose |
|---|---|---|
| `ci.yml` | push to `main` / `feature/**`, pull requests, manual, `workflow_call` | Build and all test suites on four platforms, Docker image and Compose, workflow policy, vulnerable packages, release-script self-test, CLI tool packages (pack, check, install from the packages and run; in the job *Dependencies, release scripts*). Also the test stage's CI gate. |
| `codeql.yml` | push and pull requests to `main`, weekly | CodeQL C#; results go to code scanning only when `CODE_SCANNING_ENABLED` is `true`, otherwise they are kept as the `codeql-csharp-sarif` artifact. |
| `release.yml` | *Run workflow*, push of a prerelease tag | The Release pipeline. |
| `cla.yml` | pull requests, comments | The [CCA check](#the-cca-check). |
| `rerun-capacity.yml` | every 15 minutes (on `main`), manual | Reruns the CI and release jobs that GitHub cancelled because no hosted runner picked them up (*The job was not acquired by Runner…*): only push, tag and manual runs of this repository, only when every failed job is such a cancellation, at most three times per run; it holds only `actions: write` and no secrets. |
| Dependabot | weekly | NuGet, GitHub Actions, Dockerfile and Compose digests (pull requests only). |

There is no nightly or other scheduled build workflow, and none is planned.

## One-time repository setup {#one-time-setup}

For the repository owner, in the GitHub web UI (*Settings* needs the admin role). Until step 7, every run of the Release pipeline stays
a dry run.

1. **Branch ruleset** `all-branches-pull-requests-only` (*Settings → Rules → Rulesets → New branch ruleset*), *Active*, empty bypass
   list, targets *Include all branches* and *Exclude by pattern* `dependabot/**`, `docs-screenshots` (the screenshot generator's images, replaced
   at every regeneration) and `maintainer/**` (maintainers' working branches; they still reach `main` only through a pull request
   with every required check). Rules: *Restrict deletions*; *Require a pull request
   before merging* with *Required approvals* **0 while there is a single maintainer** (GitHub never lets authors approve their own pull
   request), **1** as soon as there is a second one (then also *Dismiss stale approvals*, *Require approval of the most recent reviewable
   push*, *Require conversation resolution*); *Require status checks to pass* with *Require branches to be up to date* and the checks
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` and `cca` (the [CCA check](#the-cca-check)), each from GitHub Actions; *Block force pushes*. Do not require
   `Build & test (macos-latest)` (macOS runs only for pushes to `main`, the release gate and manual runs, never for a pull request, so
   a required macOS check would block every pull request) or `CodeQL (C#)` (it runs only for pull requests into `main`).
   An empty bypass list means the rules hold for everybody, the owner included. If a solo maintainer is blocked, add the owner *for pull
   requests only*, never *Always*.
2. **Tag ruleset** `release-tags` for `v*`: *Restrict updates*, *Restrict deletions*, *Block force pushes*; leave *Restrict creations*
   unchecked (the pipeline creates tags with `GITHUB_TOKEN`). Bypass: the owner, *Always*, only to delete a mistaken tag that was never
   released.
3. **Actions settings**: *Workflow permissions* **Read repository contents and packages permissions**; *Allow GitHub Actions to create and
   approve pull requests* unchecked; the strictest approval for fork pull request workflows of outside contributors; GitHub-hosted runners
   only. A self-hosted runner keeps state between jobs, so one malicious pull request could leave something behind for a later release
   job; GitHub-hosted runners are discarded after every job.
   GitHub blocks `pull_request_target` in public repositories unless an Actions event policy allows it: add the repository policy
   *Allow pull_request_target for the CCA check only* (REST: `POST /repos/{owner}/{repo}/actions/policies`) with the workflow path
   `.github/workflows/cla.yml` and the allowed events `issue_comment` and `pull_request_target`. No other workflow may use
   `pull_request_target` (`scripts/ci/check-workflows.py`), and without the policy the CCA check never starts.
4. **Code security**: Dependabot alerts and security updates, secret scanning with push protection, code scanning; then the repository
   variable `CODE_SCANNING_ENABLED` = `true`.
5. **Environments** `test` (no reviewers), `prerelease` and `release` (required reviewers: the owner, later the maintainers; *Prevent
   self-review* off while there is a single maintainer; administrators may **not** bypass), each limited to the branches `main` and
   `release/*` and the tag `v*`. Create them **before** step 7: GitHub silently creates an unprotected environment when a workflow refers to
   one that does not exist.
6. **Dry run**: *Run workflow*, `prerelease`, the next beta version, *Dry run* checked; the test stage must be green.
7. **Enable publishing**: the repository variable `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **First beta** ([Publishing a beta](#publishing-a-beta)): `v0.9.0-beta.1`.
9. **GHCR** after the first beta: make the package `ghcr.io/<owner>/contextindex` public, connect it to the repository and give the
   repository *Write* under *Manage Actions access*.
10. Optional: **Immutable releases** (*Settings → General → Releases*, where offered).
11. **CCA check**: the secret `PERSONAL_ACCESS_TOKEN` for `cla.yml` ([above](#the-cca-check)).

## Reporting vulnerabilities {#reporting-vulnerabilities}

Report vulnerabilities privately to the maintainers (see the repository's security policy) instead of opening a public issue.

## Related pages {#related-pages}

- [Tests](./testing.md)
- [Database migrations](./database-migrations.md)
- [Upgrading](../installation/upgrading.md)
- [Updates](../administration/updates.mdx)
