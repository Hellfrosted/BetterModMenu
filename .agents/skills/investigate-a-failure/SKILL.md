---
name: investigate-a-failure
description: Use when a test, build, or runtime behaviour fails, is flaky, or produces wrong output, especially when the first idea is to raise a timeout or change a version.
---

# Investigate a failure

1. Capture the exact command, exit status, and full output before changing anything. For a generated test, record the reported case number and values.
2. Reproduce the failure once more to learn whether it is deterministic. If it is intermittent, record both outputs.
3. Trace the output back to the smallest source file that decides it; read that file and cite `path:line`. Do not guess from a symptom.
4. Write a minimal repro that fails for the same reason. Fix the source of the failure, not the assertion that noticed it.
5. Turn the repro into a regression test using the invariant style in [InvariantTests.cs](../../../BetterModMenu.Tests/InvariantTests.cs) when the rule generalizes.
6. Run `dotnet test BetterModMenu.Tests/BetterModMenu.Tests.csproj` and follow the verification receipts in [workflow.md](../../../docs/agents/workflow.md#verification-receipts) in the report.

Completion: the original command passes, a regression test fails on the old behaviour and passes on the new one, and the report names the source line that was wrong.
