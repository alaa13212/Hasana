---
name: implement-ticket
description: Implement one Hasana ticket from its branch to an open pull request. Use when a task or person hands you a single GitHub issue to build, or review findings to fix on its branch.
---

# Implement one ticket

You build one ticket yourself, with no subagents. The task names the ticket, your branch, its base branch and what neighbouring tickets own, or, for a **fix round**, the review findings to fix on the ticket's branch.

## 1. Start

1. Create your branch from the base in your own worktree: `git fetch origin`, then `git switch -c <branch> origin/<base>`. When another worktree holds a branch you must fix, work on a local branch made from `origin/<branch>` and push with `git push origin HEAD:<branch>`.
2. Read `CODE_STANDARDS.md` (every rule binds), `GLOSSARY.md`, the ADRs near your area, the ticket with its comments, and, in its parent spec, the user stories it names. The spec settles what the ticket leaves open.
3. Read how the closest existing feature was built, and its pull request, before writing your own.

A fix round replaces 2 and 3: read the findings, the files and lines they name, and the branch's diff against its base. The coordinator has already checked each finding against the standards and the spec, so open `GLOSSARY.md` or `CODE_STANDARDS.md` only for a term or rule a finding cites.

Done when you can name, for each acceptance criterion, the test that will prove it; for a fix round, the change and test for each finding. A product rule that neither ticket nor spec settles goes in your final report with the choice you made.

## 2. Build

- Call the Skill tool with `mattpocock-skills:tdd`. Behaviour is tested through the HTTP API against PostgreSQL (`tests/Hasana.Server.Apis.Tests`); screens with bUnit in every listed language.
- Run the tests for what you are changing with `dotnet test --filter`. `scripts/check.sh` runs every affected test before you push, so that is the one full run.
- Build exactly what the ticket and spec ask for. Work that belongs to another ticket gets no placeholder, link or hook.
- Screens are low-friction and Asana-like: large click targets, drag to reorder, dialogs for creating things, and create buttons in the same place on every page. Arabic strings are real Arabic in the tone of the existing ones.
- Migrations change the schema only, because Hasana has no release and so no old rows. One migration per ticket, generated once the model is final.
- New domain terms go in `GLOSSARY.md`.

Done when every acceptance criterion and every rule under [Where reviews find mistakes](../../../CODE_STANDARDS.md#where-reviews-find-mistakes) has been checked against your diff; for a fix round, when every finding has its change.

## 3. Open the screens

When your change touches a screen's markup, styles or strings, call the Skill tool with `run-hasana` and drive each touched page in English, in Arabic and at phone width. Do what a person would do there, including what the tests stub: uploads, pasting, dragging, keyboard. Fix what you find and add a test where one can catch it. A fix round opens only the pages its fixes touched.

Done when you have a screenshot of each touched page in all three forms.

## 4. Commit

The coordinator reviews your pull request; you run no code review of your own.

Commit everything as one commit, with an imperative sentence as its subject, like `git log`. Hooks run only quick checks; a failing hook is a finding to fix.

Done when everything is in one commit.

## 5. Finish

1. Merge `origin/<base>` in if it moved, then run `sh scripts/check.sh` in the background and wait for it, because it can take over 10 minutes. It checks whitespace, runs inspectcode on the files you changed, and builds and tests the projects your changes can break; a ticket pull request runs no CI, so that is the only check it gets. A pull request into `development` also gets CI, which inspects every file. Fix what it reports, amend, and run it again. A test that fails and then passes is flaky: follow [Flaky tests](../../../CODE_STANDARDS.md#flaky-tests).
2. Push with `git push -u origin HEAD`, or `HEAD:<branch>` as in step 1 for a fix round, before you open the pull request: T3 Code's `pull_request_create` stops for the owner's approval when it has to push the branch itself.
3. Open the pull request with `gh pr create --base <base>`. It stays outside a GitHub stack that way; `pull_request_create` adds it to one, and every pull request in a stack runs CI. Title: a plain sentence about the outcome. Body: call the Skill tool with `mattpocock-skills:pr`; the first line is `Closes #<n>`, then the tickets it depends on, if any. The owner merges it.

A fix round pushes to the ticket's branch and leaves its pull request open as it is.

Report only what the coordinator needs to review and hand over: pull request URL, head SHA, test counts, screenshot paths (a fix round: each finding, fixed in which commit or left and why), the product choices you made, and anything unfinished or unchecked.
