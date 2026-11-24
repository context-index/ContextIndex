# Releasing

How a ContextIndex release is built, tested, approved and published. Releases are made by one GitHub Actions workflow, the
**Release pipeline** (`.github/workflows/release.yml`), in three stages with approval buttons, like a release pipeline in Azure DevOps.
Every change reaches `main` through a pull request; releases are tags on `main` (or a `release/X.Y` hotfix branch), never merges of a
release branch ([CONTRIBUTING.md](../CONTRIBUTING.md#workflow-pull-requests-into-main-releases-are-tags)). A release never comes from a
branch push or a pull request, and nothing is merged for a release.

- A version is first published as a **beta** (or release candidate) `vX.Y.Z-beta.N`.
- When the beta has proven itself, it is **promoted** to the stable `vX.Y.Z`: the stable release is built from the **same commit** as
  the tested beta, with the stable version, and tested again before the approval. The build is reproducible except for the version,
  so every program of release `0.9.0` reports `0.9.0`.

GitHub Actions runs only once the repository is public. Everything below is prepared; the
[one-time setup](#one-time-setup-when-the-repository-goes-public) turns it on.

## The stages

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2<br/>(or: push of tag v0.9.0-beta.2)"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit · archives (4 RIDs)<br/>SDK package · CLI tool packages · SBOMs<br/>SHA256SUMS.txt + keyless signature<br/>multi-arch image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2 · image :0.9.0-beta.2<br/>attestations · image signature · GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG [0.9.0] required)<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI · archives · SDK · CLI tool · SBOMs<br/>SHA256SUMS.txt + signature · image: build, check, Trivy"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit<br/>image :0.9.0 (+ :0.9 :latest when newest)<br/>attestations · image signature · stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Stage | Environment | Starts | Jobs (as shown in the run) | Permissions |
|---|---|---|---|---|
| test | `test` (no reviewers) | automatically | *Test · plan*, *Test · CI on the release commit* (the whole `ci.yml`), *Test · archive* win-x64 / linux-x64 / linux-arm64 / osx-arm64, *Test · plugin SDK package*, *Test · CLI .NET tool packages*, *Test · SBOMs*, *Test · SHA256SUMS.txt and its keyless signature*, *Test · container image*; a promotion also runs *Test · verify the beta* first | `contents: read` (verification also `packages: read`, `attestations: read`; the signing job `id-token: write` only, see [Security of the pipeline](#security-of-the-pipeline)) |
| prerelease | `prerelease` (required reviewers) | after **Approve** | *Prerelease · tag, image X.Y.Z-PRE, GitHub prerelease* | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (required reviewers) | after **Approve** in a separate *promote* run | *Release · tag vX.Y.Z on the beta's commit, image X.Y.Z, stable release* | `contents`, `packages`, `id-token`, `attestations: write` |

Publishing (the prerelease and release stages) happens only when **all** of these hold; otherwise the run stops after the test stage
and is a **dry run**:

1. *Dry run* is not checked,
2. the repository variable `RELEASE_PUBLISHING_ENABLED` is `true`,
3. a required reviewer approves the deployment to the stage's environment.

How a run is started:

- **Primary: *Run workflow*** in the Actions tab (below). Use this for every beta and every promotion.
- **Secondary: pushing a prerelease tag** `vX.Y.Z-PRE` (for example a signed tag made locally) starts the same prerelease pipeline for
  that tag; the tag is reused, not created. Stable tags never start the workflow: they are created only by a promotion. Tags the
  workflow creates itself (with `GITHUB_TOKEN`) start no further run.

## Publishing a beta

1. **Write the release notes.** In a pull request into `main`, move the `## [Unreleased]` entries of `CHANGELOG.md` into
   `## [0.9.0-beta.2] - YYYY-MM-DD` (the full version in the heading). `### Highlights` come first
   ([Release notes and highlights](#release-notes-and-highlights)); call out migrations and manual upgrade steps. Merge it.
2. **Start the pipeline.** *Actions* → *Release pipeline* (left) → *Run workflow* (right):

   | Field | Value |
   |---|---|
   | *Use workflow from* | `main` (or `release/X.Y` for a [hotfix](#hotfixes-from-a-releasexy-branch)) |
   | *action* | `prerelease` |
   | *version* | `0.9.0-beta.2` |
   | *commit* | empty = the head of the branch; or the SHA of an older commit of that branch |
   | *Dry run* | unchecked (checked: only the test stage) |

   *Run workflow*. The run is listed as "Prerelease 0.9.0-beta.2".

   > [Screenshot: Actions → Release pipeline → Run workflow, the four inputs filled in]

3. **Stage test runs on its own** (the longest part is the CI): the plan, the whole CI on that commit (all test suites on Windows, Linux x64
   and arm64, macOS; Docker and Compose; Aspire), the self-contained archives of all four platforms (each must report the version),
   the plugin SDK package, the CLI's .NET tool packages (checked, installed from the packages alone and run), SPDX SBOMs, the container image (linux/amd64 built, checked for version and non-root user and scanned by
   Trivy - fixable High/Critical findings fail; linux/amd64 + linux/arm64 built into the build cache). Then `SHA256SUMS.txt` is written
   for every asset, checked to list exactly the complete release (`scripts/release/check-checksums.py`), signed keyless with cosign
   (`SHA256SUMS.txt.sigstore.json`) and the signature verified right away
   ([Checksums and signatures](#checksums-and-signatures)). The archives, the packages, the SBOMs, the checksum file and its signature
   are uploaded as run artifacts; these exact files are published later. Nothing else leaves the run (the signature is recorded in
   Sigstore's public transparency log).
4. **Review.** The run's *Summary* shows the release plan (tag, commit, branch, dry run or not) and the exact release notes. The jobs,
   the Trivy table and the artifacts are there to look at.

   > [Screenshot: run summary with "Release plan" and the stage graph test → prerelease]

5. **Approve.** A yellow box "*Review deployments*" appears at the top of the run (and the required reviewers get a notification).
   *Review deployments* → check **prerelease** → optional comment → **Approve and deploy**. *Reject* ends the run; nothing is published.

   > [Screenshot: "Review pending deployments" dialog with the environment prerelease checked]

6. **Stage prerelease** checks the assets against the signed `SHA256SUMS.txt` of the test stage again and verifies its signature,
   attests the build provenance of every asset, creates the annotated tag `v0.9.0-beta.2` on the tested commit (or reuses a pushed one),
   builds and pushes the multi-arch image from the test stage's build cache (same commit, same inputs) as
   `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (never `latest`, never `0.9`), checks that the pushed image reports the version and runs
   as non-root, attests it, signs it by digest (cosign, keyless) and verifies that signature, and publishes the GitHub **prerelease**:
   created as a draft, its attached assets downloaded again and checked against `SHA256SUMS.txt`, published only when they match, with
   the notes (highlights first) and the verification commands. The environment links to the release.

After a beta, `ContextIndexVersionPrefix` in `Directory.Build.props` stays (`0.9.0` covers `v0.9.0-beta.1` … `v0.9.0-rc.N` and `v0.9.0`;
the plan warns when it does not match).

## Promoting a beta to stable

1. **Write the stable release notes (required).** In a pull request into the branch (`main` or `release/X.Y`), add a
   `## [0.9.0] - YYYY-MM-DD` section to `CHANGELOG.md`, highlights first; it may summarize the betas. Release notes deserve a conscious
   edit, so the plan fails without this section ("a stable release needs its own '## [0.9.0] - <date>' section"). The section is read
   from the head of the branch; the released commit stays the beta's.
2. **Start the promotion.** *Actions* → *Release pipeline* → *Run workflow*: *Use workflow from* `main` (or the `release/X.Y` branch the
   beta came from), *action* `promote`, *version* `v0.9.0-beta.2` (the beta tag), *commit* empty, *Dry run* unchecked. The run is
   listed as "Promote v0.9.0-beta.2 to stable".

   > [Screenshot: Run workflow with action "promote" and the beta tag]

3. **Stage test verifies the beta, then rebuilds and retests.** Preconditions: `v0.9.0-beta.2` exists and is a published GitHub
   prerelease; its commit is on the branch (an ancestor of `main` or `release/0.9`); `v0.9.0` does not exist (or, after a failed run,
   already points at the same commit) and has no published release; the `## [0.9.0]` section exists; the beta's assets are complete and
   match its `SHA256SUMS.txt`, whose Sigstore signature is this pipeline's, every asset has a valid build-provenance attestation of
   this repository, and the image digest recorded in the beta's release is signed by this pipeline and has its attestation too. Then
   the **beta's commit is built again with the version `0.9.0`** and tested exactly like a beta: the whole CI on that commit,
   the archives of all four platforms (each must report `0.9.0`), the SDK package, the CLI tool packages, the SBOMs, the signed
   `SHA256SUMS.txt`, and the image (version and non-root checks, Trivy).
4. **Approve** the deployment to **release** (as above).
5. **Stage release** creates the tag `v0.9.0` on the **same commit** as the beta, publishes exactly the archives, packages and SBOMs
   built and tested in this run (with the `SHA256SUMS.txt` and signature of this run's test stage, checked again, and build-provenance
   attestations), pushes the image from this run's build cache as `0.9.0`, plus `0.9` when it is the newest `0.9.x` and `latest` when it
   is the newest stable version, checks, attests, signs and verifies it, and publishes the stable GitHub release (draft first, attached
   assets checked). It becomes the repository's *Latest release* only when it is the newest stable version.
6. **Afterwards:** raise `ContextIndexVersionPrefix` to the next planned version (a pull request), for example `0.9.1` or `0.10.0`.

### What a promoted release contains

- The stable release is built from the same commit as the tested beta; the build is reproducible except for the version. Commit,
  build timestamp (the commit time), build arguments and the workflow are the same; only `ContextIndexReleaseVersion` differs.
- Every program reports the stable version: `contextindex --version`, the UI, `/api/v1/health`, MCP `serverInfo.version`, the image label
  `org.opencontainers.image.version` and the archive names (`contextindex-0.9.0-<rid>.*`, the name the in-app update download looks
  for). The update check treats it as a stable release on the *stable* channel.
- The in-app release notes come from the `CHANGELOG.md` of that commit (the beta's sections); the GitHub release shows the new
  `## [0.9.0]` section, followed by a note naming the beta whose commit was built.

## Hotfixes from a `release/X.Y` branch

A fix for a released line while `main` has moved on works the same way, from a maintenance branch:

1. **Create the branch once** from the stable tag: *Code* → branch selector → *Tags* → `v0.9.0` → type `release/0.9` → *Create branch
   release/0.9 from v0.9.0*. (Branch names `release/X.Y`; the pipeline accepts only versions `X.Y.*` from it.)
2. **Fix by pull request** into `release/0.9` (CI runs on it), including `ContextIndexVersionPrefix` `0.9.1` and a `CHANGELOG.md`
   section `## [0.9.1-beta.1] - YYYY-MM-DD`. Bring the fix to `main` as well (a second pull request).
3. **Beta:** *Run workflow* with *Use workflow from* **`release/0.9`**, *action* `prerelease`, *version* `0.9.1-beta.1`; approve.
4. **Stable:** *Run workflow* from **`release/0.9`**, *action* `promote`, *version* `v0.9.1-beta.1`; approve. The image tag `0.9` moves to
   `0.9.1`; `latest` and the repository's *Latest release* move only if `0.9.1` is the newest stable version overall (not when `1.0.0`
   exists).

The workflow file and the release scripts used are those of the selected branch, so a `release/X.Y` branch keeps the pipeline it was cut with.

## Rules the pipeline enforces

| Rule | Where |
|---|---|
| Version is SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, no build metadata | `scripts/release/validate-tag.sh` |
| A *prerelease* run takes a prerelease version only; stable versions come only from *promote* | `scripts/release/plan.sh` |
| Releases come from `main` or `release/X.Y` with a matching `X.Y`, and the commit is on that branch | `plan.sh`, and the environments' deployment rules |
| An existing tag is never moved; a re-run continues with the tag's commit | `plan.sh`, `create-tag.sh` |
| No prerelease of a version that is released already | `plan.sh` |
| The promoted commit is the beta's commit; the stable tag does not exist elsewhere | `plan.sh` |
| A prerelease needs its `## [X.Y.Z-PRE]` section in the commit's `CHANGELOG.md`; a promotion needs a `## [X.Y.Z]` section at the head of the branch | `plan.sh` |
| `latest` / `X.Y` / *Latest release* move only for the newest version (version order, not text order) | `plan.sh`, `github-release.sh` |
| The CHANGELOG section is not empty and starts with `### Highlights` when it has highlights | `scripts/release/changelog-notes.sh` |
| A published GitHub release is never changed; a draft of a failed run is replaced | `scripts/release/github-release.sh` |
| Only a published beta whose assets and image carry this repository's checksums, signatures and build provenance is promoted | *Test · verify the beta* |
| `SHA256SUMS.txt` lists every asset with its SHA-256, nothing missing, nothing extra, and the release is complete (4 archives, SDK package, CLI tool packages, one SBOM each) | `scripts/release/check-checksums.py`: test stage, again in the publishing job, on the draft's attached assets before publishing (`github-release.sh`), and on the beta before a promotion |
| `SHA256SUMS.txt` and the image (by digest) are signed keyless and verified in the same run with the identity users check; a broken signature fails the run before anything is published | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, the publishing jobs |
| Every built program, package and image reports the release version | `build-artifact.sh`, the SDK, CLI tool and image jobs, the publish jobs |
| The CLI tool packages are complete: pointer package plus one package per RID, tool settings, runner `dotnet`, that platform's native libraries only | `scripts/release/check-cli-tool-packages.py` |
| One publication per tag at a time; runs of the same version wait for each other | workflow and job `concurrency` |

`scripts/release/self-test.sh` (run by CI) tests these scripts, the promotion, release-notes and hotfix rules included, against a
scratch Git repository and a stub of `gh`: also the checksum check (a complete release folder passes; a changed, extra or missing asset,
a missing or invalid signature bundle, an incomplete release and each malformed `SHA256SUMS.txt` fail), the signing identity (accepted
and refused workflow refs), and that a draft whose attached assets differ from the signed ones is never published.

## Dry runs

- On GitHub: *Run workflow* with **Dry run** checked runs the whole test stage (for a promotion: the plan, the verification of the
  beta when it is published, and the rebuild with the stable version) and stops. Until `RELEASE_PUBLISHING_ENABLED` is `true`, every run is a dry run.

  | In a dry run | |
  |---|---|
  | **runs** | every build and test of the test stage; `SHA256SUMS.txt` and the completeness check; the keyless signature of `SHA256SUMS.txt` and its verification (also that a changed file fails). The checksum file and its bundle are run artifacts (`integrity`); the signature is recorded in Sigstore's public transparency log with the repository, workflow and ref, which is intended and contains no secret |
  | **skipped** (they publish) | build-provenance attestations, the image push, the image signature and its verification, the tag, the GitHub release and the check of its attached assets |
- Locally, nothing leaves the machine:

  ```bash
  scripts/release/validate-tag.sh v0.9.0-beta.2
  scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
  scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
  scripts/release/changelog-notes.sh Unreleased                 # or a version
  scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
  scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
  python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
  scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
  dotnet pack src/ContextIndex.Cli -c Release -o dist -p:ContextIndexReleaseVersion=1.2.3-local.1   # CLI tool packages
  python3 scripts/release/check-cli-tool-packages.py dist 1.2.3-local.1
  scripts/release/self-test.sh
  python3 scripts/ci/check-workflows.py
  actionlint                                                    # if installed: lints the workflows (and their scripts with shellcheck)
  docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
  ```

  Building a test version writes it into the shared `bin/obj` folders; run a normal `dotnet build` afterwards.

## Release notes and highlights

`CHANGELOG.md` follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/): one `## [X.Y.Z(-PRE)] - YYYY-MM-DD` heading per
version (`## [Unreleased]` for the work in progress) with `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` and
`### Security` sections of `-` list items. The entries are written for developers and administrators: precise, technical, with
settings, APIs, migrations and measurements.

Each version may also have a **`### Highlights`** section, placed **first** (directly below the version heading; the pipeline refuses
highlights in another place):

- 3 to 10 bullets in plain language for the people who use ContextIndex, not for its developers: what they can do now, what got
  better for them. No class names, settings keys, endpoints or migrations; one sentence or two each, a short bold lead-in is fine.
- Only user-visible changes; anything a user would not notice stays in the technical sections only.
- Inline Markdown only (`**bold**`, `*italics*`, `code`, http(s) links); no HTML, no images (they are not rendered).
- Keep adding to the `[Unreleased]` highlights while working, like the other sections; when a release is cut they move with the version.

Where the notes appear:

- **GitHub release:** `scripts/release/changelog-notes.sh` publishes the whole section of the version, the highlights included and
  first, as the body of the release; `scripts/release/release-body.sh` appends the container image (tag and digest), the verification
  commands and, for a promotion, the beta whose commit was built. A prerelease takes the section from the `CHANGELOG.md` of the
  released commit (the one compiled into the app); a stable release requires its own `## [X.Y.Z]` section at the head of the branch.
- **In the app:** *Release notes* (`/release-notes`, for every signed-in user) reads the `CHANGELOG.md` compiled into the web host (an
  embedded resource of `ContextIndex.Web`, so it works offline): the versions up to the installed one, newest first; a development
  build shows `[Unreleased]` as *In development*. Highlights are shown first and prominently; the technical sections are behind
  *All changes*. After an upgrade each user sees a dot on the user menu and a one-time notice until they open the page
  ([UPDATES.md](UPDATES.md#release-notes-in-the-app)).
- **Update check:** administrators see the GitHub release body (with its highlights) of newer releases on *Administration → Updates*.
  A non-empty `### Security` section marks the release as a security release there: the update notification of administrators becomes
  a warning ([UPDATES.md](UPDATES.md#notifications)). Use it only for real security fixes, so the warning keeps its meaning.

The parser (`ContextIndex.Core.Versioning.ChangelogParser`) is tolerant: unknown `###` headings are shown as written, malformed version
headings and dates are skipped with a warning in the web host's log; `ChangelogParserTests` checks that the repository's
`CHANGELOG.md` parses without warnings.

## First release and the road to 1.0

The planned versions are in [VERSIONING.md](VERSIONING.md#version-plan).

1. **`v0.9.0-beta.1`** (first public release): `ContextIndexVersionPrefix` is `0.9.0` already. CHANGELOG heading
   `## [0.9.0-beta.1] - YYYY-MM-DD`; *Run workflow* → `prerelease`, `0.9.0-beta.1`. Result: archives `contextindex-0.9.0-beta.1-<rid>.*`,
   `ContextIndex.Plugins.Sdk.0.9.0-beta.1.nupkg`, `ContextIndex.Cli.0.9.0-beta.1.nupkg` plus `ContextIndex.Cli.<rid>.0.9.0-beta.1.nupkg`, image `ghcr.io/<owner>/contextindex:0.9.0-beta.1` (no `0.9`, no `latest`), a GitHub
   prerelease; every binary, the UI, the API and MCP report `0.9.0-beta.1`.
2. **More betas / release candidates**: `0.9.0-beta.2`, `0.9.0-rc.1`, each with its own CHANGELOG section; prefix unchanged.
3. **`v0.9.0`** (stable): a pull request with the `## [0.9.0]` CHANGELOG section, then *Run workflow* → `promote`, the proven beta or
   release candidate (for example `v0.9.0-rc.1`). Its commit is rebuilt as `0.9.0`; first image with `0.9` and `latest`. Then raise
   the prefix to the next planned version.
4. **`v1.0.0`**: set the prefix to `1.0.0` (development builds become `1.0.0-dev+<commit>`), publish `1.0.0-rc.N` and promote the proven
   one. Plugins keep loading as long as the plugin API version stays `1`; their `host.minVersion "0.9.0"` is still satisfied.

## One-time setup when the repository goes public

### When the repository goes public

Work through this list in order; every step is in the GitHub web UI of the repository (*Settings* needs the admin role). Until step 7
is done, every run of the Release pipeline stays a dry run.

- [ ] 1. **Branch ruleset: no direct pushes, pull requests only** ([below](#branch-ruleset-all-branches)).
- [ ] 2. **Tag ruleset for `v*`** ([below](#tag-ruleset-release-tags)): release tags can never be moved or deleted.
- [ ] 3. **Actions settings** (*Settings → Actions → General*):
       - *Workflow permissions*: **Read repository contents and packages permissions** (each job requests what it needs); leave *Allow
         GitHub Actions to create and approve pull requests* unchecked.
       - *Approval for running fork pull request workflows from contributors*: the strictest option (*Require approval for all
         outside collaborators* / *external contributors*, depending on the current wording), at least *first-time contributors*, so
         code from unknown forks does not run before a maintainer looked at it.
       - *Runners*: use only GitHub-hosted runners; do not add self-hosted runners ([why](#no-self-hosted-runners)).
- [ ] 4. **Code security** (*Settings → Code security*): enable Dependabot alerts and security updates, secret scanning with push
       protection, and code scanning; then set the repository variable `CODE_SCANNING_ENABLED` = `true` so `codeql.yml` uploads its
       results (they are free for public repositories).
- [ ] 5. **Create the environments `test`, `prerelease` and `release`** ([below](#environments-test-prerelease-release)) - *before*
       step 7: GitHub silently creates an unprotected environment when a workflow refers to one that does not exist.
- [ ] 6. **Dry run**: *Actions → Release pipeline → Run workflow*, `prerelease`, the next beta version, *Dry run* checked. Check that the
       stage test is green and that the run waits for nothing.
- [ ] 7. **Enable publishing**: *Settings → Secrets and variables → Actions → Variables → New repository variable*
       `RELEASE_PUBLISHING_ENABLED` = `true`.
- [ ] 8. **First beta** ([Publishing a beta](#publishing-a-beta)).
- [ ] 9. **GHCR** (after the first beta): the first publish creates `ghcr.io/<owner>/contextindex` (owner = the repository owner, from
       the GitHub context). *Package settings*: **Change visibility → Public** (pullable without credentials), and check that the package
       is linked to the repository (*Connect repository*) with *Manage Actions access* giving this repository **Write**.
- [ ] 10. Optional, recommended: **Immutable releases** (*Settings → General → Releases*, where offered): published releases and their
       tags can no longer be changed. The pipeline uploads everything to a draft first, which this setting allows.

No secrets are needed: GHCR, attestations and cosign use the workflow's `GITHUB_TOKEN` and its OIDC identity, and only the jobs of the
protected stages get write permissions (plus `id-token: write` for the signing job of the test stage, which runs in the environment
`test`).

### Environments `test`, `prerelease`, `release`

*Settings → Environments → New environment*, three times:

| Setting | `test` | `prerelease` | `release` |
|---|---|---|---|
| *Required reviewers* | none (automatic) | the owner (later: the maintainers) | the owner (later: the maintainers) |
| *Prevent self-review* | - | off while there is a single maintainer (otherwise nobody can approve), on as soon as there are two | same |
| *Wait timer* | none | none (optional: minutes to cancel a mistaken approval) | none |
| *Allow administrators to bypass configured protection rules* | - | **unchecked** | **unchecked** |
| *Deployment branches and tags* | *Selected branches and tags* | same | same |
| rules (*Add deployment branch or tag rule*) | branch `main`, branch `release/*`, tag `v*` | same | same |
| *Environment secrets / variables* | none | none | none |

The deployment rules mean that a run started from any other branch (for example a feature branch with an edited workflow file) fails
at its first job and can never reach the prerelease or release stage; the required reviewers mean that nothing is published without a
person pressing *Approve*.

### Branch ruleset (all branches)

Nobody pushes directly to any branch of the repository; every change arrives as a pull request that passed CI.

1. *Settings → Rules → Rulesets → New ruleset → New branch ruleset*.
2. *Ruleset name* `all-branches-pull-requests-only`, *Enforcement status* **Active**.
3. *Bypass list*: leave it **empty** (recommended; see the trade-off below).
4. *Target branches → Add target → Include all branches* (the ruleset shows `~ALL`; equivalent: *Include default branch* plus
   *Include by pattern* `**`). Then *Add target → Exclude by pattern* `dependabot/**`: Dependabot creates, rebases (force-pushes) and
   deletes its own branches; its pull requests into `main` are still protected by this ruleset.
5. *Branch rules* - check:
   - **Restrict deletions** (this also keeps the `release/X.Y` maintenance branches).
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

Release tags are created by the pipeline after an approval and must never move afterwards.

1. *Settings → Rules → Rulesets → New ruleset → New tag ruleset*, name `release-tags`, *Enforcement status* **Active**.
2. *Target tags → Add target → Include by pattern* `v*`.
3. *Tag rules*: **Restrict updates**, **Restrict deletions**, **Block force pushes**.
4. Leave **Restrict creations unchecked**: the pipeline creates the tags with the workflow's `GITHUB_TOKEN` (the *github-actions* bot),
   and a ruleset that restricts creations refuses that. Who may release is decided by the required reviewers of the `prerelease` and
   `release` environments instead. A prerelease tag pushed by someone with write access only starts the pipeline, which then waits for
   an approval.
5. *Bypass list*: the owner (*Repository admin* role, mode *Always*), only to delete a mistaken tag that was never released.

### No self-hosted runners

The workflows use GitHub-hosted runners only (`scripts/ci/check-workflows.py` refuses `self-hosted`), and none should be registered for
this repository. On a public repository anyone can open a pull request, and its workflow runs on whatever runner the workflow names. A
self-hosted machine keeps state between jobs (files, caches, processes, credentials of the machine, its network position), so one
malicious pull request could leave something behind that a later release job picks up, or reach the owner's network. GitHub-hosted
runners are fresh virtual machines that are discarded after every job.

## Security of the pipeline

- **Fork pull requests never reach publishing.** `release.yml` has no `pull_request` trigger (only *Run workflow* and prerelease tag
  pushes, both need write access); `ci.yml` runs for pull requests with a read-only token and no secrets; no workflow uses
  `pull_request_target` or `workflow_run`, except the contributor agreement check below. `scripts/ci/check-workflows.py` (CI) enforces all
  of this, and that write permissions exist only in `release.yml` jobs that run in the `prerelease` or `release` environment and only when publishing was decided.
- **Credentials are scoped per job.** The top-level token is `contents: read`. Only the prerelease and release jobs get `contents`,
  `packages`, `id-token` and `attestations: write`; the GHCR login uses that job's `GITHUB_TOKEN`. Both jobs run in protected
  environments. One test-stage job, *Test · SHA256SUMS.txt and its keyless signature*, gets `id-token: write` and nothing else: the
  OIDC token is all a keyless signature needs, and signing in the test stage lets a dry run sign and verify too. It runs in the
  environment `test` (its deployment rules admit only `main`, `release/*` and `v*`), uses no stored secrets and publishes nothing; it
  refuses to sign when the run's identity would not match the documented one. `scripts/ci/check-workflows.py` allows `id-token: write`
  outside the protected environments only for such a job (no other write permission, environment `test`, no secrets, `cosign
  sign-blob` and `cosign verify-blob`), and `scripts/ci/test-check-workflows.py` proves that each widening fails. The release pipeline
  uses no stored secrets (the only secret, `PERSONAL_ACCESS_TOKEN`, belongs to
  the contributor agreement check below).
- **No secrets in logs.** The token reaches tools only through `docker/login-action` (Docker config) and the `GH_TOKEN` variable, never
  on a command line; scripts do not trace (`set -x`); GitHub masks the token in all output. Inputs reach scripts as environment
  variables, never inside `run:` code (no script injection), and are validated before use.
- **Pinned and reviewed actions** (see [Supply chain policy](#supply-chain-policy)), checkouts without persisted credentials.
- **What was tested ships.** The archives, the SDK package and the SBOMs published by a stage are the files built and tested earlier
  in the same run. The image is pushed by the publishing job from the test stage's build cache with the same commit and build
  arguments, and the pushed image is checked again (version, non-root) before it is attested and signed. A stable release is the
  beta's commit, rebuilt with the stable version and tested again in the promote run.

### Contributor agreement check

`cla.yml` (CLA Assistant Lite) is the one workflow allowed to use `pull_request_target`: it must comment on pull requests from forks
and set a status, which the read-only `pull_request` token cannot do. `pull_request_target` runs with the base repository's token, so
the danger is a workflow that fetches the pull request's code and runs it. `scripts/ci/check-workflows.py` therefore allows it only
while `cla.yml` cannot do that:

- triggers `issue_comment` and `pull_request_target` only, never `workflow_run`;
- one job on `ubuntu-latest` with exactly one step: `contributor-assistant/github-action`, pinned to a commit SHA;
- no `actions/checkout`, no `run:` steps, no reference to the pull request's head (`github.event.pull_request.head`, `head_ref`,
  `merge_commit_sha`);
- no `contents: write` (the signatures go to the private repository `context-index/contextindex-cla-signatures` with the
  `PERSONAL_ACCESS_TOKEN` secret, a fine-grained token limited to that repository).

Any other workflow using `pull_request_target` fails the check. `scripts/ci/test-check-workflows.py` (CI) proves that the real
`cla.yml` passes and that each forbidden change (checkout, run step, head reference, write permission, other trigger, other runner,
unpinned or different action, second job, other file) fails. Updating the action means a new pinned SHA with its version comment.

## Artifacts and verification

| Asset | Contents |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` | `web/` (web host), `cli/` (CLI + stdio MCP), `contrib/` (service sample: `systemd/contextindex.service` on Linux, `launchd/local.contextindex.plist` on macOS; [DEPLOYMENT.md](DEPLOYMENT.md#running-as-a-service)), `LICENSE`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION` |
| `ContextIndex.Plugins.Sdk.<version>.nupkg` | plugin SDK package (install from the file or a private feed; not on nuget.org) |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | the CLI as a .NET tool (command `contextindex`): a pointer package plus one framework-dependent package per RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`) with only that platform's native libraries; `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([DEPLOYMENT.md](DEPLOYMENT.md#cli-as-a-net-tool)); not on nuget.org |
| `*.spdx.json` | SPDX 2.3 SBOM of each archive/package |
| `SHA256SUMS.txt` | SHA-256 of every asset (`sha256sum` format, sorted); `scripts/release/check-checksums.py` checks it lists exactly the attached files |
| `SHA256SUMS.txt.sigstore.json` | keyless Sigstore signature of `SHA256SUMS.txt` (cosign bundle: signature, certificate, transparency log entry) |
| image `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 + linux/arm64; tag `X.Y.Z-PRE` for prereleases; `X.Y.Z`, and for the newest versions `X.Y` and `latest`, for stable releases; BuildKit SBOM and provenance in the image index; GitHub provenance attestation; cosign signature by digest |

**nuget.org is a later owner decision.** The plugin SDK and the CLI tool packages are release assets only; no workflow pushes them to
a feed and the pipeline has no NuGet API key. Publishing them on nuget.org would need the owner's decision first, then: reserving the
`ContextIndex.*` ID prefix, an API key scoped to these package IDs as a secret of the `release` environment only, a push step in the
publishing jobs (after the GitHub release, `dotnet nuget push` of exactly the tested files, `--skip-duplicate`) and a policy check in
`scripts/ci/check-workflows.py` for it. The CLI packages (about 32 MB per platform) are well below nuget.org's 250 MB limit, which
`check-cli-tool-packages.py` also checks. Until then users install with `--source <folder>` (or `--add-source`).

Archives are **self-contained** (no .NET installation needed) and not single-file (plugins and the ONNX Runtime native libraries load
from disk). The container image is framework-dependent on `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04, pinned digest).

The user guide, with Windows, macOS and Linux commands, SmartScreen and Gatekeeper, the .NET tool and Docker, is
[VERIFY-DOWNLOAD.md](VERIFY-DOWNLOAD.md); each release body repeats the commands with the image digest. For maintainers:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
```

### GPU embeddings in the release archives

What each archive gets (owner decision of 2026-11-24: GPU embeddings wherever they work without extra installs):

| Archive | ONNX Runtime | GPU embeddings |
|---|---|---|
| `win-x64` (and `win-arm64` when built) | DirectML build, 1.24.4 (`-p:ContextIndexDirectML=true`) | DirectML on any DirectX 12 GPU. Windows 11 brings a recent enough `DirectML.dll`; Windows 10 (and older Windows 11 versions) can install Microsoft's redistributable from the Hardware tab |
| `osx-arm64` | CPU package, 1.32 (it contains the CoreML execution provider) | CoreML ("Apple GPU / Neural Engine"), only when an administrator chooses it; **not verified on real hardware yet**, every failure falls back to the CPU |
| `linux-x64`, `linux-arm64`, the container image | CPU package, 1.32 | none: CUDA would need CUDA 12 and cuDNN 9 installed by the user and GPU packages of several hundred MB |
| CLI .NET tool packages | CPU package, 1.32 | none (RID-agnostic packages) |

`scripts/release/onnx-flavor.sh <rid>` decides (`directml` for `win-*`, `cpu` otherwise); `build-artifact.sh` passes
`-p:ContextIndexDirectML=true` for `directml` and then runs `scripts/release/check-onnx-runtime.sh`, which fails the build when `web/` or
`cli/` has the other build of `onnxruntime.dll` (the DirectML build imports `DirectML.dll`, the CPU build does not mention it) or when any
`DirectML*.dll` is part of the archive. `CONTEXTINDEX_DIRECTML` in the environment of `build-artifact.sh`: `auto` (default; what
`release.yml` sets), `true` (the same, kept for older callers) or `false` (the CPU build for `win-*` too, e.g. a local developer
archive). `scripts/release/self-test.sh` covers both scripts.

**DirectML.dll is never shipped.** The redistributable (`Microsoft.AI.DirectML`, 18.5 MB per architecture) is not MIT-licensed
(THIRD-PARTY-NOTICES.md); `Microsoft.AI.DirectML` is referenced with `ExcludeAssets="all"` only so that NuGet does not copy it. ONNX
Runtime loads `DirectML.dll` by name when it creates the first DirectML session (a delay-loaded import), so Windows' own copy in System32
is used, unless a module with that name is already loaded, which the loader then uses wherever it lies.

**Minimum DirectML version: 1.14.0** (`DirectMlRuntime.MinimumVersion`), measured with ONNX Runtime 1.24.4 on the catalog models
(multilingual-e5-small int8 and fp16, embeddinggemma-300m) by loading each redistributable by its full path before the session: 1.9.0,
1.10.0, 1.12.1 and 1.13.1 create the session but fail the first inference (`LayerNormalization`: `E_INVALIDARG`); 1.14.0, 1.14.1,
1.15.0 and Windows 11's in-box 1.15.6 work. Windows 10 ships DirectML 1.0/1.1 (its file version is the Windows version, `10.0.x`),
Windows 11 21H2 1.4. The Hardware tab reads the version of the DLL that would be used and shows `directml-outdated` below 1.14.0: the
GPUs are listed but cannot be chosen, and the model runs on the CPU.

**Windows 10: the redistributable, installed at runtime.** Where Windows' DirectML is too old, an administrator can install the official
NuGet package `Microsoft.AI.DirectML` 1.15.4 (the version ONNX Runtime 1.24.4 is built against) from the Hardware tab or the API:

1. *Download* (`POST /api/v1/admin/embedding-hardware/directml/download`, audited `embedding-hardware.directml-downloaded`): the package
   (about 193 MB; it also contains Xbox, Linux, debug and symbol files) comes from the NuGet feed (`ContextIndex:Embeddings:DirectMlFeed`,
   nuget.org by default; an internal mirror, or `off`). Its SHA-512 is read from the feed's catalog entry (on nuget.org it must also equal
   the pinned hash of 1.15.4), the download is hashed while it is written and deleted when it does not match. The license is read from
   the package (`LICENSE.txt`, named by the nuspec) and returned with its SHA-256; the package waits in `<data>/native/directml/download`.
2. *Install* (`POST …/directml/install` with `licenseAccepted` and the `licenseSha256` that was shown; audited
   `embedding-hardware.directml-installed`): the package is hashed again, only `bin/<arch>-win/DirectML.dll` and the license are
   extracted (fixed names, nothing else from the package reaches the disk) into `<data>/native/directml/1.15.4` with an `install.json`
   (package, hash, license hash, who, when), and the DLL is loaded by its full path. GPU embeddings then work without a restart, unless
   another DirectML was loaded earlier in the process (then after a restart; at every start the redistributable is loaded before any
   DirectML session exists).
3. *Remove* (`DELETE …/directml`, audited `embedding-hardware.directml-removed`): deletes it and a waiting download; a loaded copy is
   marked and deleted at the next start.

This is robust because nothing outside the data directory changes, the package is verified against the catalog, the license is the one
in the verified package and accepted by its hash, and every GPU failure still falls back to the CPU. Measured on the owner's laptop (DirectML
build): the cached 1.15.4 package installed through the API is loaded from the data directory instead of Windows' 1.15.6 and runs the
fp16 model on the RTX 5080 (`DirectMlRedistributableHardwareTests`, opt-in with `CONTEXTINDEX_TEST_DIRECTML_REDIST=1`).

Measured on one laptop (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M; other programs were running):

| | CPU build (1.32.0) | DirectML build (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20.6 MB | 17.3 MB (no extra download on Windows 11: `DirectML.dll` ships with Windows) |
| int8 model on the CPU | 50–55 chunks/s | 46–50 chunks/s (about 8 % slower, within the noise of a shared machine) |
| fp16 model on the CPU | 25–32 chunks/s | 25–26 chunks/s (full graph optimization fails on fp16 graphs; basic optimization is used) |
| int8 model on the RTX 5080 | – | 146–160 chunks/s (selectable, with the warning that the model is made for the CPU) |
| fp16 model on the RTX 5080 | – | 320–470 chunks/s |
| int8 model on the Radeon 890M | – | 12–13 chunks/s (selectable, with the warning that an integrated GPU is usually slower) |
| fp16 model on the Radeon 890M | – | the GPU resets (`887A0006`, "GPU will not respond"); **disabled** since: half-precision models are never put on an integrated GPU used through DirectML |

One archive serves every Windows machine: the DirectML build contains the CPU execution provider, and every GPU failure falls back to the
CPU with the reason on the Hardware tab. The remaining costs:

- **ONNX Runtime 1.24.4 is the last DirectML release.** Windows stays on it while Linux, macOS and the container move on (1.32 today):
  two runtime versions and Windows without later fixes. CI runs the tests on the CPU build and compiles the DirectML build on Windows
  (`ci.yml`, after the tests, about two minutes); the DirectML build's tests run locally (below).
- **CoreML is untested.** It is offered as one device, never chosen automatically, marked "not verified on real hardware yet" in the UI
  and API (`coreml-unverified`), uses the ML Program format on all compute units and falls back to the CPU on any failure. Remove the mark
  once it was measured on a Mac.

**Checking the DirectML build locally** (Windows; CI only compiles it):

```bash
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=true        # 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release                                          # back to the CPU build before other tests
```

Alternatives, measured or checked:

- **WebGPU plugin execution provider** (`Microsoft.ML.OnnxRuntime.EP.WebGpu`, MIT, preview 0.5/0.6, on top of the current CPU package):
  one runtime version on Windows (Direct3D 12), Linux (Vulkan, `libvulkan.so.1` from the GPU driver) and macOS (Metal); 14 MB
  (+ 18 MB `dxcompiler.dll` on Windows, + 11.5 MB of the preview D3D12 Agility SDK in 0.6, which needs Windows Developer Mode) per
  platform. On the measured machine both versions found both GPUs but ended the process while creating a session for the fp16 model.
  Not usable yet; worth re-testing when it leaves preview (it would also give Linux a GPU without CUDA).
- **CUDA / TensorRT (Linux, Windows):** the GPU packages are several hundred MB and need CUDA 12 and cuDNN 9 installed by the user.
  Not without extra installs; a separate GPU download at best.
- **Windows ML (Windows App SDK 1.8):** a system-wide ONNX Runtime with vendor execution providers downloaded on demand; needs Windows
  11 24H2 and the Windows App SDK runtime. A larger change of the deployment, not done.

macOS: the `osx-arm64` binaries are ad-hoc signed by the SDK, not notarized; Gatekeeper requires `xattr -dr com.apple.quarantine <folder>`
(or running from a terminal). Windows binaries are not Authenticode-signed. Both are documented limitations (no paid code signing;
checksums and keyless signatures instead).

### Checksums and signatures

- **One checksum file, one signature.** The test stage writes `SHA256SUMS.txt` (`scripts/release/checksums.sh`) for all assets: the four
  archives, the plugin SDK package, the CLI tool packages and their SBOMs. `scripts/release/check-checksums.py --version <version>`
  requires exactly that set: every file listed with a matching SHA-256, no file without a line, no line without a file, nothing that is
  not part of the release. cosign signs the checksum file (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`); one signature
  covers every listed file.
- **Keyless.** cosign gets a short-lived certificate from Sigstore's Fulcio for the job's GitHub OIDC token; there is no key to store,
  rotate or leak, and the signature is recorded in the public Rekor log. The certificate names the workflow at the ref the run was started
  from. Releases are started from `main`, a `release/X.Y` branch (*Run workflow*) or a pushed prerelease tag, so the identity users check
  is the regexp of `scripts/release/sigstore.sh identity` (for this repository:
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`) with the issuer `https://token.actions.githubusercontent.com`. An identity restricted to
  `refs/tags/v…` would reject every release started with *Run workflow*, which runs on a branch. Before signing, the job checks that
  its own identity (`GITHUB_WORKFLOW_REF`) matches that regexp.
- **Verified in the same run.** Right after signing, the test stage verifies the bundle with that identity and the run's commit
  (`--certificate-github-workflow-sha`) and checks that a changed `SHA256SUMS.txt` fails. The publishing job checks the downloaded
  assets and verifies the signature again before it attests or tags anything, signs the pushed image by digest (`cosign sign --yes
  <image>@sha256:<digest>`, never a tag) and verifies it with `cosign verify`, and `scripts/release/github-release.sh` publishes the draft
  only when its attached assets match the signed checksum file byte for byte. Any failure stops the run; nothing is published.
- **Tools.** `sigstore/cosign-installer` (pinned by commit SHA, installs cosign 3.x and checks its checksum); `actions/attest-build-provenance`
  for the GitHub attestations (publishing jobs only).

## Supply chain policy

- Third-party actions are pinned to full commit SHAs with the version as a comment; `scripts/ci/check-workflows.py` (CI) refuses unpinned
  actions, missing top-level `permissions`, write permissions outside the protected jobs of `release.yml`, self-hosted runners and the
  privileged triggers. Dependabot proposes updates; review the diff of the action before merging.
- Every job starts with `contents: read`; only the prerelease and release jobs get write permissions (above), and the test-stage signing
  job `id-token: write` alone. Checkouts never persist credentials.
- Base images (`docker/Dockerfile`) and the PostgreSQL image of `compose.release.postgres.yaml` are pinned by digest.
- `scripts/ci/check-vulnerable-packages.sh` fails CI on High/Critical NuGet advisories (direct and transitive); restore audits as well.
- PDFsharp-MigraDoc stays on the MIT 6.2.x line (6.5+ is AGPL); Dependabot ignores the newer versions.

## Other workflows

| Workflow | Trigger | Purpose |
|---|---|---|
| `ci.yml` | push to `main`/`feature/**`, pull requests, manual, `workflow_call` | build and all test suites on Windows, Linux x64/arm64, macOS arm64; Docker image + Compose (development and production files); workflow policy; vulnerable packages; release-script self-test; SDK pack; CLI tool packages (pack, check, install and run). Also the test stage's CI gate. |
| `codeql.yml` | push/PR to `main`, weekly | CodeQL C# (`build-mode: none`, security-and-quality); results go to Code scanning only when the repository variable `CODE_SCANNING_ENABLED` is `true` (requires code scanning to be enabled; GitHub Code Security for private repositories), otherwise they are kept as the `codeql-csharp-sarif` artifact |
| `release.yml` (*Release pipeline*) | *Run workflow* (`action`, `version`, `commit`, `dry_run`), push of a prerelease tag `vX.Y.Z-PRE` | the stages above |
| Dependabot | weekly | NuGet, GitHub Actions, Dockerfile and Compose digests (pull requests only) |

There is no nightly or other scheduled build workflow, and none is planned: every pull request and every push to `main` runs
`ci.yml`, and releases are made by the Release pipeline only. (`codeql.yml` has a weekly schedule for the security analysis; it builds
nothing that is published.)

## Known limitations

- The pipeline cannot be run before the repository is public (GitHub Actions is disabled); its scripts are tested locally and in CI by
  `scripts/release/self-test.sh`, and the workflow is linted with `actionlint`.
