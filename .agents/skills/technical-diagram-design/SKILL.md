---
name: technical-diagram-design
description: Create, revise, or review Mermaid and SVG engineering diagrams for documents under this repository's docs/ directory. Use for system boundaries, dependencies, sequences, state machines, and workflows; not game art or UI assets.
---

# Technical Diagram Design

For diagrams under `docs/`, follow
[`docs/AGENTS.md`](../../../docs/AGENTS.md) and the technical decisions in the
document being illustrated. Use English labels and established project terminology.

## Choose the representation

- Use a table when the reader needs a list, mapping, or comparison.
- Use Mermaid for editable sequences, states, dependencies, and straightforward
  flows. It also suits a small architecture overview when layout remains clear.
- Use custom SVG for an important architecture view when precise placement or
  typography materially improves readability. Avoid maintaining duplicate diagram
  sources unless the generation path is clear.

## Design the view

- Communicate one question per diagram. Aim for roughly 3–8 primary components;
  split a dense view rather than forcing a module inventory into one image.
- Group components by meaningful boundaries. Distinguish runtime communication,
  logical organization, and code dependencies; do not imply one from another.
- Try horizontal architecture layouts and vertical process flows, then choose what
  fits a normal document width. Keep peer boxes, spacing and alignment consistent.
- Use short labels, usually one or two lines. Put explanations in nearby prose.
- Make arrow directions and relationship types unambiguous. Label only what needs
  explanation; mark proposed integrations visibly. Minimize crossings and long detours.
- Start with a neutral palette and one or two accents. Add a category color only
  when it helps distinguish groups; do not encode meaning through color alone.
- Keep text and connectors readable in light and dark document themes. Avoid
  decorative icons, gradients, shadows, and unnecessary borders.

## Mermaid and SVG details

- Put Mermaid in a `mermaid` code fence using GitHub-supported syntax. Use
  `<br/>` for deliberate flowchart label breaks rather than literal `\n` text.
- Save SVGs only when needed in `docs/assets/diagrams/`, with descriptive names
  and relative Markdown image links including meaningful alt text.
- SVGs need a responsive `viewBox`, consistent typography/strokes, balanced
  padding, and legible text at normal width. Use a deliberate background and text
  palette; keep labels inside bounds. Keep SVG self-contained, without scripts,
  external resources, or `foreignObject` for GitHub image compatibility.

## Inspect the result

Render locally and visually inspect the actual output when tooling is available:
check technical meaning, clipping, overlap, routing, spacing, and normal-width
legibility. Check light/dark surroundings where possible. Syntax validity alone
does not establish visual quality; state clearly when rendering was unavailable.

For private project content, prefer local rendering; do not upload diagrams to a
public rendering service as a shortcut. Do not install project dependencies or
add a build pipeline solely for a simple diagram without a concrete need.
