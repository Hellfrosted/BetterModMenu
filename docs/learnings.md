# Learning log

Append-only notes written by the `learn` playbook during real work.
Each entry states a concept, cites the source that supports it
(`path:line`), and is grouped under its date. Add new entries at the
top; do not rewrite old ones — supersede them with a dated correction.

## 2026-11-24

- **Saved order is a rank map, not a sorted list.** `ModdingScreenGroupLayoutBuilder` sorts rows by their `modOrder` rank, uses the original row position as a tiebreaker, then buckets the result by assigned group ([ModdingScreenGroupLayoutBuilder.cs](../Patches/ModdingScreenGroupLayoutBuilder.cs#L29)).
- **A move is bounded by group, not by index.** `ModOrderRules.TryBuildMove` scans outward from the mod's position in the flat list until it finds another row in the same group; reaching a group boundary refuses the move ([ModOrderRules.cs](../Patches/ModOrderRules.cs#L27)).
