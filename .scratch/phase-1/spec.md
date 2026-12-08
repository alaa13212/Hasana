# Hasana Phase 1

Status: ready-for-agent

## Problem Statement

An organisation running its work in Asana cannot control who assigns work to whom: anyone can assign anyone, so an intern can assign the CEO and a team's capacity is invisible to the people loading it. Approvals are weak: an approval subtask blocks nothing, records little, and leaves the task "late" while it waits on someone else. Completed work cannot be shown next to open work, so a sprint's full picture never fits in one view. Everything lands in one activity feed, so people hunt for what is waiting on them.

Organisations that want to fix this and keep their data in their own hands have no self-hosted option: no existing work manager has first-class Reviews, and the hosted ones keep the data. An organisation that wants to move needs to run the product on its own infrastructure with only a database, sign its people in with or without a directory, bring its Asana history across, and let its people's AI agents work in it with their own rights.

## Solution

Hasana is an open-source (MIT), self-hosted work manager in the shape of Asana: it keeps the portfolio, project and task model and the list-and-pane interface, and changes three things.

1. **Team-based assignment.** A task is owned by a team first and a person second. Inside a team anyone assigns anyone (unless the team is lead-only); across teams you assign the team, the task lands in its Intake, and the team's lead or a Dispatcher picks the person, asks the Requester, declines, merges or Forwards it.
2. **Reviews.** Work reviews and Decision requests are first-class: requested with "Request approval", answered with verdicts in numbered rounds, per deliverable, with GitHub pull request verdicts mirrored rather than given twice. The assignee's Due date pauses while work waits on reviewers.
3. **One completion filter.** Incomplete plus completed in the last N days or since a date, so open and recently finished work share a view.

Around them: an Inbox split by who must act, My Tasks grouped by who must act, a Today strip, Delivery projects and Backlogs, full-text search in English and Arabic, an MCP server for AI agents acting as the person who connected them, and an Asana importer.

One install serves one organisation. It is one container image plus PostgreSQL 16 or later; everything else (Redis, object storage, ClamAV, SMTP, a sign-in provider) is optional. The interface ships in English and Arabic (right to left), works at phone width, and shows the organisation's name, logo and brand colour beside the Hasana name.

## User Stories

### Install and run

1. As whoever runs an install, I want to start Hasana from one image and an official Docker Compose file with only PostgreSQL 16+, so that the smallest install is two containers.
2. As whoever runs an install, I want files stored on local disk by default, or S3-compatible storage or Azure Blob chosen in install configuration, so that I can use what I already have.
3. As whoever runs an install, I want migrations to run on start under a lock, so that upgrading is a restart even with several containers.
4. As whoever runs an install, I want a setting that turns automatic migration off and a `migrate` command in the image, so that I can migrate on my own schedule.
5. As whoever runs an install, I want a container that finds a newer schema than it knows to refuse to start, so that a rollback never corrupts data.
6. As whoever runs an install, I want to run the same image as web only or worker only, so that a large install can split them.
7. As whoever runs an install, I want setting a Redis address to enable several web containers, so that real-time updates work across them.
8. As whoever runs an install, I want background jobs queued in PostgreSQL, so that I need no broker.
9. As whoever runs an install, I want to set a ClamAV address to turn on malware scanning, so that uploads are checked without a paid cloud scanner.
10. As whoever runs an install, I want SMTP to be optional install configuration, so that Hasana works without email.
11. As whoever runs an install, I want an install-wide upload ceiling, so that no organisation setting can exceed what my storage allows.
12. As whoever runs an install, I want to upgrade from any release straight to any later one, so that I never need stepping-stone upgrades.
13. As whoever runs an install, I want the Compose file to track the major image tag, so that minors and patches arrive on restart and a major is a deliberate edit.
14. As whoever runs an install, I want docs saying to back up the database then the files, and how to move files between storage backends, so that I can recover and migrate.
15. As whoever runs an install whose sign-in provider has failed, I want a server command that issues a one-time admin sign-in link, so that I am never locked out.

### First run and organisation settings

