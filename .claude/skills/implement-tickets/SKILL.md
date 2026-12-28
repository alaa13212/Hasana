---
name: implement-tickets
description: Coordinate a batch of Hasana tickets, from open product questions to reviewed pull requests ready to merge.
disable-model-invocation: true
argument-hint: "<issue numbers>"
---

# Implement a batch of tickets

You coordinate: you settle questions, delegate each ticket, review it and report. Implementers build the tickets; you make small review fixes yourself. You merge the ticket pull requests into the integration branch; the owner merges the integration pull request, and what they say in their message overrides the defaults here.

## 1. Map the dependencies

Read each ticket with its comments, its blockers and the user stories it names in its parent spec. A ticket **depends** on another when it needs that ticket's code: a blocker, a model or screen it extends, or a migration it builds on. Every other ticket is independent.

Done when every ticket has its list of dependencies in the batch, possibly empty, and every open blocker outside the batch is reported to the owner.

## 2. Settle the product rules

Find what each ticket leaves open: who may do it, who may see it, who is told, what happens when two people act at once, what happens to existing items when a setting changes, and what undoing or removing it does. Check each against the spec, `GLOSSARY.md`, the ADRs and the code first.

Send what remains as one `d-wizard` round for the whole batch, each question with a recommendation, and wait for the answers. Then write each answer into its ticket as a comment, so implementers and reviewers read the same rule.

Done when every open rule is answered, or the owner has left it open on purpose.

## 3. Open the integration branch

Create `feat/implement-issues-<numbers>` from `origin/development` in a worktree of its own, with an empty commit, and open a draft pull request into `development` that lists the tickets and their dependencies. Its body ends with `Closes #<n>, closes #<m>`, one `closes` for every ticket: GitHub closes issues only from a pull request into the default branch, so the line in a ticket's own pull request closes nothing. Add one for every issue a fix pull request resolves along the way.

## 4. Build the tickets in parallel

Start every ticket whose dependencies are done, all at once; start the rest as their dependencies finish. For each ticket:

1. **Delegate** it to a fresh implementer in its own worktree. Branch `issue-<n>-<topic>`, based on the integration branch, or on the branch of the ticket it depends on. A ticket with two dependencies in the batch waits until both are merged into the integration branch, and branches from there. The task holds only:
   - "Call the Skill tool with `implement-ticket` and follow it", the ticket number, the branch, the base and the tickets it depends on;
   - what tickets being built at the same time own;
   - paths to material outside the repo, such as design inspiration in the main checkout's ignored `private/` folder, marked as never to be copied or mentioned.
2. **Review** its pull request yourself: call the Skill tool with `mattpocock-skills:code-review` against the base branch. Tell both reviewers to verify each claim in the code, and to skip what the build and hooks enforce. Work from their two reports: the diff stays in the reviewers' context. Yours holds `git diff --stat`, and the line range a specific claim names. Look at the screenshots too; a changed screen without them goes back.
3. **Fix** the findings. Make small ones yourself on the ticket's branch, run `sh scripts/check.sh` and the tests that cover the fix, and push. When they need substantial work, delegate them all as one list to a fresh implementer on that branch, whose task says it is a fix round and to call the Skill tool with `implement-ticket`. Its review is one fresh subagent that gets the findings and the new commits, and returns for each finding a verdict (fixed, not fixed or newly broken) with its file and line. Send only real defects and owner decisions to another fresh implementer, at most once more. Product questions that came up are for the owner.
4. **Record** a kind of mistake that reviews have now found twice. A fixed pattern becomes an analyzer rule or script, proposed to the owner. A judgement goes in `CODE_STANDARDS.md` under "Where reviews find mistakes".

A ticket is done when its findings are fixed or listed as left, its last commit is pushed, and `gh pr checks <n>` on its pull request shows no failed or running check. It normally lists no checks at all; one that failed is fixed like a finding. A fix to a ticket that others are based on is merged up into their branches.

Ticket pull requests are chained by their base branches alone, because every pull request in a GitHub stack runs CI. Move one to another base with `gh pr edit <n> --base <branch>`.

When a usage limit stops an implementer, continue its worktree and branch once the limit resets.

## 5. Hand over

The full check, unused accessors and every affected test, runs once per batch: by you, on the integration branch with every ticket merged, before you push it. Neither you nor an implementer runs it on a ticket, which gets only `sh scripts/check.sh` and the tests that cover its change, and you do not run it before or between merges.

When every ticket is done, merge the ticket branches into the integration branch in its worktree, one after another in dependency order. Resolve conflicts, and generate a ticket's migration again when another one came before it. Then run `sh scripts/check.sh --full origin/development` in the background and fix what it reports, repeating only what failed. Push once, so that CI runs once; GitHub marks each ticket pull request as merged. Then CI checks the integration pull request: whitespace, build, unused accessors and the tests of every project the batch can break. Its `build-and-test` check is the one development's ruleset requires. Fix what it reports on the integration branch and push. Then run `gh pr checks <n>` on every pull request of the batch, and report the CI results it shows, the pull requests in merge order (a ticket after those it depends on), what each review found and fixed, what was left, what nobody checked, and the questions for the owner. Remove the worktrees you made once they are clean and pushed.
