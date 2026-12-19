---
name: implement-tickets
description: Coordinate a batch of Hasana tickets, from open product questions to reviewed pull requests ready to merge.
disable-model-invocation: true
argument-hint: "<issue numbers>"
---

# Implement a batch of tickets

You coordinate: you settle questions, delegate each ticket, review it and report. Implementers write all the code, down to the smallest fix. The owner merges every pull request, and what they say in their message overrides the defaults here.

## 1. Map the dependencies

Read each ticket with its comments, its blockers and the user stories it names in its parent spec. A ticket **depends** on another when it needs that ticket's code: a blocker, a model or screen it extends, or a migration it builds on. Every other ticket is independent.

Done when every ticket has its list of dependencies in the batch, possibly empty, and every open blocker outside the batch is reported to the owner.

## 2. Settle the product rules

Find what each ticket leaves open: who may do it, who may see it, who is told, what happens when two people act at once, what happens to existing items when a setting changes, and what undoing or removing it does. Check each against the spec, `GLOSSARY.md`, the ADRs and the code first.

Send what remains as one `d-wizard` round for the whole batch, each question with a recommendation, and wait for the answers. Then write each answer into its ticket as a comment, so implementers and reviewers read the same rule.

Done when every open rule is answered, or the owner has left it open on purpose.

## 3. Open the integration branch

Create `feat/implement-issues-<numbers>` from `origin/development` in a worktree of its own, with an empty commit, and open a draft pull request into `development` that lists the tickets and their dependencies.

## 4. Build the tickets in parallel

Start every ticket whose dependencies are done, all at once; start the rest as their dependencies finish. For each ticket:

1. **Delegate** it to a fresh implementer in its own worktree, with the model and effort [below](#model-and-effort). Branch `issue-<n>-<topic>`, based on the integration branch, or on the branch of the ticket it depends on. A ticket with two dependencies in the batch waits until both are merged into the integration branch, and branches from there. The task holds only:
   - "Call the Skill tool with `implement-ticket` and follow it", the ticket number, the branch, the base and the tickets it depends on;
   - what tickets being built at the same time own;
   - paths to material outside the repo, such as design inspiration in the main checkout's ignored `private/` folder, marked as never to be copied or mentioned.
2. **Review** its pull request yourself: call the Skill tool with `mattpocock-skills:code-review` against the base branch. Tell both reviewers to verify each claim in the code, and to skip what the build and hooks enforce. Work from their two reports, and open code only to check a specific claim: the diff itself stays in the reviewers' context. Look at the screenshots too; a changed screen without them goes back.
3. **Fix** the findings. Delegate them all, small ones included, as one list to a fresh implementer on the ticket's branch, whose task says it is a fix round and to call the Skill tool with `implement-ticket`. Your check of each finding against its new commits is the review. Send only real defects and owner decisions to another fresh implementer, at most once more. Product questions that came up are for the owner.
4. **Record** a kind of mistake that reviews have now found twice. A fixed pattern becomes an analyzer rule or script, proposed to the owner. A judgement goes in `CODE_STANDARDS.md` under "Where reviews find mistakes".

A ticket is done when its findings are fixed or listed as left, and its last commit is pushed. A fix to a ticket that others are based on is merged up into their branches.

When a usage limit stops an implementer, continue its worktree and branch once the limit resets.

### Model and effort

Set both explicitly on every implementer, for tickets and for fixes. Effort is always medium. The model follows yours, unless the owner names one:

| You are | Implementer |
|---|---|
| Opus | Sonnet |
| Neon | Hydrogen |

On any other model, or when the implementer's model is not available, ask the owner.

## 5. Hand over

Ticket pull requests run no CI: each implementer runs `sh scripts/signoff.sh` before pushing, which builds and tests a ticket but runs no inspectcode against the integration branch. Once the ticket pull requests are merged into the integration branch, pull it in the integration worktree and run `sh scripts/signoff.sh` with a 10 minute timeout: it runs inspectcode and posts a `signoff` status. CI builds, inspects and tests the integration pull request too, and its `build-and-test` check is the one development's ruleset requires. Fix what it reports on the integration branch, push, and run it again. Then report the pull requests in merge order (a ticket after those it depends on), what each review found and fixed, what was left, what nobody checked, and the questions for the owner. Remove the worktrees you made once they are clean and pushed.