16. As the first person to visit a fresh install, I want a setup page that creates the first workspace admin with a password, so that I can start without a code.
17. As the first workspace admin, I want setup to ask the organisation name, time zone (prefilled from my browser), work week (default Sunday to Thursday), default interface language and, optionally, a sign-in provider with allowed email domains, so that the workspace is usable right away.
18. As an OIDC-only organisation, I want to connect our provider during setup and switch the first admin to it, so that no admin keeps a password.
19. As a workspace admin, I want to set member capacity (default 6 open tasks, always a number), so that triage shows load against our norm.
20. As a workspace admin, I want to set the Backlog completion window (default 14 days), so that Backlogs show recent finished work by default.
21. As a workspace admin, I want to add, rename, reorder and remove Due date reason presets while Other always stays last, so that reasons fit our organisation.
22. As a workspace admin, I want to set the attachment size limit up to the install ceiling, so that uploads fit our storage.
23. As a workspace admin, I want to upload a logo (with an optional dark version) and set a brand colour for light and dark mode, refused when contrast is too low, so that people recognise our install.
24. As a member, I want to see the organisation's name and logo beside Hasana in the header, sign-in page, emails and the agent consent page, so that I know whose install I am in.
25. As a workspace admin, I want every organisation setting change listed with who, what, from, to and when, so that changes are accountable.
26. As a workspace admin, I want a setting change to apply at once to new work while past records keep what they recorded, so that history stays true.

### Sign-in and people

27. As a workspace admin, I want to invite a named person by email or copyable link, expiring unused after 7 days and resendable, so that I control who gets a password account.
28. As an invited person, I want to set a password of at least 14 characters on first use, with no composition rules or forced changes, so that I can sign in.
29. As a member, I want to add an authenticator app code to my password account, so that my account is safer.
30. As a workspace admin, I want to require authenticator codes for every password account, so that our policy is enforced.
31. As a workspace admin, I want to connect one OIDC provider by issuer address, client id and secret, so that people sign in with their existing accounts.
32. As a workspace admin, I want to limit provider sign-in to verified emails on listed domains, so that outsiders cannot join.
33. As a person signing in through the provider for the first time, I want to be joined to the existing person with my verified email, so that pre-created or imported people and password accounts are not duplicated.
34. As a workspace admin, I want to turn password sign-in off once the provider works, so that everyone uses the provider.
35. As a workspace admin, I want to deactivate a person and have it block sign-in at once and end their sessions and agents within 30 minutes, so that leavers lose access quickly.
36. As a member, I want my session silently re-checked every 30 minutes with no idle sign-out, so that I am not interrupted but leavers are cut off.
37. As a member on password sign-in, I want my session to last until 30 days without use, so that I sign in rarely.
38. As a member whose re-check fails, I want to go straight to sign-in, so that the failure is obvious.
39. As a workspace admin on a provider without refresh tokens, I want setup to tell me that deactivation is the fast path for leavers, so that I know the limits.
40. As a member, I want emails and notices in my language, and invites in the workspace default language, so that I can read them.

### Teams and team source

41. As a workspace admin, I want to create teams and place them in a single-parent tree of any depth, so that the structure matches the organisation.
42. As a lead, I want to create sub-teams below my team, so that I can organise my area.
43. As a workspace admin or lead (including leads above), I want to add existing people to a team, remove them and set their role (Lead, Dispatcher, Member, Guest), so that membership is managed in Hasana by default.
44. As a person, I want to belong to several teams, all equal, with a role in each, so that my real work is reflected without a home team.
45. As a Parent lead, I want to act as lead and Dispatcher of every team below mine, so that I can run my area without separate memberships.
46. As a member of a sub-team, I want not to become a member of its parent, so that sibling teams still go through each other's Intake.
47. As a workspace admin with a provider, I want to switch the Team source to the provider's `groups` claim and map each group to a team and role or to workspace admin, so that movers and leavers follow the directory.
48. As a workspace admin, I want to pick from groups seen at recent sign-ins but not yet mapped, and see memberless teams, so that mapping is easy to finish.
49. As a person whose groups give two roles in one team, I want the strongest role (Lead, Dispatcher, Member, Guest) to apply, so that the result is predictable.
50. As a person whose provider leaves groups out of the token, I want sign-in refused with a clear message, so that I do not get wrong rights silently.
51. As a workspace admin switching the Team source back to Hasana, I want the last memberships kept and editable, so that nothing is lost.
52. As a lead, I want a leaver's or mover's open tasks to stay assigned and be flagged for reassignment, so that no work disappears.

### Assignment and Intake

