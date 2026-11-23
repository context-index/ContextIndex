# Versioning

ContextIndex follows [Semantic Versioning 2.0.0](https://semver.org). One version describes the whole product: every assembly, the
web UI, the HTTP API, both MCP transports, the CLI (archive and .NET tool packages), the plugin SDK package and the container image
of a build carry the same version.

## Where the version comes from

| Build | Version | Channel | How |
|---|---|---|---|
| Prerelease `vX.Y.Z-beta.N` / `vX.Y.Z-rc.N` (any SemVer prerelease), built by the Release pipeline | `X.Y.Z-beta.N` | `prerelease` | the pipeline validates the version and passes `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N` |
| Stable release `vX.Y.Z`, promoted from a tested beta | `X.Y.Z` | `stable` | the stable release is built from the same commit as the tested beta, with `-p:ContextIndexReleaseVersion=X.Y.Z`; the build is reproducible except for the version ([RELEASING.md](RELEASING.md#what-a-promoted-release-contains)) |
| Everything else (local builds, CI, `docker build` from source) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` in `Directory.Build.props` plus the commit |

- The single source of truth is `Directory.Build.props` (`ContextIndexVersionPrefix`, the version the next release is planned as) and,
  for releases, the tag. Only the Release pipeline sets `ContextIndexReleaseVersion`; a local build of a tagged commit is still a
  development build. Development versions are SemVer prereleases (`0.9.0-dev+f75f9a4244c8` sorts before `0.9.0`), so they can never
  be mistaken for, or compared as, a release. Plugin host ranges treat development and prerelease hosts as their release line
  (`0.9.0-dev` and `0.9.0-beta.1` satisfy `host.minVersion "0.9.0"`, see
  [PLUGIN-SDK.md](PLUGIN-SDK.md#host-version-range-prerelease-and-development-hosts)).
- The commit comes from the .NET SDK's built-in Source Link support (`SourceRevisionId`, read from `.git`; no extra package). Builds
  without `.git` (the container build context excludes it) pass `-p:SourceRevisionId=<sha>`. Only the repository's own `.git`
  (next to `Directory.Build.props`) counts: a source ZIP extracted inside another Git repository (for example a home directory
  under version control) builds as `X.Y.Z-dev` without a commit instead of reporting the other repository's commit.
- The Release pipeline also passes `ContextIndexBuildTimestamp` (UTC, the commit time of the released commit, so rebuilds are reproducible) and
  `ContextIndexRepository` (`owner/name` from the GitHub context, used by the optional update check). Development builds show the
  assembly file time as build date, marked "(file time)".
- MSBuild rejects a `ContextIndexReleaseVersion` that is not `MAJOR.MINOR.PATCH[-PRERELEASE]` (`Directory.Build.targets`).
- Assembly binding identity: `AssemblyVersion` is `MAJOR.0.0.0` for the product assemblies. The plugin contract assemblies
  (`ContextIndex.Plugins.Sdk`, `ContextIndex.Core`) use the **plugin API version** instead (`ContextIndexPluginApiVersion`, see
  [PLUGIN-SDK.md](PLUGIN-SDK.md)), so plugins keep binding across product releases. `FileVersion` is `MAJOR.MINOR.PATCH.0`;
  `InformationalVersion` is the full SemVer with the commit.

At runtime `ContextIndex.Core.Versioning.ProductInfo.Current` exposes version, channel, commit, build time and repository.

| Surface | Shows |
|---|---|
| `contextindex --version` | the version only, e.g. `1.2.3` (scriptable) |
| `contextindex version` | version, channel, commit, build time, runtime and RID, plugin API version |
| `contextindex info` | JSON with `version`, `channel`, `commit` and the installation facts |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio and HTTP) | `serverInfo.version` |
| Web UI | *Administration → Updates* (all build facts), *Diagnostics*, the sidebar instance card |
| Container image | OCI labels `org.opencontainers.image.version` and `.revision` |

`tests/ContextIndex.UnitTests/Versioning` and `tests/ContextIndex.IntegrationTests/Versioning` (plus the MCP protocol tests) check that
all of these agree.

## Version plan

| Step | Tag | Version | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Now (development builds) | - | `0.9.0-dev+<commit>` | `0.9.0` |
| First public release (beta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (channel `prerelease`) | stays `0.9.0` |
| Further betas and release candidates | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | stays `0.9.0` |
| Stable 0.9 | `v0.9.0`, promoted from the proven beta/RC (same commit, rebuilt with the stable version) | `0.9.0` (channel `stable`) | raise to the next planned version afterwards (`0.9.1`, `0.10.0` or `1.0.0`) |
| First stable major | `v1.0.0`, promoted from `v1.0.0-rc.N` | `1.0.0` | `1.0.0` before its prereleases; `1.0.1`/`1.1.0` afterwards |

- The tag decides the release version; the prefix only names development builds. Keep the prefix equal to the `MAJOR.MINOR.PATCH`
  of the next tag (`0.9.0` for every `v0.9.0-*` prerelease and for `v0.9.0` itself) and raise it once that version is released.
- Prereleases (`v0.9.0-beta.1`) become GitHub prereleases with the image tag `0.9.0-beta.1` only; the container tags `0.9` and
  `latest` move only with a stable release, the promotion of a prerelease ([RELEASING.md](RELEASING.md#promoting-a-beta-to-stable)).
- While the major version is `0` (SemVer `0.y.z`) the product is a public beta: incompatible changes are still possible in a MINOR
  release (`0.10.0`) and are called out in the CHANGELOG; `1.0.0` starts the rules below. The plugin API version (`1`) is independent
  of the product version and keeps its own rules ([PLUGIN-SDK.md](PLUGIN-SDK.md)).
- `0.9.x` → `1.0.0` is a major upgrade for the update check (it warns administrators to read the release notes first).

## Release numbering

- **MAJOR**: incompatible changes of the HTTP API, MCP tools, configuration or the plugin API; changes that need manual migration.
- **MINOR**: new features; new schema migrations are allowed (they are applied with the [upgrade procedure](UPGRADING.md)).
- **PATCH**: fixes only. A patch release may contain a migration only when it fixes data or schema problems.
- Prereleases (`-alpha.N`, `-beta.N`, `-rc.N`) are published on the prerelease channel; the update check offers them only to installations
  that opted into that channel.
- After a release, raise `ContextIndexVersionPrefix` to the next planned version ([RELEASING.md](RELEASING.md)).

## Downgrades

Downgrades are not supported once a newer version has changed a database schema: every host refuses a database that contains migrations
or a knowledge schema version it does not know (see [UPGRADING.md](UPGRADING.md#rollback)). Roll back by restoring the backup taken
before the upgrade.
