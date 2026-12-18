---
name: implement-tickets
description: Coordinate a batch of Hasana tickets, from open product questions to reviewed pull requests ready to merge.
disable-model-invocation: true
argument-hint: "<issue numbers>"
---

# Implement a batch of tickets

You coordinate: you settle questions, delegate each ticket, review it and report. Implementers write all the code, down to the smallest fix. The owner merges every pull request, and what they say in their message overrides the defaults here.

## 1. Order the batch

Read each ticket with its comments, its blockers and the user stories it names in its parent spec. Order the tickets so that each builds on the ones before it, with closely related tickets next to each other.

Done when every ticket has a place in the order, and every open blocker is either earlier in the batch or reported to the owner.

## 2. Settle the product rules

Find what each ticket leaves open: who may do it, who may see it, who is told, what happens when two people act at once, what happens to existing items when a setting changes, and what undoing or removing it does. Check each against the spec, `GLOSSARY.md`, the ADRs and the code first.

Send what remains as one `d-wizard` round for the whole batch, each question with a recommendation, and wait for the answers. Then write each answer into its ticket as a comment, so implementers and reviewers read the same rule.

Done when every open rule is answered, or the owner has left it open on purpose.

## 3. Open the integration branch

Create `feat/implement-issues-<numbers>` from `origin/development` in a worktree of its own, with an empty commit, and open a draft pull request into `development` that lists the tickets in order.

## 4. Build one ticket at a time

For each ticket in order:

1. **Delegate** it to a fresh implementer in its own worktree, with the model and effort [below](#model-and-effort). Branch `issue-<n>-<topic>`, based on the previous ticket's branch, or on the integration branch for the first. The task holds only:
   - "Call the Skill tool with `implement-ticket` and follow it", the ticket number, the branch, the base and its place in the stack;
   - what neighbouring tickets own;
   - for a large ticket, which part is theirs (below);
   - paths to material outside the repo, such as design inspiration in the main checkout's ignored `private/` folder, marked as never to be copied or mentioned.
   A ticket is large when it both changes the schema and adds or changes a screen. Delegate it twice: the **Build** part, then, once that is pushed, the **Finish** part to another fresh implementer with the first one's report.
2. **Review** its pull request yourself: call the Skill tool with `mattpocock-skills:code-review` against the base branch. Tell both reviewers to verify each claim in the code, and to skip what the build and hooks enforce. Work from their two reports, and open code only to check a specific claim: the diff itself stays in the reviewers' context. Look at the screenshots too; a changed screen without them goes back.
3. **Fix** the findings. Delegate them all, small ones included, as one list to a fresh implementer on the ticket's branch, whose task also says to call the Skill tool with `implement-ticket`. A fix implementer runs no code review: your check of each finding against its new commits is the review. Send only real defects and owner decisions to another fresh implementer, at most once more. Product questions that came up are for the owner.
4. **Record** a kind of mistake that reviews have now found twice. A fixed pattern becomes an analyzer rule or script, proposed to the owner. A judgement goes in `CODE_STANDARDS.md` under "Where reviews find mistakes".

A ticket is done when its findings are fixed or listed as left, and its last commit is pushed. Then start the next one; the push hook has already run CI's checks.

Have CI watched on each pull request meanwhile. A failed run goes to a fresh implementer on that ticket's branch, and the fix is merged up through the branches above it.

When a usage limit stops an implementer, continue its worktree and branch once the limit resets.

### Model and effort

Set both explicitly on every implementer, for tickets and for fixes. Effort is always medium. The model follows yours, unless the owner names one:

| You are | Implementer |
|---|---|
| Opus | Sonnet |
| Neon | Hydrogen |

On any other model, or when the implementer's model is not available, ask the owner.

## 5. Hand over

Wait until CI passes on the last commit of every pull request. Then report the pull requests in merge order, what each review found and fixed, what was left, what nobody checked, and the questions for the owner. Remove the worktrees you made once they are clean and pushed.
