# Updates

*Administration → Updates* (`/admin/updates`, administrators only) shows the installed build and - only if an administrator wants it -
whether a newer release exists, its release notes and how to upgrade. ContextIndex never updates itself.

## Offline by default

- **No outbound connection** is made for updates until an administrator either enables the periodic check or presses *Check now*. The
  default installation, the CLI and the stdio MCP server never contact GitHub.
- `ContextIndex:Updates:Allowed=false` removes the possibility entirely (air-gapped or centrally managed installations): the page shows the
  installed version only, and the API refuses checks and downloads.
- A check is **one** HTTPS `GET https://api.github.com/repos/<owner>/<repo>/releases?per_page=30` with a generic `User-Agent`, the API
  version header and an `If-None-Match` ETag. It carries no project, user, host or installation data and no credentials.
- Offline, blocked or failing checks are shown as such ("GitHub could not be reached"), keep the last known releases and back off
  (1 h, 2 h, … up to 24 h); nothing else in ContextIndex depends on the check.

## What is compared

| Installed build | Offered |
|---|---|
| stable release `X.Y.Z` | newer stable releases (channel *stable*), or also prereleases (channel *prerelease*) |
| prerelease `X.Y.Z-rc.N` | the same; `X.Y.Z` is newer than `X.Y.Z-rc.N` (SemVer precedence). The beta `0.9.0-beta.1` on channel *stable* is offered `0.9.0`; `0.9.0-beta.2` only on channel *prerelease* |
| development build `X.Y.Z-dev+sha` | releases newer than `X.Y.Z-dev` (so `X.Y.Z` itself), marked as approximate |

- Versions are compared with SemVer 2.0.0 precedence (`SemanticVersion`). Drafts are ignored; tags that are not `vMAJOR.MINOR.PATCH[-PRE]`
  are skipped (reported as a warning); a SemVer prerelease is always treated as a prerelease.
- Warnings: development build, new major version (read the release notes for manual steps), installed version not among the published
  releases (withdrawn/deleted release), skipped invalid releases.
- Release notes are Markdown from GitHub and treated as untrusted: rendered without raw HTML, without images (no external requests from the
  page), with http(s) links only (`rel="noopener noreferrer nofollow"`), length-limited.
- Names, URLs and asset metadata are validated: `html_url` must be on `https://github.com/`, asset names are plain file names, asset URLs
  must be HTTPS on an allowed download host, sizes non-negative, digests 64 hex characters.

## Rate limits and caching

Unauthenticated GitHub API requests are limited per IP address (60/hour at the time of writing). The check honours `Retry-After` and
`X-RateLimit-Reset` (bounded to 1 minute … 24 hours), sends conditional requests (304 responses do not count against the limit), retries a
timeout or 5xx response once, reads at most 2 MB and keeps at most 20 releases. The result is stored in the management database
(`ci_settings` keys `updates` and `updates.state`), so the page and the navigation indicator work after a restart without a new request.

## Notifications

With *Notify administrators* on, an available update shows a *New* mark at *Updates* in the navigation and an informational entry in the
notification bell - administrators only, computed from the cached result (no network).

**Security releases.** When a newer release of the selected channel (the latest one or one in between) has a non-empty
`Security` section in its GitHub release notes (the `### Security` section of `CHANGELOG.md`, which the release workflow publishes
as the release body), the update is flagged more prominently: the bell entry is a warning (*Security update available*), the
*Updates* page shows a warning instead of the information and marks the release with a *Security* badge, and the e-mail,
Telegram and webhook notification ([NOTIFICATIONS.md](NOTIFICATIONS.md)) has warning severity and the title *Security update: ContextIndex X is
available*. Nothing else is sent or fetched for this: the flag is read from the notes the check already has.

## Release notes in the app

*Release notes* (`/release-notes`, every signed-in user; in the user menu, the navigation and behind the version in the sidebar) shows
the notes of the **installed** build without any network: the web host embeds `CHANGELOG.md` at compile time. It lists the versions up
to the installed one, newest first (a development build: `[Unreleased]` as *In development*), the plain-language `### Highlights` first
and the technical sections behind *All changes*, with a search and a section filter ([RELEASING.md](RELEASING.md#release-notes-and-highlights)).
The notes are English in every UI language and rendered like the update check's notes (no raw HTML, no images, http(s) links only).

- **Newer releases** are not described there: when the periodic check is enabled and its cached result knows a newer release,
  administrators see *Newer release available: vY* with a link to this page, which keeps the full notes. The page never contacts GitHub.
- **What's new after an upgrade:** each user's last seen version is stored in `ci_settings` (key `release-notes.seen:<user id>`, the
  version strings only). When the installed version is newer (SemVer precedence; development builds of one version line count as one
  version), the user menu shows a dot, *Release notes* in the navigation a *New* mark, and a one-time notice "ContextIndex was updated
  to vX - see what's new" appears above the notifications. Opening the page marks the notes as seen; dismissing the notice hides it for
  that version. A user without a record (a new account, or the first version with this page) is recorded silently: nobody is told about
  the version they started with.
  On the first visit of the page after an upgrade, the versions since the last seen one (newer than it, up to the installed one)
  carry a *New for you* badge and their technical changes are open, under a summary *New since your last visit*; the marks stay
  until the user's next session. The notes come from the build itself, so this works offline.

## Upgrading

- **Direct installation:** *Download and verify* fetches `contextindex-<version>-<rid>.(zip|tar.gz)` of this platform into
  `<data>/updates/<version>/`: HTTPS only, every redirect checked against `ContextIndex:Updates:AllowedDownloadHosts`, connections to
  loopback/private/link-local addresses refused after DNS resolution, size checked against the release metadata and
  `MaxDownloadBytes` (1 GB), free disk space checked, SHA-256 verified against the release's `SHA256SUMS.txt` (and GitHub's asset digest
  when reported), written to a temporary file and moved into place only when verified; cancelling or any failure deletes it. Build
  provenance and the Sigstore signature of `SHA256SUMS.txt` are not verified in-process; the page shows `gh attestation verify`, and
  [VERIFY-DOWNLOAD.md](VERIFY-DOWNLOAD.md) the `cosign verify-blob` command. **Installing is manual** (stop, extract into a new
  folder, start; [UPGRADING.md](UPGRADING.md)) - the running binaries are never touched and there is no install button.
- **Containers:** no download; the page shows the versioned image change for the production Compose files. The web process has no access to
  the Docker socket.
- Rolling back the binaries or the image does not roll back database migrations; see [UPGRADING.md](UPGRADING.md#rollback).

## Configuration (`ContextIndex:Updates`)

| Key | Default | Meaning |
|---|---|---|
| `Allowed` | `true` | `false` disables checks and downloads completely |
| `Repository` | the repository the release was built from | `owner/name` whose releases are checked (development builds have none until set) |
| `ApiBaseUrl` | `https://api.github.com` | HTTPS API base (GitHub Enterprise Server: `https://<host>/api/v3`) |
| `AllowedDownloadHosts` | `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com` | hosts release assets may come from (after redirects) |
| `MaxDownloadBytes` | `1073741824` | largest archive downloaded |
| `DownloadDirectory` | `<data>/updates` | where verified archives are stored |

Administrator settings (UI or `PUT /api/v1/admin/updates/settings`, audited): periodic check on/off (default off), channel
(`stable`/`prerelease`), interval 6-168 hours (default 24), notifications. API: `GET /api/v1/admin/updates`, `POST …/check`,
`GET|POST|DELETE …/download` - interactive administrator sessions only (API keys and OAuth tokens never), CSRF header for changes.
