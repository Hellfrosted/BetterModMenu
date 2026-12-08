---
name: build-install-validate
description: Use when the user explicitly asks to build the mod, install the current build into Slay the Spire 2, or check a build is ready for manual testing. Never use for routine test-only validation.
---

# Build, install locally, validate

Routine validation is only `dotnet test BetterModMenu.Tests/BetterModMenu.Tests.csproj`. This playbook runs on an explicit build or install request.

1. Confirm the request includes a build or install. Packaging and Steam Workshop upload are separate explicit operations and are never inferred from this one.
2. Build with the local game assembly:

   ```powershell
   dotnet build BetterModMenu.csproj -p:Sts2DllPath="D:\Program Files\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64\sts2.dll"
   ```

   If the build fails, report the command and error; stop here.
3. Copy the build output DLL (the path printed by MSBuild as `BetterModMenu -> ...`, normally `.godot/mono/temp/bin/Debug/BetterModMenu.dll`) and the project-root `BetterModMenu.json` into `D:\Program Files\Steam\steamapps\common\Slay the Spire 2\mods`, keeping the filenames.
4. Verify the install: compare source and destination file sizes and hashes for both files, and report the absolute destination paths. A copy that cannot be verified is not installed.
5. Run the default validation command and report the passed/failed counts.

Completion: both files exist in the game's mods folder with bytes matching the fresh build, tests pass, and the report quotes the build and test commands with their numbers. No upload has been performed.
