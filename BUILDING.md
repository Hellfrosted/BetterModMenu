# Building Better Mod Menu

Everything needed to build, package, release, and publish this mod:
local development, portable/CI builds, reproducible releases, and the
Steam Workshop pipeline. Player-facing documentation lives in
[README.md](README.md); agent working rules live in
[AGENTS.md](AGENTS.md) and [docs/agents/](docs/agents/).

Thanks to [Downfall](https://github.com/lamali292/Downfall) and [IntoTheSpireverse](https://github.com/Shadowfall-Team/IntoTheSpireverse) for the CI/Steam Workshop release flow this project's pipeline is based on, and to MegaCrit for making a great game.

## Prerequisites

- .NET SDK **exactly** as pinned in `global.json` (`rollForward: disable`).
  CI installs it via `actions/setup-dotnet` with `global-json-file`.
- Python 3 (`python` on Windows, `python3` elsewhere) — used by
  `scripts/make_zip.py` to write the deterministic release zip when
  packaging with `-p:PackageModOnBuild=true`.
- For local builds against the game: a Slay the Spire 2 install
  (path to `sts2.dll`).

## Local development (against the game)

```powershell
dotnet build BetterModMenu.csproj -p:Sts2DllPath="C:\path\to\sts2.dll"
```

`STS2_DLL_PATH` is honoured when set in the environment. The Godot editor
builds the `Debug` configuration; ship `Release` builds as mods.

To try a build in-game, copy `BetterModMenu.dll` and `BetterModMenu.json`
into the game's `mods` directory and launch. Uploading anywhere is always
a separate, explicit step.

## Portable / CI builds (reference assemblies)

When `Sts2DllPath` is not set (or points at a missing file), the project
automatically compiles against the published
[Book.StS2.RefLib](https://www.nuget.org/packages/Book.StS2.RefLib)
reference assemblies instead of `sts2.dll`. The package version is pinned
exactly (`[0.107.1]`, via `Sts2RefLibVersion` in `BetterModMenu.csproj`,
matching `min_game_version` in `BetterModMenu.json`), as are the other
direct dependencies (`Lib.Harmony [2.3.3]`, `Godot.NET.Sdk/4.5.1`).

Exact bracket pins are used instead of a lockfile because the
package/reference graph legitimately differs between local
real-`sts2.dll` builds and CI reference builds.

> A reference-assembly build is **not** byte-identical to a build against
> the real `sts2.dll` (the stripped GodotSharp/Harmony reference
> assemblies change some generated code). Release builds always use the
> reference assemblies so anyone can reproduce them without owning the
> game. Keep smoke-testing the real-`sts2.dll` build locally before
> release. When game versions move, bump `Sts2RefLibVersion` (and
> `min_game_version`) to the matching reference-package version.

## Packaging

```powershell
dotnet build BetterModMenu.csproj -p:Sts2DllPath="C:\path\to\sts2.dll" -p:PackageModOnBuild=true
```

- Writes `artifacts/BetterModMenu_v<version>.zip` containing exactly
  `BetterModMenu.dll` and `BetterModMenu.json`. The version comes from
  `BetterModMenu.json`; the zip is deterministic (sorted entries, fixed
  2020 timestamps — see `scripts/make_zip.py`).
- Cloud-capable builds are opt-in and produce a separate archive:

  ```powershell
  dotnet build BetterModMenu.csproj -p:PackageModOnBuild=true -p:IncludeCloudFeatures=true
  ```

  Cloud archives (`*_cloud.zip`) are manual/local only; CI never builds
  them, and the default release artifact must remain local-only.

## Reproducing a release build

From a clean checkout of the release tag:

```bash
dotnet restore BetterModMenu.csproj
dotnet build BetterModMenu.csproj -c Release --no-restore -p:PackageModOnBuild=true
sha256sum artifacts/BetterModMenu_v*.zip   # compare against the release SHA256SUMS
```

Release builds are deterministic: `PathMap` remaps checkout paths,
`InformationalVersion` carries no git suffix, zip entry order/timestamps
are fixed, and the double-build check in CI
(`.github/scripts/verify-reproducible.sh`) fails the pipeline if the DLL
or zip differ between two builds at different paths. Release assets also
carry a GitHub build-provenance attestation:

```bash
gh attestation verify <downloaded-zip> --repo Hellfrosted/BetterModMenu
```

## Release pipeline (CI)

`.github/workflows/`:

1. **`build.yml`** — on pull requests and pushes to `main`: builds against
   the reference assemblies and runs the reproducibility double-build check.
2. **`release.yml`** — on a `vX.Y.Z` tag (must match `BetterModMenu.json`;
   or manual dispatch with an existing tag): double-build check →
   deterministic zip → `SHA256SUMS` → provenance attestation → GitHub
   Release.
3. **`publish-nexus-release.yml`** — mirrors the GitHub release zip to
   Nexus Mods (excluding `*_cloud.zip`). Triggered via `workflow_run`
   because `GITHUB_TOKEN`-created releases don't fire `release:` events.
4. **`steam-workshop.yml`** — uploads the verified release zip to Steam
   Workshop (approval-gated; setup below).

## Steam Workshop upload

### Automated (GitHub Actions)

The `steam-workshop.yml` workflow uploads with
[`m00nl1ght-dev/steam-workshop-deploy`](https://github.com/m00nl1ght-dev/steam-workshop-deploy)
(Valve SteamCMD) using a cached SteamCMD session. One-time setup:

1. On your own machine, install SteamCMD and log in once
   (`steamcmd +login <username>`), approving Steam Guard if prompted.
2. Confirm a password-less `steamcmd +login <username> +quit` succeeds.
3. In GitHub: create a **`steam-publish` environment** and add **required
   reviewers** so every upload needs explicit approval.
4. Add **environment secrets** (never repository secrets — moving them
   silently removes the approval gate):
   - `STEAM_USERNAME` — the account that owns workshop item `3748029698`
   - `STEAM_CONFIG_VDF` — the **raw contents** of SteamCMD's
     `config/config.vdf` (not base64)
5. When Steam expires the cached session, repeat the local login and
   replace the `STEAM_CONFIG_VDF` secret.

The workflow downloads the GitHub release zip, verifies it against
`SHA256SUMS` and the manifest, then uploads content + change note. It can
be re-run by hand (`workflow_dispatch` with a tag) to retry a failed
upload. Metadata-only changes (title, description, preview image, tags)
still go through the local ModUploader flow below.

### Manual (local ModUploader)

For a direct local upload from PowerShell (explicit operation; Steam
authentication required — the uploader uses your logged-in Steam client):

```powershell
dotnet build BetterModMenu.csproj -t:UploadSteamWorkshop `
  -p:Sts2DllPath="<path-to-sts2.dll>" `
  -p:ModUploaderRoot="<ModUploaderRoot>" `
  -p:ModUploaderWorkshopDir="<ModUploaderRoot>\workshop\BetterModMenu"
```

- `UploadSteamWorkshop` is explicit-only; ordinary builds never upload.
- By default it looks for the uploader beside this repo
  (`..\ModUploader-win-x64\ModUploader.exe`) and workspace
  (`..\ModUploader-win-x64\workshop\BetterModMenu`); override with
  `ModUploaderRoot` / `ModUploaderWorkshopDir` (or the
  `MOD_UPLOADER_ROOT` / `MOD_UPLOADER_WORKSHOP_DIR` environment variables).
  `ModUploaderWorkshopDir` must point at the workspace root containing
  `workshop.json`, not its `content` folder.
- The upload fails if `content` contains anything besides
  `BetterModMenu.dll` and `BetterModMenu.json`, so stale files are never
  published by accident.
- To only refresh the workspace content without uploading, pass
  `-p:ModUploaderWorkshopDir=...` to a normal build.
- Use the Windows `dotnet` from PowerShell/Windows Terminal; WSL path
  handoff to `ModUploader.exe` is not verified.

Local paths for this workstation (game install, ModUploader location,
workshop item ID) are listed in [AGENTS.md](AGENTS.md#local-release-paths).
