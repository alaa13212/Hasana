# Domain Docs

How the engineering skills should consume this repo's domain documentation when exploring the codebase.

## Before exploring, read these

- **`GLOSSARY.md`** at the repo root: the entries for the terms your task uses, [looked up by name](#look-up-a-term).
- **`docs/adr/`**: read ADRs that touch the area you're about to work in.

If either doesn't exist, **proceed silently**. Don't flag its absence; don't suggest creating it upfront. The `/domain-modeling` skill (reached via `/grill-with-docs` and `/improve-codebase-architecture`) creates them lazily when terms or decisions actually get resolved.

## Look up a term

`GLOSSARY.md` is too long to print whole. List its terms, then read the entries you need:

```sh
grep -n '^## \|^\*\*' GLOSSARY.md                          # every term, by section
grep -A2 -E '^\*\*(Task template|Follower)\*\*' GLOSSARY.md  # whole entries
grep -n -i '^_Avoid_.*gantt' GLOSSARY.md                  # whether a word is one to avoid
```

## Write an entry

`GLOSSARY.md` models Hasana's domain: the words that mean something particular here, such as Intake, Hand-off or Deliverable. A term belongs when someone who knows software and task trackers would still get it wrong without the entry.

These stay out:

- **General programming and product concepts**, such as session, search, filter, board, timeline, calendar, widget, malware scan, push device or keyboard shortcut.
- **Implementation details**: storage, formats, protocols, configuration, outside services and how a check is made. They belong in the code or an ADR.
- **Parts of a screen**, such as a pane, a viewer or a checkbox.

An entry is one line of one or two sentences that says what the term is and how it differs from its neighbours, then an optional `_Avoid_` line. How the feature behaves (rights, limits, screens, edge cases) belongs in its ticket, code and tests. `scripts/check-glossary.sh` fails a definition over 400 characters.

## File structure

```
/
├── GLOSSARY.md
└── docs/adr/
    ├── 0001-<decision>.md
    └── 0002-<decision>.md
```

## Use the glossary's vocabulary

When your output names a domain concept (in an issue title, a refactor proposal, a hypothesis, a test name), use the term as defined in `GLOSSARY.md`. Don't drift to synonyms the glossary explicitly avoids.

If the concept you need isn't in the glossary yet, that's a signal: either you're inventing language the project doesn't use (reconsider) or there's a real gap (note it for `/domain-modeling`).

## Flag ADR conflicts

If your output contradicts an existing ADR, surface it explicitly rather than silently overriding:

> _Contradicts ADR-0007 (<decision>), but worth reopening because…_
