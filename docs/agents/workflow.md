# Workflow

How to work in this repository. For build/test/publish commands, see
[BUILDING.md](../../BUILDING.md) and [testing.md](testing.md).

## Scope

- Keep project workflow in the closest `AGENTS.md`. This file holds the
  shared agent rules; workstation runbooks stay outside the repo.
- Preserve user changes. Do not revert, overwrite, rename, or reorganize
  unrelated work unless explicitly asked.
- Keep changes small, cohesive, aligned with local patterns, and no
  broader than the task requires.

## Before editing

- Identify the goal, constraints, done criteria, and verification path
  before non-trivial changes.
- Inspect relevant local guidance plus `README.md`, project files, and
  task runners when useful.
- For vague requests, ask one concise clarifying question only when a
  reasonable default would be risky. When a design is under-specified,
  surface the key decision, recommend a default, and ask for
  confirmation before committing to the direction.

## During work

- Prefer existing helpers, framework APIs, parsers, and conventions
  before adding new abstractions. Add an abstraction only when it
  removes real duplication or complexity.
- Clean up temporary artifacts unless they remain useful records.
- If asked to do too much work at once, stop and say so clearly.

## Git

- Check `git status --short` before non-trivial edits and again before
  commit or push.
- Do not include unrelated changes in commits.
- Do not force-push or run destructive git commands unless explicitly
  requested.

## Verification receipts

A claim about the code needs a receipt: the command that was run and
what it produced.

- Run the smallest command that proves the change and quote it verbatim
  in the report.
- Give the number the command reported: passed/failed counts, file
  sizes, or line numbers.
- Cite source as `path:line` so any claim can be checked in one click.
- If a command is blocked, name the command and the exact blocking
  error. "Should work" is not a receipt.
- When the `learn` playbook is in use, keep its notes in
  [learnings.md](../learnings.md); each note names the source behind it.
