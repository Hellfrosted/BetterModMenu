# Code conventions

## C#

- Nullable reference types are enabled; respect existing annotations.
- Prefer concise, simple C# that follows the surrounding file's style.
- Keep game-facing behavior in patch/session classes; reusable pure
  logic goes in `Data/` or rule/helper classes (this split is what makes
  the logic testable without the game — see [testing.md](testing.md)).
- Prefer named constants for shared UI text, group names, and
  behavioral constants.

## Project structure

- `Data/` — profile state, manifest scanning, persistence, portable-mode
  path logic, and other pure services.
- `Patches/` — Harmony patches and Godot mod-screen integration.
- `Localization/` — embedded locale JSON resources.
- `BetterModMenu.Tests/` — MSTest coverage for pure rules and file/path
  behavior; links `Data/`/`Patches/` sources, no game reference.

## Dependencies

- Do not add dependencies without asking first.
- Prefer .NET and Godot APIs already available in the project.
- Direct package versions are pinned exactly in
  `BetterModMenu.csproj` (see [BUILDING.md](../../BUILDING.md)).
