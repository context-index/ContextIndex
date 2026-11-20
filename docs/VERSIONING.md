# Versioning

ContextIndex follows [Semantic Versioning 2.0.0](https://semver.org). One version describes the whole product: every assembly, the
web UI, the HTTP API, both MCP transports, the CLI, the plugin SDK package and the container image of a build carry the same version.

## Where the version comes from

| Build | Version | Channel | How |
|---|---|---|---|
| Release from an approved tag `vX.Y.Z` | `X.Y.Z` | `stable` | the release workflow validates the tag and passes `-p:ContextIndexReleaseVersion=X.Y.Z` |
| Release from an approved tag `vX.Y.Z-rc.N` (any SemVer prerelease) | `X.Y.Z-rc.N` | `prerelease` | same |
| Everything else (local builds, CI, `docker build` from source) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` in `Directory.Build.props` plus the commit |

- The single source of truth is `Directory.Build.props` (`ContextIndexVersionPrefix`, the version the next release is planned as) and,
  for releases, the tag. Only the release workflow sets `ContextIndexReleaseVersion`; a local build of a tagged commit is still a
  development build. Development versions are SemVer prereleases (`1.0.0-dev+f75f9a4244c8` sorts before `1.0.0`), so they can never
  be mistaken for, or compared as, a release.
- The commit comes from the .NET SDK's built-in Source Link support (`SourceRevisionId`, read from `.git`; no extra package). Builds
  without `.git` (the container build context excludes it) pass `-p:SourceRevisionId=<sha>`. Only the repository's own `.git`
  (next to `Directory.Build.props`) counts: a source ZIP extracted inside another Git repository (for example a home directory
  under version control) builds as `X.Y.Z-dev` without a commit instead of reporting the other repository's commit.
- The release workflow also passes `ContextIndexBuildTimestamp` (UTC, the commit time of the tag, so rebuilds are reproducible) and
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
