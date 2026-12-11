# Unreleased: Single-source product version from Directory.Build.props (WI-138)

First tagged in `v2.0.0-beta.20`; 2.0.0-rc.1 builds on it. It replaces the WI-136 sync approach.

## What changed

- `Directory.Build.props` `<Version>` is now the only product version anyone writes. The desktop app's `package.json`
  and `package-lock.json` no longer carry a version, so there is nothing to sync and nothing to drift.
- `src/DevCraft.UI/scripts/product-version.mjs` is the one Node reader of props. Every npm `serve`, `build`, `watch`,
  `test`, `start` and `dist*` script regenerates the git-ignored `src/app/version.generated.ts` from it, so the sidebar
  shows the props version.
- `src/DevCraft.UI/electron-builder.config.mjs` extends `electron-builder.yml` and sets the app version from props when
  electron-builder loads it. The macOS DMG, Windows NSIS and Linux DEB names, their metadata and the packaged
  `package.json` all carry the props version; electron-builder makes the NSIS numeric and DEB `~` forms itself.
- The installers (`install.sh`, `install.ps1`) now pick the newest published release that has an archive for the
  platform, instead of failing when the newest release was published without its archives (as `v2.0.0-beta.18` was,
  after its release build failed on the old drift tests).
- The release workflow reads the tag version with `product-version.mjs --print` instead of a `sed` one-liner. Its
  release-safety rules (tag must match props, publish only from `master` or a matching tag, skip an existing tag,
  read-only default permissions, one release at a time) are unchanged.
- Removed: `sync-version.mjs` and its tests, the `version:sync` and `version:check` npm scripts, the CI drift check and
  sync steps, and every test that asserted the current product version or compared two version declarations
  (`CurrentVersionTests`, `ProductVersionFile`/`ProductVersionFileTests`, `ApiTests.Health_ReportsProductVersion`, the
  two workflow sync/check tests). A props-only bump can no longer fail a test or a CI check.
- The CLI, the service health endpoint, the bundled library import and DevCraft Manager registration/heartbeat are
  unchanged: they already read the assembly informational version, which MSBuild takes from props.

## Bumping the version (one step)

1. Edit `<Version>` in `Directory.Build.props` (`X.Y.Z` or `X.Y.Z-prerelease`). Nothing else holds the product version: the desktop app's version module, its packaging metadata, the installer names and the release tag are all derived from it at build time.
2. Add the release notes as `docs/release-notes/<version>.md`.
3. Commit, open a pull request and merge it to `master`.

## Version-source inventory

