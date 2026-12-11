<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 -->
# Backup mirrors

`.github/workflows/mirror.yml` keeps private copies of this repository on another GitHub repository and on Azure DevOps.

| When | What |
| --- | --- |
| Every push and every deleted branch or tag | All branches and tags are mirrored (never `refs/pull`). Pushes outside `main` start the run on `main`. |
| Nightly (02:17 UTC) | Full sync, then issues, pull requests, comments, discussions, releases with their asset list and settings as JSON. |
| Weekly (Sunday 03:47 UTC) | Sync, then an integrity check: fresh clones of the source and of each mirror, same refs, same commit count, `git fsck`. |

## Protection

A mirror never loses a commit to a rewrite or deletion at the source. Before a branch is force-pushed or deleted, or a tag moved or
deleted, the value the mirror holds is saved as `refs/backup/<date>/<time>-<run>/heads|tags/<name>`. A host that refuses that
namespace gets the same names under `refs/tags/backup/`. If the backup cannot be saved, the mirror stays unchanged. After the update the
run fails and opens (or comments on) the issue "Backup mirror alert". A deleted branch whose commits are still on another ref (a merged
pull request branch) gets its backup ref but no alert; the counts say how many deletions left commits on no other ref. Branches under `dependabot/` are the exception: Dependabot rebases and deletes them all
the time, so they are updated and deleted without backup refs and without an alert (the counts list them as `dependabot=`).

Logs and the issue carry counts only. Ref names and commit ids are written to the mirror itself: branch `mirror-export`, folder
`alerts/`. The export is on the same branch, folder `export/`. The names `mirror-export` and `backup/*` (tags) are reserved.

## Configuration

Nothing runs until the repository variable `MIRROR_ENABLED` is `true`. The secrets belong to the environment `mirror`, with the
deployment branch rule `main` only. The job uses it with `deployment: false`, so a run leaves no deployment record on the public
repository page. A run without the secrets ends successfully and does nothing.

| Secret | Content |
| --- | --- |
| `MIRROR_GITHUB_URL`, `MIRROR_GITHUB_TOKEN` | HTTPS address of the private GitHub mirror; fine-grained token for that repository only: Contents and Workflows read and write |
| `MIRROR_AZURE_URL`, `MIRROR_AZURE_TOKEN` | HTTPS address of the Azure DevOps repository; personal access token with Code read and write |
| `MIRROR_SETTINGS_TOKEN` (optional) | Fine-grained token for this repository, read only, so the export includes the protected settings |

Set the address and the token of a target together. Turn GitHub Actions off in the GitHub mirror, or its copy of the workflows runs there.

The export does not contain secret values, release asset files, draft releases or the wiki. Webhook addresses are reduced to the host.

## By hand

```sh
bash scripts/mirror/mirror.sh sync    <source-url> <mirror-url> <report-folder>   # 0 in sync, 3 after a rewrite or deletion, 1 failed
bash scripts/mirror/mirror.sh verify  <source-url> <mirror-url> <report-folder>   # 0 equal, 3 drift
bash scripts/mirror/mirror.sh restore <mirror-url> <new-empty-repository-url>     # branches and tags
```

`MIRROR_TOKEN` is the password of the mirror, `SOURCE_TOKEN` that of the source (in `restore`: of the new repository). Without them
Git uses its own credentials. To bring back one rewritten or deleted ref, fetch its backup ref from the mirror and push it:

```sh
git fetch <mirror-url> refs/backup/<date>/<time>-<run>/heads/<name>
git push origin FETCH_HEAD:refs/heads/<name>
```

## Test

`bash scripts/mirror/test-mirror.sh` runs the workflow's steps against local repositories (no network): the no-op, seeding, a
force-push, deletions, a moved tag, a refused backup, drift, restore, export and alert. CI runs it.
