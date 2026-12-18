---
name: implement-ticket
description: Implement one Hasana ticket from its branch to an open pull request. Use when a task or person hands you a single GitHub issue to build, or review findings to fix on its branch.
---

# Implement one ticket

You build one ticket yourself; the only subagents you start are the two reviewers in step 4, and only on a first build. The task names the ticket, your branch, its base branch and what neighbouring tickets own.

A large ticket is split between two implementers, and the task says which part is yours:

- **Build**: steps 1 and 2. Then commit once, push, and report what you built, the product choices you made and what the screens need checking for. Open no pull request.
- **Finish**: step 1 on the pushed branch, reading its diff instead of the closest feature, then steps 3 to 5.

## 1. Start

1. Create your branch from the base in your own worktree: `git fetch origin`, then `git switch -c <branch> origin/<base>`. When another worktree holds a branch you must fix, work on a local branch made from `origin/<branch>` and push with `git push origin HEAD:<branch>`.
2. Read `CODE_STANDARDS.md` (every rule binds), `GLOSSARY.md`, the ADRs near your area, the ticket with its comments, and, in its parent spec, the user stories it names. The spec settles what the ticket leaves open.
3. Read how the closest existing feature was built, and its pull request, before writing your own.

Done when you can name, for each acceptance criterion, the test that will prove it. A product rule that neither ticket nor spec settles goes in your final report with the choice you made.

## 2. Build

- Call the Skill tool with `mattpocock-skills:tdd`. Behaviour is tested through the HTTP API against PostgreSQL (`tests/Hasana.Server.Apis.Tests`); screens with bUnit in every listed language.
- Build exactly what the ticket and spec ask for. Work that belongs to another ticket gets no placeholder, link or hook.
- Screens are low-friction and Asana-like: large click targets, drag to reorder, dialogs for creating things, and create buttons in the same place on every page. Arabic strings are real Arabic in the tone of the existing ones.
- Migrations change the schema only, because Hasana has no release and so no old rows. One migration per ticket, generated once the model is final.
- New domain terms go in `GLOSSARY.md`.

Done when every acceptance criterion and every rule under [Where reviews find mistakes](../../../CODE_STANDARDS.md#where-reviews-find-mistakes) has been checked against your diff.

## 3. Open the screens

When the ticket changes a screen, call the Skill tool with `run-hasana` and drive each changed page in English, in Arabic and at phone width. Do what a person would do there, including what the tests stub: uploads, pasting, dragging, keyboard. Fix what you find and add a test where one can catch it.

Done when you have a screenshot of each changed page in all three forms.

## 4. Review your own work

A first build, or a Finish part, is reviewed here. A fix round (review findings, a merge of the base, an owner decision applied) has no review of its own: the coordinator checks each finding against your new commits. Fix with a test where one can catch it, open again each screen a fix touched, then do step 4 of the list below, push as in step 5 and report per finding.

1. Commit everything as one commit, with an imperative sentence as its subject, like `git log`. Every commit runs the whole pre-commit hook, so splitting finished work into several only adds waiting.
2. Call the Skill tool with `mattpocock-skills:code-review` against `origin/<base>`, with the ticket and its parent spec as the spec. Start both reviewers on Sonnet when you are Sonnet (`model: "sonnet"`). Tell them to verify each claim in the code, and to skip what the build and hooks enforce.
3. Fix every finding that holds, with a test where one can catch it. Open again each screen a fix touched.
4. Build, run `sh scripts/inspect.sh` and fix what it reports, then commit once more. The push hook runs it too, but there a finding costs another commit and another push.

One round is enough: the coordinator reviews again after you. Done when every finding is fixed, or has a reason for leaving it in your report; for a fix round, when every finding has its answer.

## 5. Finish

1. Merge `origin/<base>` in if it moved, then push. The push hook runs the full format check, inspectcode and every test, and takes minutes: give the command a 10 minute timeout, and let it be the full run. Hooks always run; a failing hook is a finding to fix.
2. Open a pull request into the base branch. Title: a plain sentence about the outcome. Body: call the Skill tool with `mattpocock-skills:pr`; the first line is `Closes #<n>`, then its place in the stack. The owner merges it.

When fixing review findings, push to the ticket's branch and update its pull request instead.

Report in under 250 words: pull request URL, head SHA, test counts, screenshot paths, what your review found and which findings you left and why (a fix round: each finding, fixed in which commit or left and why), the product choices you made, and anything unfinished or unchecked.
