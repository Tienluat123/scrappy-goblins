---
name: technical-documentation
description: Write, review, or refactor project Markdown for developers, preserving current requirements and their authoritative sources. Use for specifications, technical contracts, asset plans, and verification records; not implementation work.
---

# Technical Documentation

Write for project members. Describe the current system, required behavior, or production need directly. Follow [docs/AGENTS.md](../../../docs/AGENTS.md) for repository language, formatting, and scope conventions.

## Establish the facts

- Read the relevant approved decisions and current documents before editing. Later explicit decisions supersede older proposals; an older review may reference an obsolete document version.
- Preserve approved, prototype-baseline, Provisional, and TBD distinctions. Put unresolved behavior at its relevant definition, with a link to any concrete proposal; do not promote a proposal while cleaning prose.
- Preserve validation, authority, state ownership, units, failure behavior, ordering, retries, and edge cases that change behavior. Never remove information solely to meet a line count.
- Inspect existing code/configuration only when needed to verify a claim. Documentation, implemented behavior, and observed test results are different evidence.

## Keep one authoritative definition

| Content | Authoritative location |
| --- | --- |
| Gameplay behavior | Gameplay rules |
| Configuration, roster and numerical values | Game data and balance |
| Organization and responsibilities | Architecture and module responsibilities |
| Interfaces, data ownership and communication | Shared models and technical contracts |
| Production requirements, standards and source traceability | Asset list and register |
| Implementation tasks, owners and schedule | GitHub Issues, when updating them is authorized |
| Change history | Git history and PRs |
| Dated observations and test evidence | Verification records |

Define each requirement once and reference it elsewhere. Move misplaced requirements into an existing suitable document, retaining meaningful details and repairing references. If there is no suitable destination, report the issue before adding documentation outside the authorized scope. Do not silently reconcile conflicting gameplay or contract decisions.

## Write for use

- Prefer short connected paragraphs and compact tables. Use headings to separate subjects, not to narrate the authoring workflow. Include a diagram only when it improves understanding.
- Explain unfamiliar concepts only as much as needed for this project. Avoid textbook introductions, repeated examples, repeated summaries, and duplicate rule/edge-case tables.
- Describe current designs without narrating superseded alternatives. Preserve history when it is the purpose of an ADR, review record, or dated verification evidence.
- Keep relevant behavior constraints, including negative rules such as no automatic healing or no double resource consumption.
- Exclude assistant work summaries, execution logs, prompt instructions, unmodified-file reports, repeated implementation disclaimers, and source footers that merely describe the editing session. Report these in the assistant response, not project documents.
- Keep one meaningful document status/version when needed. Do not repeat that a draft has not been coded in every section.

## Review before completing

Check duplication, obsolete history, filler, cross-references, misplaced content, and unapproved design changes. Verify linked paths/anchors and Markdown formatting using docs/.markdownlint.json; inspect rendered diagrams when changed. Preserve dated evidence rather than converting an old observation into a claim about the current build.

Report modified files, material unresolved contradictions, and relevant checks in the response. For a cleanup request, include before/after line counts there; do not append the cleanup report to the documents. Do not change code, Unity assets/settings, GitHub Issues, commits, or publication outside the user's authorized scope.