| Source or consumer | Path | Kind | Disposition |
|---|---|---|---|
| Product version | `Directory.Build.props:4` | Authored source | Keep (the only authored version) |
| npm manifest version | `src/DevCraft.UI/package.json` | Derived copy | Removed |
| Lockfile root version | `src/DevCraft.UI/package-lock.json` (root `version`) | Derived copy | Removed |
| Lockfile `packages[""]` version | `src/DevCraft.UI/package-lock.json` | Derived copy | Removed |
| Shared reader | `src/DevCraft.UI/scripts/product-version.mjs` (+ `product-version.test.mjs`) | Reader and generator, holds no version | New |
| Generated module | `src/DevCraft.UI/src/app/version.generated.ts` | Generated, git-ignored | Generate |
| Angular version module | `src/DevCraft.UI/src/app/version.ts` | Consumer | Rewritten (re-exports the generated constant) |
| Sidebar footer | `src/DevCraft.UI/src/app/app.ts:57`, `app.html` | Consumer | Keep |
| Footer spec | `src/DevCraft.UI/src/app/app.spec.ts` | Test | Rewritten (wiring check, any value) |
| Sync script and tests | `src/DevCraft.UI/scripts/sync-version.mjs`, `sync-version.test.mjs` | Sync machinery | Removed |
| npm scripts | `src/DevCraft.UI/package.json` scripts | Entrypoints | Rewritten (`generate:version`; `serve`, `build`, `watch`, `test`, `start` and `dist*` call the generator inline, not via `pre` hooks, so `ignore-scripts=true` cannot skip it; `dist*` use the builder config) |
| Builder metadata | `src/DevCraft.UI/electron-builder.yml` (`${version}` in `artifactName`, `dmg.title`, `nsis.artifactName`, `deb.artifactName`) | Consumer | Keep (unchanged) |
| Builder config | `src/DevCraft.UI/electron-builder.config.mjs` | Tracked, computes the version at load time | New (holds no version) |
| CI drift check | `.github/workflows/ci.yml` `desktop-app` `npm run version:check` | Drift gate | Removed |
| CI sync step | `.github/workflows/ci.yml` `desktop-installers` `npm run version:sync` | Sync machinery | Removed |
| Release version read | `.github/workflows/release.yml` `version` job (`sed`) | Second reader | Rewritten (`product-version.mjs --print`) |
| Release sync step | `.github/workflows/release.yml` `desktop` `npm run version:sync` | Sync machinery | Removed |
| Release tag and artifact names | `release.yml` `tag="v$version"`, installer names | Derived | Keep |
| CLI version | `src/DevCraft.Cli/DevCraftCurrentVersionProvider.cs` (used by `CliLogoRenderer`, `StartupFlow`, `DevCraftInstaller`) | Assembly-derived | Keep (no change) |
| Health version | `src/DevCraft.Service/Program.cs:135` (`/api/health`) | Assembly-derived | Keep (no change) |
| Bundled library import | `src/DevCraft.Service/Watchers.cs:152` | Assembly-derived | Keep (no change) |
| Manager client info (registration, heartbeat) | `src/DevCraft.Service/ManagerSyncServiceCollectionExtensions.cs:51` | Assembly-derived | Keep (no change) |
| Product-equality suite | `tests/DevCraft.Cli.Tests/Versioning/CurrentVersionTests.cs` | Test | Removed |
| Health version test | `tests/DevCraft.Service.Tests/ApiTests.cs` `Health_ReportsProductVersion`, csproj compile link | Test | Removed |
| Logo tests | `tests/DevCraft.Cli.Tests/CliLogoRendererTests.cs` | Test (read props) | Rewritten (assembly provider, layout only) |
| README tests | `tests/DevCraft.Cli.Tests/Versioning/ReadmeVersionTests.cs` | Test | `ReadmeBumpStepNamesOnlyProps` rewritten in place; the rest kept |
| Workflow tests | `tests/DevCraft.Cli.Tests/Versioning/ReleaseWorkflowTests.cs` | Test | Sync/check tests removed; `WorkflowsHardcodeNoReleaseTag` replaces the literal test; safety tests kept |
| Props reader (C#) | `tests/DevCraft.Cli.Tests/Versioning/ProductVersionFile.cs`, `ProductVersionFileTests.cs` | Test helper | Removed |
| Workflow helpers | `tests/DevCraft.Cli.Tests/Versioning/WorkflowFile.cs`, `WorkflowStep.cs` | Test helper | Keep (root lookup through `Beta13/RepoFiles`) |
| Root README | `README.md` "Release" | Docs | Rewritten |
| UI README | `src/DevCraft.UI/README.md` "Version" | Docs | New section |
| Agent guidance | `AGENT.md` "Bumping the product version" | Docs | New section |
| DevCraft format marker | `.devcraft/version` | Not the product version | Excluded |
| Installers | `install.sh`, `install.ps1` | Resolve release tags at run time | Excluded from the version (they skip releases without the platform archive) |
| Agent worktrees | `.claude/worktrees/**` | Untracked copies | Excluded |
| Historical release notes | `docs/release-notes/*.md` | History | Excluded |
| README placeholders | `<version>` in README | Placeholder | Excluded |
| Historical references | `.devcraft/AGENT.md`, `MANAGER-SETUP.md` (minimum version, rollback example), `docs/terminals.md`, schema-history comments in `src/DevCraft.Core` | History, minimum-version notes | Excluded (not the current version) |
| Test fixture versions | `ServiceControlScreenTests.cs`, `ManagerHeartbeatTests.cs`, `ManagerSyncApiContractTests.cs`, `ManagerSyncCycleHarness.cs`, `ShippedProfileDocsTests.cs`, Beta13 doc tests | Fixed fixtures and historical files | Excluded (never read props; survive any bump) |

No csproj, props or targets file overrides `Version`, `AssemblyVersion`, `FileVersion` or `InformationalVersion`.
