---
name: test-behaviour
description: Use when adding or reviewing tests for saved ordering, groups, profiles, or other pure rules, or when asked for invariant, property-style, or generated-input tests.
---

# Test behaviour with invariants

State the rule that must hold for every input, then generate bounded inputs to attack it. One example that passes is weaker than one invariant that survives a hundred generated cases.

1. Name the invariant before writing code: what must stay true (every mod appears once, order survives a reload, normalization is idempotent, a move preserves relative order).
2. Prefer a pure rule in `Data/` or `Patches/` that can be tested without Godot or Slay the Spire 2. Use MSTest in `BetterModMenu.Tests/`; do not add a testing package without asking first.
3. Follow [InvariantTests.cs](../../../BetterModMenu.Tests/InvariantTests.cs): a fixed seed, a bounded case loop, and a failure message with the case number and the offending values.
4. Vary the generator when an invariant passes: empty and single-item cases, duplicates, whitespace, stale ids, opposite directions. Keep the runtime under a few seconds.
5. Run `dotnet test BetterModMenu.Tests/BetterModMenu.Tests.csproj` and report the passed/failed counts.

Completion: each claimed invariant has a generated test that reports its failing case, the suite passes, and no new dependency was added.
