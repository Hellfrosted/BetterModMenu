---
name: learn
description: Explain a BetterModMenu concept during real work at the depth you choose, with source citations, and keep the explanation in the local learning log.
disable-model-invocation: true
---

# Learn during real work

Invoked by name, optionally with a topic and a depth (sketch, walkthrough, or deep dive). Ask for the topic only if the current work gives no obvious one.

1. Read the source that decides the concept; cite `path:line` for each claim. Prefer current files over memory or external summaries.
2. Explain only as much as the requested depth needs. A sketch names the idea and one source; a walkthrough follows the data through the code; a deep dive includes the edge cases and the tests that pin them.
3. Stop for a question whenever the next layer depends on a choice the learner has not made.
4. Append a short entry to [docs/learnings.md](../../../docs/learnings.md): the concept, the source path and line, and the date. Do not duplicate what the source already states.
5. Hand the explanation back to the work: point at the decision the learner now has to make.

Completion: the learner can state the concept without reopening the doc, the log has the new entry, and the current task is still moving.
