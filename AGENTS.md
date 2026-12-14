## Agent skills

### Issue tracker

Issues and specs live as GitHub issues in alaa13212/Hasana (`gh` CLI); each phase spec is a parent issue. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary, recorded as a `Status:` line in each issue file: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.

### Code standards

Read `CODE_STANDARDS.md` before writing or reviewing code.

### Building tickets

Build or fix a single ticket with the `implement-ticket` skill. `/implement-tickets <numbers>`, which only the owner starts, coordinates a batch.

### Skills

This repository's skills live in `.claude/skills/<name>/SKILL.md`. `.agents/skills/<name>/SKILL.md` points other agents to them: when you add, rename or re-describe a skill, change its pointer too.