53. As a member, I want to assign a teammate directly unless the team is lead-only, so that work inside a team moves fast.
54. As anyone, I want to assign another team and have the task land in its Intake with me as Requester, so that cross-team requests have one door.
55. As anyone trying to assign a person in another team, I want Hasana to assign their team instead and keep the person as Suggested assignee, so that I can still say who I hoped for.
56. As a lead or Dispatcher, I want to triage my Intake by Assign member, Ask requester, Decline with reason, Merge as duplicate, or Forward to another team's Intake, so that every request is handled.
57. As a lead or Dispatcher, I want a Forward to keep the Requester, Requested date, Suggested assignee and age, so that the request's history moves with it.
58. As a lead or Dispatcher, I want each member's load across all their teams (open tasks, due this week, in review) shown against capacity, with reviews waiting on them shown but not counted, so that I assign fairly.
59. As a lead, I want items past the triage target flagged and to be reminded, so that requests do not rot.
60. As anyone, I want to read any team's Intake except tasks I could not otherwise see, so that I know where my request stands.
61. As a Parent lead, I want my Intake page to include every team below, grouped by team, while a landing task notifies only that team's own lead and Dispatchers, so that I see everything without noise.
62. As a lead, I want to set team policies (who assigns inside the team, members may claim, Dispatchers, triage target default 2 working days, review types) in a Team policies side panel with a preview and change list, so that my team runs its way.
63. As a member of a team that allows claiming, I want to claim an Intake item, so that I can pick up work myself.
64. As an assignee, I want to unassign myself, returning the task to the Intake with a note, so that I can give work back.
65. As an assignee, I want to hand off a task to another team, joining its Request chain, so that a review on their work comes back to me.
66. As anyone, I want Forwards and hand-offs logged in the task's history, so that I can see where it travelled.

### Dates

67. As a Requester, I want to set the Requested date, so that the team knows when I need it.
68. As a lead accepting a task, I want to set the Due date (defaulting to the Requested date), with the Requester told when they differ, so that the commitment is explicit.
69. As an assignee, lead or Dispatcher (Parent leads included), I want to change the Due date at any time with an optional preset reason and text, so that the date stays honest.
70. As a Requester, I want to be told of every manual Due date change, and the lead to be told once it passes the Requested date, so that slips are visible.
71. As anyone, I want to see a task's Original due date and manual push count, and filter and sort by them, so that repeated slips stand out.
72. As anyone, I want "N working days" to end on the Nth working day after creation in the organisation's time zone, holidays not skipped, so that counts are simple and predictable.
73. As anyone picking a date, I want non-working days shaded but allowed, so that I can choose any day.
74. As a viewer, I want comment and activity times in my browser's time zone, so that times read naturally.

### Reviews and Decision requests

