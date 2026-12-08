# BetterModMenu Agent Guide

BetterModMenu is a C# Godot/.NET mod that extends the Slay the Spire 2 mod screen with profiles, custom groups, and saved ordering.

## Essentials

- Default validation: `dotnet test BetterModMenu.Tests/BetterModMenu.Tests.csproj`.
- Build only when explicitly asked. There is no standalone typecheck command.
- Packaging and Steam Workshop upload are separate, explicit operations — never infer permission to publish from a build request. See [BUILDING.md](BUILDING.md).
- After every patch, copy the built `BetterModMenu.dll` and matching `BetterModMenu.json` into the local game's `mods` directory so the change is ready for human testing. Local installation only; do not upload to Steam Workshop unless explicitly requested.
- Before reporting a result, follow the verification receipts in [docs/agents/workflow.md](docs/agents/workflow.md#verification-receipts).

## Documentation map

| Need | Read |
|---|---|
| Player-facing usage | [README.md](README.md) |
| Build, package, release, publish | [BUILDING.md](BUILDING.md) |
| How to work in this repo | [docs/agents/workflow.md](docs/agents/workflow.md) |
| Tests | [docs/agents/testing.md](docs/agents/testing.md) |
| Code conventions | [docs/agents/code-conventions.md](docs/agents/code-conventions.md) |
| Manifest / packaging rules | [docs/agents/release-packaging.md](docs/agents/release-packaging.md) |
| Concepts learned during work | [docs/learnings.md](docs/learnings.md) |

Task-scoped playbooks live in [.agents/skills](.agents/skills) (`build-install-validate`, `test-behaviour`, `investigate-a-failure`, `learn`), invoked by name.

## Local release paths

This workstation only:

- STS2 assembly: `D:\Program Files\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64\sts2.dll`
- ModUploader executable: `E:\dev\STS2 mod\ModUploader-win-x64\ModUploader.exe`
- Better Mod Menu Workshop workspace: `E:\dev\STS2 mod\ModUploader-win-x64\workshop\BetterModMenu`
- Workshop item ID: `3748029698` (stored in `mod_id.txt`)
- Game mods folder: `D:\Program Files\Steam\steamapps\common\Slay the Spire 2\mods`
