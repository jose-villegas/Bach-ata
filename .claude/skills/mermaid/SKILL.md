---
name: mermaid
description: Author and validate Mermaid diagrams in this repo. Load before writing or editing any ```mermaid block — design docs, READMEs, agent outputs. Carries the traps that have actually broken diagrams here and the mermaid-cli validation command that must pass before you commit.
---

# Mermaid in Bach-ata

Docs here are **visual first**: diagram, then a table or one-line caption. Diagrams live in
`Docs/*.md` and `README.md`. They render on GitHub,
which fails silently, showing a parse error where the picture should be.
**The validator below is the only gate.**

---

## Validate — this is not optional

```bash
node Tools/validate-mermaid.mjs                 # Docs/, Assets/, README.md, CLAUDE.md, agents
node Tools/validate-mermaid.mjs Docs/DESIGN.md  # one file or dir
node Tools/validate-mermaid.mjs --verbose       # also list passes
```

Reports `file:line` per failure and exits non-zero. Run it after **any** diagram edit and paste
the result rather than asserting the diagram is fine. Requires `@mermaid-js/mermaid-cli`
(`npm install -g @mermaid-js/mermaid-cli`).

---

## The traps that actually bite

Every one of these has broken a real diagram. They all *look* fine in the source.

### 1. Semicolons terminate statements — never put one in a label

`;` is a statement separator in every diagram type. A semicolon inside message text ends
the statement and the parser chokes on the remainder.

```
%% BROKEN — "Expecting SOLID_ARROW..., got NEWLINE"
Svc->>Lvl: Absorb into Run; Reset(); resume clock
```
```
%% CORRECT
Svc->>Lvl: absorb into Run, reset, resume clock
```

### 2. A composite state cannot also carry a `:` description

`state X : description` declares a **simple** state; reopening `X` as a composite is
illegal — `Expecting 'AS', got 'COMPOSIT_STATE'`.

```
%% BROKEN
state Run : "Run (generation + retry provenance)"
state Run {
    [*] --> Level
}
```
```
%% CORRECT — description and body in one declaration
state "Run (generation + retry provenance)" as Run {
    [*] --> Level
}
```
```
%% ALSO CORRECT, and usually better — plain id, detail in the table beside the diagram
state Run {
    [*] --> Level
}
```

Prefer the third form: docs put a table under the diagram anyway, so a long label inside
the box is duplication that can only rot.

### 3. `\n` in a single-line note is not a line break

```
%% BROKEN
note right of Ended : accumulation OFF\ntrails must not leak
```
```
%% CORRECT
note right of Ended
    Accumulation OFF. Post-game-over straggler trails
    must NOT leak into the next run.
end note
```

### 4. `<` and `>` in a flowchart label need quotes

Mermaid reads `<` as an HTML tag open — deliberate for `<br/>`, fatal for a comparison.

```
%% BROKEN
P{arbitrated <120 +<br/>missed vsync, frame <8.3ms?}
```
```
%% CORRECT
P{"arbitrated <120 +<br/>missed vsync, frame <8.3ms?"}
```

### 5. A dotted-link label cannot contain a dot

`-.text.->` delimits its label with dots, so a `.` inside the text closes it early —
`Lexical error ... Unrecognized text`.

```
%% BROKEN
A1 -.BackgroundFieldService.Tick.-> G4
```
```
%% CORRECT — quote it
A1 -."BackgroundFieldService.Tick".-> G4
```

Namespaced type names (`BachAta.Simulation.X`) hit this one.

### 6. `end` is a reserved word — never a node id

Use `Done`, `Finish`, `Terminal`. Same for bare `graph`, `subgraph`, `class`.

---

## Safe-by-default habits

- **Quote any label containing punctuation.** Quoting is always legal and costs nothing.
  Reach for it the moment a label holds anything but words, spaces, and commas.
- **Keep free text plain.** `->`, `|`, `{`, `;`, `<`, `#` and stray quotes inside a label
  are gambles. Prefer "triggers", "yields", "then" over arrow glyphs inside a label that
  is *already* drawn as an arrow.
- **Plain node ids** (`Svc`, `Lvl`, `Bus`) with descriptive text in the bracket label.
- **No parentheses in `participant ... as` aliases** — `participant Lvl as Level
  MetricScope`, not `participant Lvl as MetricScope (Level)`.
- **`classDiagram` signatures are fine** — `+Write(in TelemetryEnvelope)`,
  `+FlushAsync(CancellationToken) UniTask`, trailing `*` for abstract, and annotations
  (`<<interface>>`, `<<abstract>>`, `<<readonly struct>>`) all parse.
- **Unicode is fine** — em dashes, `→`, accents all render. It is the *structural* ASCII
  characters above that break things.

---

## Choosing a diagram type

| Type | Use for |
| --- | --- |
| Flowchart | dependency graphs, decision trees, data flow |
| Sequence | message flow over time: system ordering, sim → UI handoff |
| Class | type hierarchies, responsibility surfaces |
| State | features with explicit modes; always `stateDiagram-v2` |
| XY chart | bar and line charts |

Use ASCII art only when Mermaid genuinely cannot express the thing — spatial or grid
layouts, hex geometry. Prefer Mermaid for anything relational.

---

## Before you commit

1. Run `node Tools/validate-mermaid.mjs` and confirm zero failures.
2. Confirm nesting: every `state X {`, `subgraph`, `alt`/`loop`/`opt` has its `}` or `end`.
3. Confirm the fence is exactly ```` ```mermaid ```` and closes with ```` ``` ````.
4. A passing validation means it *parses*. It does not mean the layout reads well — for a
   load-bearing diagram, eyeball it on GitHub after the push.