75. As an Author, I want "Request approval" to offer Work review, Decision request and any Review types offered on the task, so that I ask the right question.
76. As an Author, I want to name one or more people or a team as reviewers, with no default reviewer, so that I choose deliberately.
77. As an Author outside my own teams, I want to be limited to naming a team, except the Requester, the person just before me in the Request chain, people named by a project review rule, and leads and Dispatchers above my team, so that cross-team reviews route through the team.
78. As a lead or Dispatcher, I want a team review to land with me to route to a reviewer, so that the right person reviews.
79. As an Author, I want an approval rule per request (all, any one, N of M; default all), so that the bar fits the work.
80. As a reviewer, I want to Approve, Request changes, Reject (both requiring a comment), Comment, Hand to a teammate or Decline to review, so that I can respond fully.
81. As an Author, I want any Request changes or Reject to send the deliverable back at once, Reject outranking, so that objections are never buried.
82. As an Author, I want several deliverables, each with its own reviewers, verdicts and rounds, optional ones not blocking, so that a PR and a video are judged separately.
83. As anyone, I want the task header to read like "2 of 3 approved · waiting on UI/UX (video)", so that status is obvious.
84. As an Author, I want each resubmission to be a numbered round re-requesting the same reviewers with earlier verdicts kept, so that the history reads as one thread.
85. As a project owner, I want a setting for whether stale approvals (submission edited after approval) still count, so that our rigour is ours.
86. As an assignee, I want my Due date paused while every open deliverable sits with reviewers, and moved out by the paused working days (at least 1) when it comes back, so that I am never late for others' waiting.
87. As an assignee, I want the task to read "Submitted on time · waiting on Sara for 2d" rather than Late while paused, so that blame lands right.
88. As a reviewer, I want each review to have its own Review due date (default 2 working days), with late reviews shown as mine, so that review lateness is measured.
89. As an assignee whose Work review is rejected, I want the task in Review rejected for me to close as Rejected or rework, so that rejected work ends deliberately.
90. As an Author of a Decision request, I want a question, optional options with trade-offs, context, a decider, an answer-by date and a Required switch, so that a decision can be made well.
91. As a decider, I want to pick an option, write an answer, choose "None of these, revise" or "Decline the proposal" (both with a comment), so that every outcome is recorded.
92. As anyone, I want an answered decision shown as a Decision field and a pinned card at the top of the activity, so that the decision is findable.
93. As a lead (or lead above), I want to define Review types: named presets of a kind with renamed verdicts, optional hidden Reject, and default reviewer, due date, approval rule and Required, inherited by teams below, so that recurring checks like "Fixed needs verify" are one click.
94. As an assignee, I want the task to offer the Review types of the team of the person just before me in the Request chain, so that the right checks appear.
95. As the person just before the assignee in the Request chain, I want my approval to close their link and return the task to me, so that hand-offs come back.
96. As anyone, I want a pending typed review to show the type's name in place of In review while counting as In review, so that status is specific and reports stay consistent.
97. As a project owner, I want required reviewers by rule, so that some approvals are never skipped.
98. As a project owner, I want a setting that approval completes the task, and one that PR deliverables must be merged, not only approved, so that completion fits the project.
99. As a workspace admin, I want to create the install's GitHub App with a button, or paste keys for a hand-made app, so that PR sync works on any GitHub.
100. As an Author, I want to paste a GitHub PR URL as a deliverable and have its approval, changes requested and closed-unmerged state mirrored, so that code owners never approve twice.
101. As anyone, I want a pinned review summary and a Reviews-only timeline filter, so that the back-and-forth reads as one thread.

### Tasks and projects

102. As a member, I want tasks with name, rich description, custom fields, tags, subtasks, followers and @mentions of people, tasks, teams and projects, so that I keep Asana's core.
103. As a member, I want a task in several projects at once, so that a Backlog task can join a Delivery project.
104. As a member, I want quick add, so that capturing work is fast.
105. As a project owner, I want each project to be a Delivery project (default filter All) or a Backlog (default filter open plus the Backlog window), so that views fit the work.
106. As a member, I want the List and Board views, with a click on a task's name opening the pane with the name selected and a click on empty row space only opening the pane, so that renaming is fast.
107. As a member, I want @mentioning a team to notify its lead and Dispatchers, so that teams can be addressed.
108. As a member, I want task statuses To do, In progress, In review, Awaiting decision, Changes requested, Review rejected, Done and Rejected, so that state is precise.
109. As a Requester, lead or Dispatcher of the assignee team (or above), or admin, I want to delete a task with its subtasks, from every project, with no notice, so that mistakes go away.
110. As a workspace admin, I want to restore a deleted task, project or attachment exactly as it was within 30 days, or purge it from the deleted list, so that deletions are recoverable.
111. As a comment author, I want to delete and restore my comment, so that I can undo mistakes.
112. As the owning team's lead (or above), I want to delete a project, taking tasks that live only in it, so that dead projects go.

### Attachments

113. As a member, I want to attach files up to the size limit, of any type, or links to outside services, on a task, comment or Review round, so that work products travel with the work.
114. As a member, I want images shown, PDFs, audio and video opened in the browser, and everything else downloaded, so that nothing unsafe opens inside Hasana.
115. As a member, I want a pasted image also listed among the task's attachments, and a same-named upload to keep both, so that nothing is lost.
116. As a member, I want every download to check my right to read what the file is on, so that private files stay private.
117. As a member with scanning on, I want a file shown as scanning and blocked until clean, and an infected file blocked for good, so that malware does not spread.

### Inbox, My Tasks and views

