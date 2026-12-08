# Release and packaging

Rules for the mod manifest and release artifacts. Commands and pipeline
mechanics live in [BUILDING.md](../../BUILDING.md); this file is the
short policy summary agents should check before touching release files.

## Mod manifest

- Keep `BetterModMenu.json` aligned with release changes. Its `version`
  is the single source of truth: assembly versions and the zip name are
  derived from it, and the release tag must match it.
- Preserve the mod id `BetterModMenu` unless explicitly asked to change it.
- `affects_gameplay` stays `false` unless the mod starts changing
  gameplay behavior.
- `min_game_version` and the pinned `Book.StS2.RefLib` version in
  `BetterModMenu.csproj` move together when the targeted game version
  changes.

## Packaging rules

- The shipped artifact is exactly `BetterModMenu.dll` +
  `BetterModMenu.json`. Nothing else belongs in the zip or the Workshop
  `content` folder (the upload target enforces this).
- Default release artifacts are local-only (no cloud features).
  Cloud-capable builds are opt-in, use the `_cloud` suffix, stay manual,
  and are never produced by CI.
- Do not update generated artifacts unless asked for a release or
  packaging task.
- Nexus descriptions stay short: an automated upload line, the GitHub
  release URL, and a `Tested on <game version>` placeholder. The
  player-facing changelog lives on the Nexus changelog tab.

## Distribution

- GitHub Releases are the canonical channel (checksums + attestation
  live there); Nexus mirrors them via
  `.github/workflows/publish-nexus-release.yml`.
- Steam Workshop uploads are approval-gated (`steam-publish`
  environment). Steam secrets are environment secrets, never repo-level
  secrets, and never appear in repo files or markdown.
- Release builds always use the reference assemblies; local builds
  against the real `sts2.dll` produce different bytes by design (see
  [BUILDING.md](../../BUILDING.md)).
