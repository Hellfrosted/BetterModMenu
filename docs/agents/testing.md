# Testing

## Framework

- MSTest in `BetterModMenu.Tests/`.
- Tests cover pure rules, manifest scanning, persistence normalization,
  and path behavior. Keep them independent of the Slay the Spire 2 and
  Godot runtimes: the test project links source files directly instead
  of referencing the game.

## When to add tests

- Changes to group/profile rules, manifest parsing, save-data
  normalization, or path safety.
- UI patch changes that are hard to automate: extract pure logic into a
  testable helper when that is a small, natural fit.

## Invariants over examples

For saved ordering, groups, and profile state, state the invariant and
generate bounded inputs instead of relying on one example: a fixed seed,
a bounded case loop, and a failure message naming the case and the
offending values. Follow
[InvariantTests.cs](../../BetterModMenu.Tests/InvariantTests.cs) and the
`test-behaviour` playbook in `.agents/skills/`.

## Running

```bash
dotnet test BetterModMenu.Tests/BetterModMenu.Tests.csproj
```

Use the solution-level `dotnet test BetterModMenu.sln` when changes
cross project boundaries. If tests cannot run, report the command
attempted and the exact blocking error (see
[workflow.md](workflow.md#verification-receipts)).