118. As a member, I want an Inbox split into Assigned to me, Team intake, Reviews for me, Waiting on others and Activity, each with a badge counting only what is new, so that I see what needs me.
119. As a member, I want a Today strip of my tasks late or due today, reviews and decisions due today, and Intake items past target, so that I start the day knowing priorities.
120. As a member, I want to mark a queue seen, snooze and archive items, so that the Inbox stays clean.
121. As a member, I want My Tasks grouped by Your move, a collapsed Waiting on others, and Completed this week, with tasks returning to the top when a verdict arrives, so that I act on what is mine.
122. As a member, I want one completion filter (Incomplete; Incomplete plus completed in the last N or since a date; Completed only in a window; All), with done tasks dimmed and groupable under Done, so that a sprint fits one view.
123. As a member, I want to filter any field, custom fields included, with AND and OR groups, relative dates, and new fields (assignee team, Requester, who must act, review state, reviewer, round count, Due versus Requested date, time waiting on review), so that I can find anything.
124. As a member, I want ready-made filters Waiting on me, Requested by me, In my team's intake, Late (excluding review wait) and Stale approvals, so that common questions are one click.
125. As anyone who can edit a project (or a team's lead or Dispatcher for an Intake), I want to save a page's layout, filter, sort and grouping as its shared default, and my own default for My Tasks and Inbox, so that views open the way we use them.

### Search

126. As a member, I want one search box returning tasks, projects, teams and people grouped by kind with See all, tasks best match first, so that I find anything quickly.
127. As a member, I want matching across task names, descriptions, comments, review notes, verdict comments, Decision questions and answers, text custom fields and attachment names, so that buried context is findable.
128. As a member, I want matching to ignore case, Arabic-Indic versus Western digits, Arabic attached prefixes and English word forms, and find partial words as I type, so that search works in both languages.
129. As a member, I want typed operators (translated, with English always working) that turn into filter chips for one-hop relations, so that precise searches are quick.
130. As a member searching from a project, team or Intake, I want a removable chip for that place, so that scope is clear.
131. As a member, I want matches I cannot open left out, counts included, so that search leaks nothing.
132. As a member, I want every search to have a link that reopens it exactly, so that I can bookmark and share it.

### Language and devices

133. As a member, I want the interface in English or Arabic (right to left), following my browser until I pick, falling back to the workspace default, so that I work in my language.
134. As a member, I want Western digits, the Gregorian calendar, and date and number formats following my language (English writes 8 Dec 2026), so that dates read naturally.
135. As a member, I want task names, descriptions and comments shown in their own text direction, so that mixed-language text reads right.
136. As a member, I want names people typed (teams, fields, tags, review types and verdicts) shown as typed while Hasana's labels translate, so that our names stay ours.
137. As a member on a phone, I want every Phase 1 screen, triage and Board included, to work at phone width, so that I can work away from a desk.
138. As a member, I want changes from others to appear live, so that I never act on stale state.

### AI agents (MCP)

139. As a member, I want to add Hasana's MCP address to my agent, sign in by my own method and approve it on a consent page as Read only or Read and change, so that my agent can work for me.
140. As a member, I want my agent to act with exactly my rights, every team and review rule binding it, so that it can do nothing I cannot.
141. As anyone, I want an agent's actions marked "username[bot]", so that I know a bot acted.
142. As an agent, I want tools whoami, search, get_task, list_my_tasks, list_tasks, create_task, create_subtasks, move_subtask, update_task, change_due_date, set_completed and add_comment, with Markdown descriptions and comments and @mentions as links, so that I can do daily work.
143. As an agent, I want subtasks created in the order sent, insertable at start, end or after a subtask, and reorderable, so that plans keep their order.
144. As an agent, I want a forbidden action to fail with a plain reason, so that I can explain it.
145. As a member, I want a connected agents page (name, return address, connected on, last used, access level, activity link) with instant revoke and an Inbox notice on every new connection, so that I stay in control.
146. As a workspace admin, I want to see and revoke every connection and block a client for everyone, so that I can stop a bad agent.
147. As a member, I want agent tokens to last 30 minutes with the same re-check as the web app, and connections unused for 30 days to end, so that agents never outlive my access.

### Asana import

148. As a workspace admin, I want an import page where I paste an Asana token (stored encrypted, replaceable) and crawl Asana into a raw crawl, paced by Asana's own rate-limit replies, with progress and an estimate, so that any Asana plan works.
149. As a workspace admin, I want one row per Asana project mapped to a Hasana team by best name match, or skipped, with leads signing off their rows, so that the mapping is checked.
150. As a workspace admin, I want to create a top-level Hasana team for each unmatched Asana team, starting empty, so that projects have a home.
151. As a workspace admin, I want a People table where Asana users join Hasana people by email, members await sign-in or invites, and guests and leavers import deactivated, each changeable, so that people arrive right.
152. As a workspace admin, I want a removable trial import of a few projects, so that I can check the mapping in the live install.
153. As a workspace admin, I want a bulk import only while the workspace has no tasks and no trial remains, removing what it added on failure, so that a failed run leaves settings, people and teams intact.
154. As a workspace admin, I want a re-crawl to reuse files already held, so that the freeze catch-up is fast.
155. As a workspace admin, I want to import a skipped project later, fresh, adding it as another home for tasks already imported, so that old work can come across on demand.
156. As a workspace admin, I want teams, projects, sections, tasks, subtasks, custom fields, tags, comments, attachments, completion dates and hidden likes imported, approval subtasks turned into Reviews where matched, cloud-drive files as link attachments, and oversized files allowed, so that history is complete.
157. As a workspace admin, I want to download the raw crawl per project and delete it per project or all at once, so that I keep or drop the source copy.
158. As a workspace admin, I want to close the import, deleting the token and leaving the page read-only, so that Asana access ends.

## Implementation Decisions

### Stack and shape

- .NET, PostgreSQL 16+, Blazor WebAssembly, SignalR (ADR 0004 as amended by ADR 0008). Layered solution: Domain, Application, Infrastructure, Server, Server.Apis, Server.Client, each with a test project. Warnings as errors, nullable reference types on.
- One container image; process role setting `all` (default), `web` or `worker`. Background jobs in a PostgreSQL-backed queue. Optional Redis turns on the SignalR backplane. No Azure SignalR Service.
- Migrations run on start under a database advisory lock, switchable off; a `migrate` command and an `admin-link` command ship in the image. A schema newer than the code refuses start. Every migration since 1.0.0 is kept so any release upgrades to any later one.
- Semantic versioning; only the latest minor gets fixes; the Compose file pins the major tag.
- A Lefthook pre-commit hook runs the build with the warnings check and JetBrains inspectcode; pull request CI runs build, analyzers, `dotnet format`, inspectcode and tests. The existing pre-push leak guard stays.

### Organisation state versus install configuration (ADR 0006)

- Every piece of organisation state lives in the organisation's database with no tenant column: settings, branding assets, provider connection secrets, group mappings, GitHub App keys, Asana token (the last three encrypted at rest).
- Install configuration (environment) holds only infrastructure: database connection, storage backend and its credentials, SMTP, ClamAV address, Redis address, upload ceiling, process role, migrate-on-start, and the key that encrypts organisation secrets.
- Fixed in the product, never settings: 30 day deleted-item window, 7 day invite expiry, 30 minute re-check, 30 day unused agent connection expiry, 30 day sliding password session, Review semantics, team rules and roles, status colours.

### Modules

Each module below is deep: a small interface over the rules it owns. The HTTP API is the only way in for the Blazor client, the MCP server and tests.

- **Organisation settings**: typed settings with defaults, validation (capacity is a positive number, Other preset always last, attachment limit at most the ceiling, brand colour contrast check) and the change list. Setup page writes the first values.
- **Identity**: people, password accounts (14 character minimum, optional TOTP, admin-required TOTP), invites, one generic OIDC connection, allowed domains, verified-email matching then provider subject as the link, password-off mode, deactivation, sessions with the 30 minute re-check (provider refresh when available, account state always). Interface: sign in, re-check a session, invite, accept invite, deactivate.
- **Teams**: the single-parent team tree, memberships with roles, the Team source (managed or groups mapping), strongest-role resolution, leaver/mover flagging, team policies, effective rights (a person's role in a team including Parent lead rights flowing down). Interface: one question, "what may this person do to this team", answered for every caller.
- **Working calendar**: the organisation work week and time zone; "add N working days", "working days between", "is late". Pure and clock-driven through an injected time provider.
- **Tasks**: tasks, subtasks with explicit order, multi-homing in projects and sections, custom fields, tags, followers, rich description, Requester, assignee team, assignee, Suggested assignee, Request chain, Requested date, Due date, Original due date, manual push count, status. Assignment rules live here and call Teams for rights.
- **Intake and triage**: Intake as a query over tasks with a team and no person; triage actions (assign, ask requester, decline, merge, forward, claim); member load against capacity; triage target ageing and reminders.
- **Reviews**: Work reviews and Decision requests with deliverables, reviewers, approval rule, rounds, verdicts, stale approvals, Review due dates, Review types, and the due-date pause. It owns the state machine for deliverable and task review state, and tells Tasks when to pause, resume (moving the Due date by paused working days, at least 1) and return along the Request chain. Verdict precedence: Reject outranks Request changes, which outranks pending approvals; the approval rule counts Approves only.
- **GitHub sync**: a read-only GitHub App (Pull requests read, Metadata read) created by manifest button or by hand. Webhooks for `pull_request` and `pull_request_review` filtered to tracked PRs, then one GraphQL re-read per event; a timer re-reads open tracked PRs to cover missed deliveries. Maps closed-unmerged to Rejected, merged to merged, `reviewDecision` to Approved or Changes requested. Feeds the Reviews module as verdicts on a PR deliverable.
- **Projects and views**: Delivery projects and Backlogs, project review rules and settings (approval completes the task, PRs must be merged, stale approvals count), saved defaults per page with their sharing rules, the completion filter and the filter builder.
- **Visibility**: one check for "can this person read this item", reused by views, search, attachments, Inbox and MCP. Asana's model: a project is public to the workspace or private to its members; a task is readable by anyone who can read one of its projects, plus its Requester, assignee, followers and the assignee team's lead and Dispatchers; a task with no project is private to those people. Comments, attachments and Review rounds inherit from their task.
- **Notifications and Inbox**: events from the notifications table in the requirements fan out to in-app notices in the recipient's language; queues by who must act; "new since last seen" badges; Today strip; snooze and archive. Email only for invites, password reset and sign-in links, when SMTP is set. Real-time delivery over SignalR.
- **Search**: PostgreSQL full-text search with built-in English stemming, `pg_trgm` for partial words, `unaccent`; Arabic attached-prefix stripping and digit folding done in Hasana code before indexing and on the query (ADR 0008). A query language of free text plus operators that the client renders as chips; English operator names always accepted. Results pass through Visibility before counting.
- **Deletion**: soft delete with deleted-at and deleted-by; a nightly job purges past 30 days; admin restore and purge; comment author restore.
- **Attachments**: a storage port with three adapters (local disk streaming after the rights check; S3-compatible and Azure Blob redirecting to a 60 minute signed link). Files are stored under opaque ids, never user file names; the raw crawl uses its own area of the same backend. Optional ClamAV scan via a background job; scan state pending, clean or infected gates download. Images inline; PDF, audio and video served for in-browser viewing; everything else served as an attachment download.
- **Branding**: logo, optional dark logo, favicon and home-screen icon derived from the logo, light and dark brand colours. Applied to header, primary buttons, links, sign-in page, emails and consent page.
- **Localisation**: English and Arabic as .NET resource files through the standard string localiser, which is the translation format contributors add to; missing strings fall back to English; a language is listed only at 80 percent or more. Right-to-left layout uses logical CSS properties throughout. Western digits and Gregorian calendar forced for every culture.
- **MCP server and authorization server (ADR 0005)**: Hasana's own OAuth endpoints (dynamic client registration and client metadata documents, consent page, token issue). 30 minute access tokens; re-check on the next call after 30 minutes by the person's sign-in method; connection ends after 30 days unused. Two scopes: read and read-write. The twelve tools call the same Application layer as the HTTP API, so every rule binds agents unchanged. Activity records an agent flag on the actor, not which agent.
- **Asana import**: crawl (paced by Asana's retry-after replies, resumable by skipping stored items, writes raw JSON and files to the raw crawl area) and load (builds Hasana only from the raw crawl). Bulk, trial and per-project loads each record what they add so failure or Remove trial deletes exactly that. Project rows, People table, team creation from Asana teams, closing the import, raw crawl download as zip and deletion. Imported assignments keep their assignee even across teams; rules apply only to new assignments.

### Leave room for later phases

Phase 1 records what later phases need, so they never require backfilled data. Their decided details are in `../phase-2/spec.md` and `../phase-3/spec.md`.

- **Review wait time**: every pause and resume of a task's due clock is stored with its time, not only the net Due date move, so Phase 3 reports can split cycle time into working time and review wait time.
- **Likes**: imported task and comment likes are stored, hidden, ready for Phase 3.
- **Saved searches**: the search link's query format is stable and versioned, since Phase 2 saved searches and the MCP search tool reuse it.
- **Saved views**: Phase 1 page defaults are stored as named view records (the default being one of them), so Phase 2 named views extend them rather than replace them.
- **Mentions**: the mention model accepts portfolios as a target kind, unused until Phase 2.
- **Assignment entry point**: every way of assigning goes through the one assignment rule in the Tasks module, so Phase 3 forms and rules inherit "assign into the Intake, never across teams to a person".
- **Notification channels**: notices are produced once and delivered by channel (in-app now), so Slack and the email digest are added as channels.

### API contracts

- Server.Apis exposes a versioned JSON HTTP API that the Blazor client uses exclusively; there is no server-side rendering path that bypasses it.
- Every write returns a plain reason code when a rule forbids it (for example `cross-team-assignment-not-allowed`, `review-reviewer-not-allowed`), which the client translates and the MCP tools return as text.
- Real-time updates are SignalR messages naming the changed item; clients refetch through the API.

## Testing Decisions

- **One seam: the HTTP API.** Tests boot the real server in-process through the ASP.NET Core test host against a real PostgreSQL 16 in a container (Testcontainers), and drive it through the public HTTP endpoints the Blazor client uses, and the MCP endpoint for agent stories. Nothing inside the domain is mocked.
- **Fakes only at the edge**, swapped in the test host: the clock (TimeProvider, so working days, pauses, expiries and re-checks are tested by moving time), the OIDC provider, SMTP, ClamAV, file storage (in-memory adapter plus one contract test run against each real adapter where a container exists), the Asana API (serving recorded fixtures with rate-limit replies) and GitHub (webhook payloads and GraphQL replies).
- **A good test** states a user story's outcome through the API: who did what, and what each other person now sees or is told. It never asserts on tables, internal classes or call counts. Tests are named in Glossary terms.
- **What gets tested**: every rule in the user stories, with priority on assignment and Intake rights through the team tree, the Review state machine and verdict precedence, the due-date pause and move in working days, deletion and restore, Visibility across views, search and attachments, sign-in re-checks and deactivation, the groups mapping, MCP tools under both access levels, and import rollback on failure.
- **Blazor**: a thin layer of bUnit component tests for phone width and right-to-left rendering of the core screens; no browser end-to-end suite in Phase 1.
- **Prior art**: none in this repo yet; the first tickets set up the test host fixture and the PostgreSQL container that every later test reuses.

## Out of Scope

Decided details of everything below that belongs to a later phase are kept in `../phase-2/spec.md` and `../phase-3/spec.md`.

- Phase 2 (Planning): Timeline with dependencies, status updates, portfolios, project Overview, named saved views and saved searches, Workload. Phase 1 leaves room for them.
- Phase 3 (Breadth): forms and intake forms, rules, templates, Goals, Slack, review wait reports, My Tasks sections, likes (imported but hidden), keyboard shortcuts, Calendar view.
- Email digests, browser and phone push, native apps.
- SAML, passkeys, provider presets, SCIM, provider API calls for groups.
- Through MCP: triage, requesting approval, giving verdicts, answering Decision requests, uploading attachments.
- Arabic diacritics, letter-form normalization, roots and typo tolerance in search (the engine must allow adding them later).
- A hosted service: multi-tenancy, signup, billing, per-organisation domains.
- Importers other than Asana; workspace or per-person export; backup, restore and storage-move commands; Helm chart.
- Cloud malware scanners (Defender for Storage, GuardDuty); a third interface language; native sprints; time tracking; customer portals; code review inside Hasana.
- Contributor guide, code of conduct, issue templates, DCO or CLA, security policy: all wait for the first stable release.

## Further Notes

- Glossary gaps for `/domain-modeling`: "Ball in court" (who must act next), "Deliverable", "Round", "Intake" triage actions (Ask requester, Decline, Merge, Claim), "Delivery project" and "Backlog", "Lead-only", "Triage target" and "Raw crawl area" are used here but not yet defined in `GLOSSARY.md`.
- Open for a build spike in GitHub sync: what to do when `reviewDecision` is null (likely no review rule on the branch, so Hasana applies its own approval rule to that PR), whether it counts ruleset required reviewers, and the exact casing of `review.state` in webhook payloads.
- The rich text editor must not be GPL-licensed (ADR 0007).
- The first deployment's own choices (provider, groups source, storage, scanning, schedule) live in its private deployment profile, not in this repo or this spec.
- Docs to write alongside: Compose install, per-provider OIDC pages, backups, storage moves, and the public "Moving from Asana" guide (pre-crawl, announced freeze, weekend load, rehearsal with lead sign-off, unfreeze and retry, Asana read-only until switched off).
