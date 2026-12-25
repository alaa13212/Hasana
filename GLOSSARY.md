# Hasana

Hasana is an open-source, self-hosted work manager in the shape of Asana that keeps its portfolio, project and task model and changes how work is assigned across teams, how approvals work, and how completed work is filtered.

## Organisation

**Organisation**:
The body that runs a Hasana install and whose people work in it; one install serves exactly one organisation.
_Avoid_: Company, tenant, customer

**Workspace**:
The single shared space of an organisation's install, holding all its teams, projects and tasks; a workspace admin manages it.

**Deployment profile**:
One organisation's recorded choices for running Hasana: its settings, sign-in provider, hosting and migration plan; kept with that organisation, not in the product.

**Organisation setting**:
A workspace-wide rule with a default that only workspace admins change, such as the work week or member capacity, or a part of the Organisation branding; one value for the whole workspace.
_Avoid_: Preference, config

**Change list**:
The record of every organisation setting change, team policy change or Intake Rule change, and of teams deleted, retired or brought back: who changed what, from what, to what and when; each entry keeps the values it recorded.

**Member capacity**:
The number of open tasks a member carries before triage shows them as full; the assignee picker shows each member's open tasks against it too for readers who may open a team Workload of theirs. An organisation setting, 6 by default. Unrelated to Weekly capacity.

**Weekly capacity**:
The most a member should carry in one week on a Workload, in tasks or in the sum of one number field name; an organisation default per measure (6 tasks a week by default) that workspace admins, or a lead of any team the member is in, may set otherwise for that member.
_Avoid_: Workload capacity, capacity on its own

**Workload**:
A view of members by week showing each member's dated, assigned, open tasks against their Weekly capacity, opened on a team or a portfolio; it counts all of a member's dated tasks, those outside the view as other work and those the viewer may not read without detail. It is measured in task count, where a task counts once in every week it spans, or in a number field name matched across projects, ignoring case: a task takes its value from the first of its Homes whose project lists a Number field of that name, its owning project first, spread evenly over the Working days it spans (all in its Due date's week when it spans none), and each week shows how many of the member's tasks have no value; a field name with no Weekly capacity shows sums with no capacity line. A team's Workload counts in view the work listed in projects of the team or a team below, and is opened by members of the team or a team above, guests aside, and by workspace admins. A portfolio's Workload is opened by whoever may read the portfolio and counts in view the work listed in the projects they may read in it or in the portfolios they may read nested in it at any depth, each project once; its rows are whoever holds an open, dated task there, under each team the task is assigned in, and it has no Intake rows. Work in its view is moved from it by dragging a bar to another day, a member's row or a week, or from the pane a week opens: a move that reassigns and moves dates is one change, refused whole when either part is; reassigning follows the assignment rule, so a member the mover may not assign gets the task in their team's Intake as its Suggested assignee, and the whole move—its assignment, its dates and any shifts—offers Undo. Other work and private tasks move only from their own task. On a team's Workload, each team's group shows above its members a row of the dated tasks waiting in its own Intake that the reader may read: its lead and Dispatchers drag one onto a member to assign it, and a member takes one only by a Claim.

**Activity grid**:
A square for each day of a year, darker the more work was finished that day, for the organisation, a team, a portfolio or a project; never for a person. It counts tasks closed, subtasks closed that are assigned to someone other than their parent task's assignee, Status updates posted, milestones reached, and projects completed or reopened, the same kind at most once a day per task or project, by people and their Agents but not by rules, guests or an import. It counts the work the grid's subject holds now, private work included, which shows only as a number to whoever may not read it. Pages head it Finished work.
_Avoid_: Contribution graph, heatmap, activity feed (Project activity and the Activity history are the records of changes)

**Backlog completion window**:
How many days of completed work a Backlog shows by default; an organisation setting, 14 days by default.

**Due date reason preset**:
A named reason a workspace admin offers for changing a Due date, in the order they choose; Other always follows the presets.

**Attachment size limit**:
The largest file a member may attach; an organisation setting that never exceeds the upload ceiling.

**Upload ceiling**:
The largest attachment size limit an install allows, set in install configuration.

**Organisation branding**:
The organisation's name, logo and brand colour, shown beside the Hasana name wherever people see the product, before sign-in too; Hasana itself is never renamed. Its changes are in the Change list.
_Avoid_: White-label, theme

**Logo**:
The organisation's PNG or SVG picture, at most 1 MB, with an optional dark version shown in dark mode. The browser tab and home-screen icons and the picture emails carry are made from it. Replaced logos are kept for the Change list.

**Brand colour**:
The colour that replaces Hasana's green on primary buttons and links, one for light and one for dark mode, set together or not at all; each must contrast at least 4.5 to 1 with the page of its mode. The Hasana mark and status colours never change.

**Install configuration**:
What whoever runs an install sets outside Hasana: database, email, file storage, malware scanner and upload ceiling; never organisation state.

**Setup page**:
The page a fresh install shows on its first visit, where the first workspace admin is created and the first organisation settings are chosen; once it has run, it is never shown again.

**Workspace admin**:
A person who manages the workspace and its organisation settings; the Setup page creates the first one.
_Avoid_: Admin user, superuser, owner

**Password account**:
A person's way to sign in with their email and a Hasana password of at least 14 characters, with no composition rules or forced changes. While the provider's groups are the Team source it signs in only a workspace admin, and only while the Sign-in provider fails: it does not answer, is no longer at its issuer address, or refuses Hasana's client id or secret, or Hasana can no longer read that secret.
_Avoid_: Local account, credentials

**Password reset**:
A person setting a new password for their Password account from a link emailed to them, which works once and for an hour. It ends whatever else acts for them: their Agent connections and push in every other browser at once, and their other Sessions, however they signed in, at the next Re-check, within 30 minutes. A session of theirs in the browser that made it goes on, and push there stays on. Accepting an Invite, and adding or removing an Authenticator code, end nothing.
_Avoid_: Recovery

**Authenticator code**:
The six-digit code an authenticator app (TOTP) shows, which a member adds to their password account so that sign-in asks for it after the password; it works once, adding it takes the current password in a session started with one, and removing it takes a current code.
_Avoid_: 2FA code, MFA token, one-time password

**Authenticator code requirement**:
An organisation setting that makes every password account add an authenticator code before it continues; off by default, and moot while password sign-in is off.

**Session**:
A browser's signed-in state for one person; a session ends after 30 days without use, and is re-checked every 30 minutes of use, or up to 5 minutes sooner while a page is open. An open page's live updates alone are no use of it. While the provider's groups are the Team source, a session from the sign-in provider also ends 24 hours after its person's groups were last read, and one from a password ends at its next Re-check, unless it is a workspace admin's and the provider fails.
_Avoid_: Login (for the state; "sign in" is the act)

**Sign-in method**:
How a session's person signed in: with a password, through the sign-in provider or with an Admin sign-in link. The session keeps it, and so does an Agent connection allowed from that session. A session with no record of it counts as a password one.
_Avoid_: Authentication type

**Re-check**:
The silent check, 30 minutes after the last one or, by an open page's live updates, up to 5 minutes sooner, that a session's person is still active, that no Password reset came after the sign-in, that password sign-in is not off when the session came from a password and, for a provider session, that the sign-in provider still honours it and its person is on an Allowed email domain; while the provider's groups are the Team source, it also sets the person's roles from the groups the provider sends again, and fails when it sends another person's or none for 24 hours, and for a password session unless its person is a workspace admin and the provider fails. A failed re-check ends the session, makes the browser's Push device quiet and sends the member to sign-in, from an open page also without a click. There is no idle sign-out short of the session's 30 days.

**Deactivated person**:
A person a workspace admin turned off: they can no longer sign in or act as a workspace admin from that moment, and their sessions end at the next re-check, within 30 minutes; their work and history stay.
_Avoid_: Disabled, suspended, deleted, offboarded

**Sign-in provider**:
The one outside service an organisation may connect so its people sign in to Hasana with their existing accounts; without one, people sign in with a Hasana password.
_Avoid_: SSO, identity provider, IdP

**Allowed email domain**:
A domain, such as example.com, whose verified emails may sign in through the sign-in provider; a workspace admin lists at least one, and no list that would let no workspace admin sign in. The email the provider last gave for a person counts, not the one they joined with. When a domain is removed, the provider sessions and Agent connections of people on it end at their next Re-check, within 30 minutes; their work stays, and they can sign in again once the domain is back. Sessions from a password or an Admin sign-in link, and agents allowed from them, go on.

**Admin sign-in link**:
A one-time link that whoever runs an install prints on the server to sign a workspace admin in when the sign-in provider has failed; it expires unused after an hour, and the session it starts goes on while password sign-in is off and while the provider's groups are the Team source.

**Invite**:
A workspace admin's email or link that lets one named person create a password account; it expires unused after 7 days, its link works only while the admin who last sent it is an active workspace admin, and none is sent or accepted while password sign-in is off. While the provider's groups are the Team source an accepted invite saves the password, and the person signs in through the provider.

## Teams

**Team**:
A group of people that owns work; a person may belong to several teams, all equal, with a role in each. A workspace admin may delete one for good only while it has no sub-teams, projects, portfolios, Goals or Project templates, no tasks assigned to it, open or closed, no reviews or decisions ever asked of it and no Review rules naming it, and nothing of it is Deleted.
_Avoid_: Home team, group (a group is the sign-in provider's)

**Team source**:
Where a workspace's team memberships and roles come from: managed in Hasana by default, or the sign-in provider's groups through a group mapping, read at every provider sign-in and Re-check; one per workspace. When the groups become the source, a session or Agent connection from the provider that is already open goes on only if its next re-check reads them; otherwise its person is signed out, or the agent ends, within 30 minutes. So does one from a password, unless it is a workspace admin's and the provider fails.

**Group mapping**:
A workspace admin's rule that members of one sign-in provider group hold a given role in a given team, or are workspace admins.

**Sub-team**:
A team placed under exactly one other team, its parent; teams nest to any depth, and a sub-team's members are not members of its parent.

**Retired team**:
A team a workspace admin has taken out of use once nothing in it was open: it leaves every picker, takes no new work and shows no more among its people's teams, while they stay in it and its history, links and access stay whole. An admin can bring it back.
_Avoid_: Archived team, deleted team

**Parent lead**:
The lead of a team, acting as lead of every team below it.

**Dispatcher**:
A person who triages a team's intake and assigns its members on the lead's behalf, in that team and every team below it.

**Guest**:
A role in a team whose holder sees and comments on that team's tasks shared with them and may request work, but is never assigned and never reviews; assigns only as a lead or Dispatcher of a team above.

**Departure**:
A person leaving a team: removed from it, by hand or through the group mapping, or deactivated, which leaves every team. A change of role is not one.
_Avoid_: Offboarding, leaver event

**Needs reassignment**:
An open task whose assignee has made a Departure from its Assignee team. It stays assigned and is flagged, wherever it is listed and apart from the Intake on its team's Intake page, until it is reassigned or sent to another team, closed, or the person is back in the team; one reopened later is flagged again. A Departure that leaves such tasks tells the team's own lead and Dispatchers once, apart from whoever caused it, and while the team has no lead but the one leaving, the leads of the nearest team above with one.
_Avoid_: Orphaned task, unassigned (it keeps its assignee)

**Lead-only team**:
A team in which only its lead and Dispatchers, and those of teams above it, assign its tasks, not every member.

**Assignee team**:
The team a task is assigned to; its rules say who assigns the task, and until a task has one the owning project's team's rules do. A closed task is given only to a person of that team, until it is reopened. Its lead and Dispatchers, and the assignee, may change the task and its subtasks, beside those who work on the owning team's projects, but not the projects it lives in.

**Recent assignees**:
Up to five other people someone last assigned tasks to, themselves or through their agent, and may assign the open task to; the assignee picker lists them latest on top, below Unassigned and the person themselves, and the Accept dialog the same way with only people of the task's team. Worked out from the Activity history, so an assignment to a team or one that only suggested a person never counts.

**Intake**:
A team's queue of open tasks assigned to the team with no person yet; anyone can read it, without the tasks they could not otherwise see, and a team's Intake page also lists every team below it. A task landing in it tells that team's own lead and Dispatchers, or, while the team has neither, the leads of the nearest team above with one; with none anywhere above nobody is told and the task waits. Its assignee may return a task to it with a note. The page also lists, apart, the tasks of those teams that need reassignment. Its team may have Rules; an item one takes at once sends no landing notice.

**Forward**:
Moving an intake item to another team's intake, keeping its requester.
_Avoid_: Hand-off (that is an assignee passing their task to another team)

**Hand-off**:
An assignee passing their open task to another team, which adds them to the task's Request chain; the task waits in that team's Intake. Any assignee may, in a Lead-only team too. An assignee who assigns another team or one of its people hands off as well, and there a person they may assign directly gets the task at once.
_Avoid_: Forward (that moves an Intake item nobody is assigned), Return (that keeps the team)

**Triage**:
What a team's lead or Dispatcher does with an Intake item: assign a member, Ask requester, Decline, Merge as duplicate or Forward. A member of a team that is not Lead-only may send an item to another team too, but gives it to nobody; they take one by a Claim.

**Ask requester**:
Asking an Intake item's Requester a question, kept as a comment on the task, which stays in the Intake. The question is unanswered, and the task waits on the Requester, until the Requester comments on it or the task closes; a deactivated Requester is not waited on, asking oneself waits on nobody, and assigning the task to its Requester ends the wait. The answer is told to the assignee and whoever asked. A task without a Requester, such as an Outside request, cannot be asked about. An Intake's Rule may ask too; a Rule's comment is never the answer.

**Decline**:
Turning an Intake item down with a reason; the task becomes Rejected and its Requester is told, once any offer to undo it closes.
_Avoid_: Decline to review (that is a reviewer's answer)

**Merge as duplicate**:
Closing an Intake item as Rejected because another task asks for the same work; each task's Activity history names the other. The duplicate's Likes are added to the task that stays, each person counted once.

**Claim**:
A member taking an Intake item of their own team for themselves, while the team allows claiming.
_Avoid_: Pick up, self-assign

**Suggested assignee**:
A person in another team named when assigning that team, or asked for by someone who may not assign them directly; the team's lead or dispatcher decides whether to assign them.

**Triage target**:
How many Working days a team aims to triage an Intake item within, 2 working days by default, set by its lead in the Team policies panel; items waiting longer are flagged there and one reminder goes to the team's own lead and Dispatchers (or the nearest ancestor lead if it has none).

**Form**:
A set of questions that belongs to one project and turns each submission into a task there, or, filled in when a team is assigned, puts its answers on the task at hand. The owning team's lead and Dispatchers, and those of teams above, make, change, open and close it; while open, everyone in the organisation may send it, and anyone with its link while it is a Public form. Its answers fill the task's name, description, Custom fields, Requested date, Attachments and Tags, and those that fill nothing go into the description. Of several answers to one field or to the opening of the description, the first fills it and the others go into the description as well, as do all answers to a field that is off the project's list, until it is put back. The name comes from one required question, or from a **name pattern**: answers, the sender's name and the Form's name put together, the Form's name alone when nothing is left. In a Private project what fills a field is written into the description too, so that the sender can read it. A question or heading may show only for some answers to one choice or yes or no question above it, and an answer to a question that does not show is dropped. It assigns its own team's Intake to start with, another team's Intake or nobody, never a person. It names one section of the project or none, and one single choice or yes or no question may pick the section instead, an option without one leaving it to the Form's own. When it assigns nobody, the owning team's lead and Dispatchers are told of each task in Activity, or the nearest lead above when the team has none. Each task remembers the Forms that made it or were filled in on it, so that a Filter can find it by them. A Deleted one takes no answers at its link, and restored it has the same link and state.
_Avoid_: Intake form (a Form a team offers is still a Form), survey, template

**Public form**:
A Form open to anyone with its link, without an account, while the organisation setting allows it; it sends its tasks only to its own team's Intake or to nobody. People signed in fill it in as themselves.
_Avoid_: Portal, external form, Public project (that is about who reads a project)

**Outside request**:
A task sent through a Public form by someone without an account, marked Outside for good. It has no Requester until someone inside sends it to another team, the name and email its sender typed are ordinary text in its description, and Hasana tells its sender nothing.
_Avoid_: Guest request (a Guest has an account), anonymous task, external ticket

**Offered form**:
A Form of a team's own project, sending to that team's Intake, that its lead or Dispatchers, or those of teams above, show as one of the team's request types: on its Intake page, on the page of every team's Offered forms, and to whoever assigns the team.
_Avoid_: Request type (on its own), team form

**Form requirement**:
A Team policy, off by default, under which someone outside the team, or an Agent, assigns it a task only by filling in one of its Offered forms. The team's own people and those leading or dispatching above, Hand-offs, Forwards, Rules, other teams' Forms and Repeats go through without one, and it has no effect while the team offers no open Form.
_Avoid_: Intake form required

**Rule**:
Something a project, a team's Intake or a person's My Tasks does by itself: one trigger, optional conditions written as a Filter, and one or more actions in order. A project's rule acts as the project, with the rights of a plain member of its owning team and, on that team's own tasks, the right to change the Due date and Start date; an Intake's acts as a Dispatcher of its team; a person's only moves tasks among their own My Tasks sections. No rule asks for or answers a Review. Its changes show as made by the rule, and it never runs again because of its own change. A trigger is something that happens to a task, or a day counted from its Due date, Start date or Requested date. A rule that starts from a date runs once per task and date, early in the day in the organisation's time zone and on open tasks only: a moved date can start it again, a day missed while the install was down is caught up once, and a day that passed while the rule was off, the project completed, the task closed or not yet in the project stays quiet. One counted from the Due date waits while that date is paused. Its conditions are checked once, after the change and before its first action, against the task as the Rules before it left it, and cannot name "Me". It may run on subtasks, and be set off by other Rules, only when its switches for these are on; both start off. A subtask added to the project itself always counts, and a Rule never runs again through a chain of Rules that it is part of; after one change, other Rules set one Rule off at most five times for a task.
_Avoid_: Automation, workflow, Review rules (what a project says about its reviews), Approval rule

**Rule run**:
One time a Rule ran on a task: when, what set it off, and which actions were done or skipped and why. When other Rules start a rule on a task a sixth time after one change, it does nothing and one stopped run says so, however many more starts follow; as its latest run it marks the rule in the list until a later run goes through; the rule itself goes on, unlike one that Needs fixing. A change that missed the rule's conditions is no run. Kept for 30 days on the rule; whoever may not read the task sees a private task with its actions only numbered. The task's Activity history keeps the changes themselves.
_Avoid_: Execution, log

**Needs fixing**:
The mark on a Rule that names something no longer there, such as a removed Section or a person who left the team. Missing actions are skipped while the rest runs; a missing trigger or condition stops the rule. A stopped rule stays switched on and runs again once fixed. Restoring what was Deleted, or the person coming back, ends it.
_Avoid_: Broken rule, failed rule

## Tasks

**Delivery project**:
A project, owned by one team, whose List view shows every task by default; the kind of project that has an end. It may have a start date and a Target finish, and owns any Milestones. Whoever works on the owning team's projects completes it at any time, its open tasks staying open, by posting a Complete Status update, and reopens it by posting any other status, by editing the completing update to another status or deleting it, or from the project's menu; an agent may also reopen it, and complete it again while its latest update is Complete. Completing and reopening in Hasana are recorded in its Project activity. One completed in Asana arrives completed on its Asana date, with neither a Complete update nor a line in that activity.

**Target finish**:
The day a Delivery project is planned to end, optional, set, changed and cleared in place by whoever works on the owning team's projects, never before the project's start date. The first one ever set is kept through moves and clears and shown as "Was" beside a moved one, as a task's original Due date is, and no reason is asked. The project is late, red in its header, the project lists and Search, once it has passed while the project is not completed. The Project owner and the owning team's own lead (the nearest ancestor lead when it has none) are told once in Activity when it passes, never the person whose change made it passed: again when a moved one passes too, when it is set to a day already passed, and when the project is reopened past it. Nobody is told of one that passed before an import brought the project in, though it shows late, until the project is reopened past it, which tells them as for any other project. An imported Delivery project takes Asana's due date as its first Target finish.
_Avoid_: Project due date

**Milestone**:
A task marked as a point a Delivery project reaches, shown as a diamond, with a date once one is set and never a Start date; any task may be marked one and back by whoever may change it, so long as its owning project is a Delivery project, and it may still be listed in other projects, though a change that would leave a Backlog owning it is refused. A new milestone belongs to the owning project's team without landing in its Intake and may name one of its people; a task marked a milestone keeps its assignment, and one waiting in its team's Intake leaves it to belong to the owning team. Marking drops its Start date, any Due date pause and its Original due date; unmarking makes its date its Due date and Original due date, with no push. It is reached by completing it, a Work review included. Its date is not a Due date commitment: whoever may change the task sets it, it keeps no original, asks no reason, never pauses, a shift moves it without a push, and it is late once passed, when the Project owner (with none, the owning team's own lead and Dispatchers, or the nearest ancestor lead) is told once in Activity, never the person whose change made it passed: again when a moved date passes too, when it is set to a day already passed, and when a reached milestone is reopened past it. A Filter treats its date as a Due date and a passed open milestone as Late, and its Original due date and push conditions never match it. A Delivery project's Overview shows how many of its milestones are reached and lists the latest reached one with the next open ones by date; a Rejected milestone is dropped, neither counted there or in a Status update's progress nor listed.

**Backlog**:
A project, owned by one team, whose List view shows open tasks and those closed within the Backlog completion window by default; the kind of project that never ends.

**Archived project**:
A project, Delivery project or Backlog, that whoever works on the owning team's projects has put away, and may bring back: it leaves the side navigation, the default project list, the team page's project list and project pickers, the filter builder's and the @ menu among them, and shows under the project list's Archived view. It opens and changes as before under an Archived banner, and its tasks still count in My Tasks, Workload and search; it owes no Status update while archived. Archiving and bringing it back are recorded in its Project activity.

**Completion filter**:
The one choice on a project's List, Board, Timeline and Calendar view, and on the Calendar view of My Tasks or a team, of which tasks show by whether they are completed: Incomplete; Incomplete plus completed within a window; Completed only within a window; All. The window is the last N days or since a date. The Timeline and the Calendar view offer All and Incomplete, and show either windowed choice as All.

**Completed task**:
A task whose status is Done, Approved or Rejected. Every other status leaves it open, Changes requested and Review rejected among them: the review is over for the reviewer, but the assignee still has to rework or reject the task.
_Avoid_: Resolved task

**Review path**:
The statuses in which a task can go many ways: In review, Awaiting decision, Changes requested, Review rejected, Approved and Rejected. A task in To do, In progress or Done is on the simple path, between open and Done.

**Completion checkbox**:
The round control on a task's row and beside its name in the Task pane that shows its status by icon, fill and colour. On the simple path one click marks the task Done, or back to To do; on the review path, and on any task with a Work review, it only shows the status, which changes through the review and decision actions. A task's status is set by hand only to To do, In progress or Done, and only while the task has no open review or Decision request, except that Done is also set while only requests that are not Required are open, and withdraws them. A task a review closed as Approved or Rejected is not reopened by hand: asking a new round of its Work review does.

**Done group**:
The view option that gathers every completed task of a project's sections into one group at the end, instead of leaving each in its section.

**Public project**:
A project every person in the workspace may read, with its tasks; the default.
_Avoid_: Open project

**Private project**:
A project only workspace admins, the people who work on its owning team's projects, and its Project members may read, with its tasks; the people who work on a team's projects are its members, leads and Dispatchers and the leads and Dispatchers of every team above it, and guests and the plain members of a team above are not among them. Whoever works on its owning team's projects may change its visibility after creation.
_Avoid_: Hidden project, restricted project

**Project member**:
A person added to a Private project, as it is created or later, by someone who works on its owning team's projects, so that people outside that team may read the project and its tasks; a project member may read but not change it. Whoever may no longer read a project, removed as its member, by a Departure or change of role, by a move of its team, or as it turns Private, also stops being a Required reviewer of it and a Follower in its Task templates; what they follow or review already stays.
_Avoid_: Collaborator, guest (a guest is a team role)

**Portfolio**:
A named collection of projects and other portfolios, created for one team by its lead or a lead above and changed by whoever works on that team's projects; Public or Private as a project is, and workspace admins read every one. A project or portfolio may sit in many portfolios, at any depth but never inside itself, and being listed in one grants nothing on it. Only that team's lead, a lead above or a workspace admin deletes one, which leaves what it lists untouched. Items a reader may not read are left out of its rows and totals and named only in its Access request banner; only its Activity grid counts them, as a number.
_Avoid_: Program, folder

**Portfolio rollup**:
What a nested portfolio's row in its parent sums up for a reader: how many of the projects they may read in it, and in the portfolios they may read below it at any depth, last said On track, At risk and Off track in a Status update, each project counted once, and the latest Target finish among them. On desktop the row opens in place to list what the nested portfolio lists; on a phone it opens the nested portfolio's own page, whose back arrow leads to the portfolio it was opened from.
_Avoid_: Aggregate, totals

**Access request**:
A reader's request, from a portfolio's or a Goal's banner of items they may not read, to be added as a Project member, Portfolio member or Goal member of one of them; the banner names each such item only as a private project, portfolio or goal of its owning team. The request goes to that team's own lead and Dispatchers in Team intake, or while the team has no lead to the leads of the nearest team above with one; the first of them grants or declines it with an optional reason, the requester is told either way, and the others' items show who answered and stop being new. One request per item is open at a time. An open request closes by itself, untold to the requester, once they may read the item another way or it is deleted. Agents neither ask for nor answer one. For an Organisation goal it goes to the workspace admins.
_Avoid_: Share request, permission request

**Portfolio member**:
A person added to a portfolio by whoever may change it, so that while it is Private people outside its owning team may read it, as a Project member reads a Private project; a portfolio member may read but not change it, and reads none of the projects in it by that alone.
_Avoid_: Portfolio viewer, collaborator

**Portfolio field**:
A Text, Number or Dropdown field that belongs to one portfolio, with a value per project or portfolio in it set by whoever may change the portfolio, who also creates, renames, reorders and deletes the fields; the same project may hold different values in different portfolios. It is a column of the portfolio's table after its Portfolio columns, two fields of one portfolio cannot share a name, case ignored, and taking an item out of the portfolio drops its values there.
_Avoid_: Custom field (that belongs to a project and is valued per task)

**Goal**:
A result aimed for in a period, belonging to one team, or to none as an Organisation goal; Public or Private as a portfolio is. A team's goal is made by its lead or a lead above and changed by whoever works on that team's projects. Goals nest to any depth, a goal may sit under several, never in a circle (when the person may not read every goal of any circle it would close, the refusal names no circle), and whoever may change a goal connects the goals, projects and portfolios they can read to it, which grants nothing on them; each connected item has a weight, a whole number from 1 to 100 and 1 at first, which whoever may change the goal and read the item sets. It closes as Achieved, Partly achieved, Missed or Dropped, and may be reopened; an open one whose period has ended is overdue. Its team's lead, a lead above or a workspace admin deletes it; an Organisation goal, a workspace admin or a lead of a team with no team above. Its sub-goals stay.
_Avoid_: Objective, key result, OKR, target

**Organisation goal**:
A Goal no team owns, made and changed by workspace admins and the leads of teams with no team above them; its Goal owner, when neither, only posts its Status updates and sets its current value.
_Avoid_: Company goal

**Goal owner**:
The one person a Goal may name as answerable for it, reminded of its Status updates and of its period ending, and told when someone else closes, reopens or deletes it, its maker by default: someone who works on the team's projects, or for an Organisation goal any active member, lead or Dispatcher of a team or a workspace admin. Leaving that group clears it.

**Goal period**:
The year, half, quarter or custom dates a Goal runs for; every goal has one. Years start in the month an organisation setting names, January by default, and changing it moves no existing goal. A named period is written with its year, Q1 2027, or with both years, Q1 2026/27, when the goal year does not start in January.
_Avoid_: Time period, cycle

**Goal progress**:
How far a Goal is, measured one way: by hand as a percentage or a number with a unit, from its sub-goals, or from the Milestones reached in its Delivery projects; or not at all. It is the same for every reader, private items counted, and stands still once the goal is closed. By hand it runs from a starting value to a target, which may be below it, and may pass the target: 120%. Whoever may change the goal, and an Organisation goal's Goal owner, sets the current value, and each is kept on the progress line with who and when. Changing the way or the unit starts a new line at the starting value, and the values before it stay readable as earlier values; changing only the starting value or the target keeps the line. Whoever may set the value may remove any value, of which no record is kept.
_Avoid_: Metric, score

**Goal activity**:
A Goal's record of its own changes, shown on its page newest first, the latest 10 with Show all, to whoever may read the goal: made, closed, reopened, deleted and restored, Status updates posted and deleted, its name, description, Goal owner, Goal period, way of measuring, unit, starting value, target, Visibility and Status cadence changed, and items connected, disconnected or reweighted, each with who and when. Values set by hand are kept on its progress line instead.
_Avoid_: Goal log, goal history

**Goal member**:
A person added to a Private goal by whoever may change it, so that they may read it; a goal member may not change it, and reads nothing connected to it by that alone.

**Portfolio column**:
A column of a portfolio's table beside each item's name and summary, shown or hidden for every reader by whoever may change the portfolio: owning team, Project owner, milestones reached, late tasks and last Status update to begin with; start date, next milestone and tasks Waiting in Intake when turned on. It counts only what the reader may read. On a phone each item is a card in place of a row, which keeps the order of the columns: Project owner, milestones reached, late tasks and start date show with its summary, the other columns and the Portfolio fields fold under More fields, and columns that never apply to its kind are left out.
_Avoid_: Portfolio field (that holds a value people set)

**Project headline**:
The one line that sums up a project in a portfolio's row and heads its Overview: a Delivery project's task progress, latest Status update and Target finish, red when late, which the Overview shows as its editable dates; a Backlog's Backlog health: its open tasks, tasks completed in the Backlog completion window and its oldest open task's age, with its name to a reader who may read it. A portfolio hides completed Delivery projects behind Show completed.
_Avoid_: Project summary, project card

**Project owner**:
The one person a project may name as answerable for its Status updates, its creator by default; whoever works on the owning team's projects names them from among those people, and a Departure that takes them out of that group clears it. An imported project's is its Asana owner when they are one of those people as the project arrives, else nobody, which the Import report lists. A Delivery project with no owner sends its Status update reminders to those its Status late notice goes to.
_Avoid_: Project lead, project manager

**Status update**:
A Delivery project's report of how it is going, posted by whoever works on the owning team's projects: one of On track, At risk, Off track, On hold, Complete or Dropped, a title, two Rich text parts (current progress and what's next), and the project's task and milestone progress frozen as it was when posted. Whoever may post one edits or deletes any of them; an edit keeps the frozen progress and posting date and shows the update as Edited. Whoever may read the project reads its updates and comments on them; deleting an update deletes its comments. A Delivery project completes only with a Complete update, though one completed in Asana arrives completed without any, and posting any other status reopens a completed one. An update imported from Asana says so, keeps Asana's author and posting time, has no frozen progress and arrives without completing or reopening its project (see Imported status update). Editing or deleting updates reopens a project completed in Hasana once its latest is no longer a Complete one, and never one completed in Asana. A Backlog posts none and shows its Backlog health instead. A Goal posts them too, with On track, At risk or Off track while open and Achieved, Partly achieved, Missed or Dropped to close, its Goal progress frozen in place of tasks and milestones, and no comments.
_Avoid_: Status report, check-in

**Status cadence**:
How often a Delivery project owes a Status update: weekly, every 2 weeks (the default), monthly or off, in calendar weeks and months, chosen per project by whoever works on the owning team's projects. An update is due on the last Working day of each period, any update posted in the period counting, and the Project owner (with no Project owner, the owning team's own lead and Dispatchers, or the nearest ancestor lead if it has no lead) is reminded in the Inbox from the start of that day in the organisation's time zone, until the update is posted, even while the project is Status late; the period in which a project is created or its cadence is chosen owes nothing, so its first update is due at the end of the next period. Every 2 weeks counts fortnights from the week the cadence was set. A last status of On hold or Dropped stops the cadence until a later update, and so does a last Complete that came from Asana, unless the project was reopened in Hasana. A completed or archived project owes nothing, and reopening it or bringing it back starts its cadence over as for a new project: the period it happens in owes nothing. A Goal has one too, monthly by default, with quarterly as a further choice; closing the goal stops it, and a missed update is never marked late.

**Status late**:
A Delivery project whose Status update is past its due day: its last status still shows, with its date and a late mark, wherever the project's status shows, until an update is posted, even if its Status cadence changes meanwhile (the new cadence applies from that update on), and the owning team's own lead and Dispatchers (or the nearest ancestor lead if it has none) are told once.

**Backlog health**:
What a Backlog shows in place of a Status update, counted live as plain numbers with no threshold or colour: its open tasks, subtasks not counted; the age of its oldest open task, counted from creation; and how many tasks it completed within the Backlog completion window. It counts every one of the Backlog's tasks whatever the reader may read, so everyone sees the same numbers, and an oldest task the reader may not read shows its age without its name or a link.

**Overview**:
A project's tab that says what the project is and how it stands, read by whoever may read the project: its Project description, Project roles, Key resources, Project members when Private, the portfolios it sits in that the reader may read, its counts of tasks Waiting in Intake (open ones in a team's Intake), In review (a review status other than Awaiting decision) and Awaiting decision, each only of tasks the reader may read and linking to the project's List with that filter, its Sections widget, the Goals it is connected to that the reader may read, its Activity grid, its latest Decisions and its Project activity; it is headed by its Project headline, and a Delivery project adds its Milestones and Status updates. Whoever may save the project's default view may make Overview the tab the project opens on.
_Avoid_: Project home, project brief

**Project activity**:
A project's record of its own changes, shown on its Overview newest first, the latest 10 with Show all, to whoever may read the project: its dates moved, completed and reopened, Status updates posted and deleted, milestones marked, unmarked, moved and reached, Project owner, Project roles, Project description and Key resources changed, Status cadence, Shift mode, Visibility and Review rules changed, Recorded decisions recorded, withdrawn, reinstated and superseded, Forms made, changed, opened, opened to anyone, closed, offered, given a new link, deleted and restored, and Rules made, changed, switched on or off and deleted, each with who and when. A Goal has its Goal activity; portfolios, templates and teams keep no such record.
_Avoid_: Project log, project feed

**Project description**:
Rich text on a project's Overview saying what the project is for, changed by whoever works on the owning team's projects; its changes are kept as a task description's are. It saves itself, as a task's description does.
_Avoid_: Project brief

**Project role**:
A person named on a project's Overview with a label of free text, such as "Designer", at most one per person and the Project owner's always first; whoever works on the owning team's projects names anyone who may read the project, and the role goes, recorded in the Project activity, when that person may no longer read it. A role grants nothing and tells nobody.
_Avoid_: Project member (that grants reading a Private project), project team

**Key resource**:
An Attachment on a project, shown on its Overview, added and taken off by whoever works on the owning team's projects and read by whoever may read the project. It is under the Attachment rules; search does not look in it.
_Avoid_: Project file, project link

**Project settings**:
A project's page, opened from its More actions menu, holding its Review rules, Custom fields and Tags, Status cadence, Visibility and Delete; every reader of the project opens it and changes only what their own rights allow. What a project shows, such as its name, dates, Project owner and Project members, is changed where it shows.
_Avoid_: Project options

**Project template**:
A team's saved setup for new projects of one kind, Delivery project or Backlog, holding sections, Custom fields, Tags, views, settings, forms, rules, task templates and role labels but never tasks; Public or Private as a project is, and changed by whoever works on the owning team's projects. Whoever uses it names who fills each role, and a project made from it keeps no tie to it.
_Avoid_: Blueprint, project copy

**Template role**:
A label in a project template, such as "Designer", that is filled with a person or a team, or skipped, each time the template is used. A person who fills it becomes that Project role, and the template's rules, forms and task templates that name the role get that person or team.
_Avoid_: Project role (that is a person on a real project), placeholder

**Pinned project**:
A project a person keeps in their own menu, under Work; a pin is theirs alone and gives no rights.
_Avoid_: Favourite, starred project

**Visibility**:
The one check of whether a person may read an item, reused by every view, search, attachment, Inbox and agent path; an item a person may not read is shown to them as if it did not exist, except as a private item of its kind in a Mention or a portfolio's or a Goal's Access request banner, and as a bare number in an Activity grid, in Team numbers, at the end of the Projects and Upcoming deadlines Widgets, where a Project template names portfolios and where a Task template lists projects. A task is read through any project that lists it, and by its Requester, assignee and its Assignee team's lead and Dispatchers, who read its subtasks at any depth too but see nothing else of the project; and by its Followers, who read its subtasks at any depth and its parent tasks up to the top, and nothing else of those parents or their projects. A task's reviewers read it and its subtasks in the same way while the current round of a deliverable they are asked about is not cancelled or ended by hand, and get no right to change it. The decider of a Decision request reads them in that way from being asked until the request is withdrawn. While a team review or team Decision request is unrouted, that team's leads and Dispatchers (and those of teams above) read the task and its subtasks in the same way.

**Section**:
A named group of a project's tasks, or of a task's subtasks, kept in an order that whoever may change the project or the task sets; what sits in no section is listed first. Removing a section moves what it holds to no section, after what is already there. A task's section in a project is part of its Home. Each person may fold a project's sections in the List, for themselves alone; a folded one opens by itself while a Filter finds something in it.

**Section progress**:
How far a project's section has come, shown on its heading in List, Board and Timeline: how many of the tasks listed in it are Completed tasks, Rejected ones and Milestones included, subtasks left out. It always speaks of the whole section, whatever a Filter or the Completion filter hides; a Filter only adds how many tasks show. A Backlog's sections show instead their open tasks and those completed within the Backlog completion window. Tasks in no section have none.
_Avoid_: Completion rate, percentage

**Sections widget**:
The part of a project's Overview with a bar for each named section, split into completed, in review, awaiting decision, late and other open tasks, each task in one part and a late one always in late; a part opens the List on the tasks it counts. In a Backlog the completed part covers only the Backlog completion window.
_Avoid_: Widget on its own (that is a part of the Home page), Dashboard

**Home**:
A project, and optionally a section of it, that a task is listed in; a task has one or more Homes, so a Backlog task can also join a Delivery project, and its owning project's team keeps the rights over it while every Home's project lists it. A subtask, at any depth, inherits the Homes of its parent without being listed there itself, and can be added to other projects, which then list it. A Form filled in on an existing task adds the Form's project as a Home, whether or not its sender may change that project.
_Avoid_: Multi-homing, location

**Custom field**:
A named field of kind Text, Number or Dropdown, with its options for a Dropdown, that belongs to one project and whose value is set per task; whoever may change the project creates, clones, renames, reorders and takes fields off its list, and two fields of one project cannot share a name, case ignored. A task shows the listed fields of the Homes its reader may read, a subtask, whose Homes include its parent's, with its own values, and a value is kept while its field is off the list or its project no longer lists the task.
_Avoid_: Property, attribute

**Tag**:
A label with one of a fixed set of colours that people put on tasks: one for the whole workspace, matched by name without regard to case, and offered by the projects that list it. Adding a name lists the Tag that already has it, else makes one in the colour that project's Tags use least. Whoever may change a project adds Tags to its list and takes them off, and whoever may change any project listing a Tag renames and recolours it everywhere. A task picks from the lists of the Homes its reader may read and shows a Tag only while one of them lists it; the task keeps a hidden Tag, which returns with the listing or the Home.
_Avoid_: Label, Mention

**Board**:
A project's view beside the List with each section a column of task cards; a card moves to another section or position by dragging; the List moves the same tasks by their handles, by dragging or with the arrow keys.
_Avoid_: Kanban

**Timeline**:
A Delivery project's view of its dated tasks on a calendar that runs left to right in every language: each a bar from its start date to its Due date, or on its Due date alone, under its section, and each Milestone a diamond, with lines for today, the project's start date, the Target finish and, once that moved, the first Target finish. It shows days, weeks or months, shades the organisation's non-working days and ignores the view's sort. A task of the project that has subtasks shows how many, dated or not, counting neither those the project lists itself nor, while the Timeline shows only Incomplete tasks, completed ones; a click on the count expands them under it, one level down, or folds them. Expanded, it shows them whatever the view's Filter says of them, as the List does. The dated subtasks of a task with no Due date stand in its place among the bars and name it. Whoever works on the owning team's projects does so for everyone, and any other reader on their own screen alone, until they leave the Timeline. Tasks with no Due date, expanded subtasks among them, wait in the Unscheduled panel beside it, or below it where panes cover the page. On a screen wide enough for panes beside the page, whoever may change a task's dates drags its bar to move them by whole days, or an edge to change its Start date or Due date alone, each drop a Date change; another bar stays still and says why: who may change its dates, that its task is closed or belongs to another project, or that it reaches more than three years from today. There too, whoever may change a task's dates drags it from the Unscheduled panel onto a day to give it that Due date and no Start date, once the team has committed to one that waits in its Intake, and whoever works on the owning team's projects drags the project's start date and Target finish by their names in the header, under the rules those dates have elsewhere. A line joins the bars of a Dependency's two tasks at the ends its type ties: grey while their dates fit, red while they break it and both tasks are open, and standing out while either task's pane is open. Drawing from the dot at a bar's end onto another bar makes that task wait on the first, finish to start, with the shifts and the undo of any other Dependency, and a click on a line changes its type or removes it. Dated tasks of other projects that block one shown, where the reader may read them, stand as dashed bars, with no dot and no dragging, in a last group, "Outside this project", each with the name of the project whose page shows it to the reader, or none when they may read no project it is in, and an open task that waits on an open Private task has a lock. On an extra-wide screen a grid beside it lists the same tasks. On a phone it is a read-only agenda instead: the weeks that have tasks, in order, each task in every week it runs with its dates, a small bar on its days of that week and a flag while it is open and its dates break a Dependency on an open task it waits on that the reader may read, then the Unscheduled tasks, Intake items among them. It lists the subtasks expanded on the Timeline with the name of their task, and expands and folds none. It draws no dependencies, a tap anywhere on a task opens the Task pane, and dates change there. A task that itself runs for longer than three years skips the weeks more than three years from today, but for those it starts and is due in.
_Avoid_: Gantt, roadmap, Calendar view (that lays tasks on a month or a week)

**Calendar view**:
A layout of a Delivery project, a Backlog or My Tasks, and a page of a team, that places tasks on the days of a month or a week, one with a Start date as a bar up to its Due date. My Tasks' also shows the reviews and decisions the member owes on their own dates. A team's shows the tasks assigned to it or to a team below it, in any project; anyone may open it and sees only the tasks they may read. On a project's, on a screen wide enough for panes beside the page, whoever may change a task's dates drags it to another day, which moves its Start date and Due date together as a Date change; holding it at an edge or over previous or next turns the page. A closed task, one another project owns and one whose dates the reader may not change stay still and say why. When the task's dates changed during the drag, they stay as they now are and the drop is refused. Tasks with no Due date wait in an Unscheduled panel, closed at first, and one dropped on a day gets that Due date and no Start date, once the team has committed to one that waits in its Intake. A + on each day adds a task due then and assigned to whoever adds it, for those who may assign themselves in the owning team. On a phone nothing is dragged or added: the day chosen lists its tasks, then those with no Due date.
_Avoid_: Schedule, agenda, Working calendar (that counts Working days)

**Named view**:
A page's layout, Filter, sort and grouping saved under a name and picked from the view menu beside the page's layout tabs. A project's, an Intake's or a team calendar's named views are shared: every reader of the page sees them, and whoever may save the page's default creates, changes, renames and deletes them and marks any one as the default; "Me" in one means each viewer. My Tasks' named views are personal: only their owner sees them, and they have no link. A link to a shared named view opens its latest version, and once it is deleted opens the page's default with a notice. Names are unique on a page, letter case ignored; the menu lists the default first and the rest alphabetically. Marking another view the default leaves the old default as a Named view, and deleting the default leaves the page with none, which then opens as an unfiltered List. Picking another layout tab keeps the view's Filter, sort and grouping and shows the page as differing from the view, with Reset to view. The Inbox has none. One that holds the Calendar view also holds month or week, and opens on today. My Tasks' views also keep its sort, and share the member's one set of My Tasks sections.
_Avoid_: Saved view, custom view, tab (a tab is a layout)

**Subtask**:
A task under another task, owned by the project that owns its parent and following it when that changes, in one of its parent's sections or in none, and kept there in an order its editors change. A task's row unfolded in the List follows that order without the section names.

**Quick add**:
Capturing a To do task in a project's List, Board or Timeline by typing its name alone and submitting; on a day of its Calendar view the task is also due then and assigned to whoever adds it.

**Task pane**:
The panel beside the List, the Board, the Timeline, the Calendar view or the Inbox that shows one task's name, status, Homes, Custom fields, Tags, Followers, Rich text description, subtasks, Comments and Activity history and where they are changed; its name stays at the top and its comment box at the bottom, and each person sets its width; opened by clicking the task's row, card, bar, place in an Unscheduled panel or Inbox item, with the name selected when the click lands on the name, except in the Timeline's agenda on a phone. Creating a task from the Command palette opens it with only a name and a project, and the task exists once it is named.

**Selection**:
The tasks, at most 100, that a person has picked on a List, a Board, My Tasks, an Intake page or in search results to change together. A change happens to all of them or to none: each task keeps its own rights and rules, one refusal stops the change, and a task that already has the value is left as it is. It ends when the person moves on and is never saved. In the Inbox a selection holds items, not their tasks, and only archives, snoozes or moves them back.
_Avoid_: Multi-select, bulk edit, batch

**Rich text**:
Text with formatting, such as a task's description, written in an editor that shows it formatted, stored as CommonMark Markdown with tables and strikethrough and shown as HTML the server renders; raw HTML in it is shown as text, as is a table whose short rows would need too many empty cells, a text nested too deep, or so tangled that reading it takes too much work, shows as typed, with only its Mentions and files in place, a checklist becomes a plain list, the first 100 code blocks of a text that name their language show in colours, and only https, http, mailto and Hasana links stay links (ADR 0012). Each part of it runs right to left when at least 40 percent of its words do, whichever language it starts with. A picture in it is small, medium (unless said otherwise) or full, and an audio file shows as a small player; only a task's description and its Comments take them.
_Avoid_: HTML description, Formatted text

**Mention**:
A link in Rich text that names a person, task, team or project by id (`hasana:person/42`, `hasana:task/118`, `hasana:team/3`, `hasana:project/7`) and shows the item's current name wherever the text is read; one to an item the reader may not read, or that no longer exists, shows as a private item of its kind ("Private task"), never as the text written in brackets. A Mention of a person new to a description, a Comment, or the words of a Verdict or Decision makes that person a Follower, but for a writer who may not follow the task by themselves (see Follower): when it is posted, or for a description once its writer leaves it. One of a task new to a description or Comment relates that task then too (see Related task). Names are not stored: the text holds only the address (a text nested too deep or too tangled to read keeps the names typed in links by reference), and the editor shows each by its current name, or as "Private task" and the like. A portfolio is a target too (`hasana:portfolio/2`). It is found by typing @, among what the writer may read: before a name is typed, the people on the task and what the writer's Comments mentioned last; then the best match first, with closed tasks last. The menu says when a Mention would let a person into the task. The pasted address of a task, project, team or portfolio the writer may read becomes a Mention too. Clicking one opens the page of its item, a person's being their Person page.
_Avoid_: Tag, @-name

**Comment**:
Rich text a person writes on a task that anyone who can read the task may add, with Attachments, which may stand in place of words; its Mentions are recorded when it is saved, and make the people they name Followers, as Follower says; its author can delete and restore it, a workspace admin restores anyone's from the deleted list, and a deleted comment shows only to its author. A comment on a Status update is Rich text that whoever may read the project adds and reads; its author deletes and restores it, a workspace admin restores anyone's from the deleted list, and a deleted one shows only to its author. It takes no Attachments, its Mentions are not recorded and make no Followers, and it tells only the update's author and those it mentions who may read the project. Deleting the update deletes its comments.
_Avoid_: Reply, Note

**Like**:
One person's thumbs up on a task, a Comment on a task or a Status update, given and taken back by whoever may read it, their own included; every reader sees the count and the names. It tells nobody, makes nobody a Follower, leaves no Activity history entry and gives no say in a Review or a Decision.
_Avoid_: Reaction, vote, favourite

**Appreciation**:
A playful celebration, picked from a set of seven, that a person gives a task closed as Done or Approved to thank the assignee it had then; one per person per task, given, changed and taken back by whoever may read the task except its assignee. It plays over the Task pane for its giver and once for that assignee, except for people who ask for reduced motion, then stays in the pane as a sticker with its giver's name, also when the task is reopened. The assignee is told in Activity, in-app only, by one item per task that names every giver. In Arabic: شكر.
_Avoid_: Like (that is the thumbs up), kudos, celebration (that is the animation it plays), badge (it shows as a sticker)

**Activity history**:
A task's record of its changes: who created, renamed, described, moved to a status, assigned, added a subtask or changed the subtasks' sections, put an attachment on the task or on a Review round or took one off (a comment's show with the comment), deleted or restored it or a subtask (on the parent), restored an attachment, set its start date, added or removed a dependency or a related task (each on both tasks), marked it a milestone or moved a milestone's date, linked it to a Recorded decision, set or stopped its Repeat or made its next copy, and when. Someone who reads the task only by following one below it sees no entry about a subtask they may not read, nor about one that is deleted. An Undo erases the entries and pushes the change made. It shows in one line of time with the Comments, oldest first: either all of it, or only its creation, assignments, hand-offs, Forwards, Declines, merges into another task, its deletion and restore, cancelled review requests, withdrawn Decision requests and status changes; or only the back-and-forth of its reviews: rounds with their attachments, verdicts, decisions and changed, cancelled or withdrawn requests. A task under Work review pins where each Deliverable stands above it, and each decided Decision request pins its decision there. Times show relative to now ("3 hours ago") with the exact time in the viewer's browser time zone on hover. A change GitHub made shows as made by GitHub, with the reviews given there. A change a Rule made shows as made by the rule, named only to those who may read its project. The history names the Form that made the task or was filled in on it to whoever may read the Form's project and to whoever sent it, and says "a form" to any other reader; it never names a template.
_Avoid_: Audit log, Change list (that is the organisation setting and team policy record)

**Description change**:
An entry of the Activity history for a task's description, which keeps a Description revision, the description as stored before and after it. Saves by one person in one mode (human or Agent) within 5 minutes of the entry's first save fold into it, keeping the first before-text and the latest after-text and the time of the first save; a save by anyone else, in the other mode or later starts a new entry, and an edit back to the entry's before-text removes it. "View changes" on the entry opens a read-only inline diff the server computes for the reader, with the Markdown marks as written, the unchanged stretches folded into one line the reader opens in place, added and removed line breaks and blank lines shown, and every Mention and inline attachment shown as its current name or, when the reader may not read it or it no longer exists, as a private item. A change with nothing the reader can see says so in one sentence, and "Copy earlier text" puts the whole earlier description, resolved the same way, on the clipboard. Earlier descriptions are not searched, and putting old text back is done by editing the description. Descriptions save themselves as they are typed, and when two people change one at once the last save wins; the other text stays here. A Goal's description keeps the same entries in its Goal activity.
_Avoid_: Version

**Requester**:
The person who asked for a task's work, set when they assign a team, or always the sender of a Form that makes a task, unless it is an Outside request, which has none until someone sends it to another team; reads the task whatever its projects' visibility, follows it and is told when it closes. When a Rule assigns another team to a task that has none, the task's creator becomes it; a task a Rule creates takes the Requester, or else the creator, of the task that set the rule off.
_Avoid_: Review requester (that is the review's Author)

**Requested date**:
The date the Requester needs a task delivered.

**Due date**:
The date a team commits to deliver a task, against which lateness is measured; set by the team on accepting the task, paused while the task waits on reviewers or a decider and nothing is back with the assignee, then moved out by the paused Working days, and changeable by hand by the assignee or the team's lead and dispatchers. A project's Rule may change it too on tasks of the project's owning team or of no team, which counts as a push.
_Avoid_: Committed date (in screens; the requirements use it as a synonym)

**Due date pause**:
The time a task waits on the reviewers of a Work review or the decider of a Decision request, an unrouted team among them, while its Due date stands still and it is not late; optional Deliverables never affect it, and a status set by hand never starts one. It ends when a Deliverable that is not optional is back with the assignee or has nobody left to answer it, or when nobody is waited on. The Due date and Original due date then move out by the paused Working days, at least one unless the request was cancelled, withdrawn or overtaken by a status set by hand, or the Deliverable waited on was removed or made optional, and not at all when the task closes; only the days after a change of the Due date by hand count. While paused the task says who is waited on, after how late its work was submitted, or, when only a Decision request is waited on, after how late it was asked. Every pause and resume is kept with its time. A draft Pull request is back with the assignee; an approved one that must still be merged is waited on.
_Avoid_: Freeze, hold

**Working day**:
A day of the organisation's one work week, in the organisation's time zone; holidays and personal leave still count as working days.

**Original due date**:
The first Due date the team committed to, kept when the Due date is pushed by hand or by a shift so repeated pushes stay visible; it moves only with the time a task waits on reviewers or a decider.

**Push count**:
How many times a person moved a task's Due date later; its Shift pushes count apart how many times a shift did. The task shows both, a filter tests each as a number, and an undone move takes back the pushes it counted.

**Shift pushes**:
How many times a shift moved a task's Due date later, counted apart from its Push count; the task shows it beside the Push count, a filter tests it as a number, and an undone shift takes back the push it counted.

**Date change**:
One move of a task's Start date, Due date or both, with the shifts it made. For five minutes whoever made it may undo it, which erases its activity entries and pushes, its shifts' among them, as if it never happened, unless a date it moved has changed since; a dependency that shifted tasks offers the same undo for those shifts. The app holds its notices until the maker closes the offer to undo or those five minutes end; an agent's move tells at once, and its undo tells of its Due date again but not of the conflicts it left. A held notice of a conflict goes out only when its task is still open and in conflict.
_Avoid_: Reschedule

**Undo**:
Taking back a recent Date change, dependency shift, completing, reopening (a Done task back to To do), Decline or assignment (including "Assign to me", Accept in triage and a Workload drag's reassignment with its dates and shifts; not Claim, Forward, Hand off, Return or Merge as duplicate) within five minutes, by whoever made it, unless something it would put back has changed since. Undo restores every field, follower, Request chain link, Intake place and waiting time, date and shift the change touched and erases its activity entries as if it never happened; the app holds its notices until the offer closes or expires, so an undone change notifies nobody, not even of a new dependency whose shift was undone, though the dependency stays. Undoing a completing or a Decline opens the Review round it ended and the Decision requests it withdrew again with their dates, without asking anyone twice, and lets a Due date pause it ended run on; undoing a reopening makes the task Done again with its earlier completion time. A later move of the status, even one that came back, stops that Undo, while a comment or a new name does not. Completing or declining a repeating task that makes its next copy offers no Undo and tells people at once, and so do closing as Rejected after a review and any other status set by hand. An agent's assignment or status change notifies at once and offers no Undo. Removing a Widget and resetting the Home page offer Undo in the same message, for as long as it shows; undoing a reset is refused once a Widget was changed after it.

**Start date**:
The day a task's work is planned to begin; a task has one only while it has a Due date, and the same people who may change the Due date set it. It falls on or before the Due date, moves back with a Due date moved before it and goes when the Due date goes or the task enters Intake. Lateness is never measured against it, a Due date pause leaves it where it is, and changing it is recorded on the task but is not a push and tells nobody.

**Dependency**:
A link saying one task, the blocked task, waits on another, the blocking task: finish to start unless it names start to start, finish to finish or start to finish. Any two tasks of the workspace may be linked, never in a circle and at most 30 links to one task, by whoever may change either task and read the other. A blocked task may still start and complete, with a warning. A blocking task the reader may not read shows as "Private task" with whether it still blocks. A task counts as Blocked while it is open and a finish to start blocking task of it is still open, the same wait that puts it in Waiting on others, and as Blocking while an open task waits on it that way; neither pauses a Due date. Each completion of a finish to start blocking task is told to the assignee in the Inbox's Waiting on others. A link goes for good when either task is Deleted, and moves to the surviving task when one is merged into another, dropping any that would then circle, link a task to itself or pass 30.
_Avoid_: Blocker (that is the blocking task, not the link)

**Shifting**:
Moving a task's dependents later when its dates move later, as each dependent's owning project's Shift mode chooses: None, Maintain buffer (every gap kept) or Consume buffer (only dependents that would overlap move); a Delivery project starts on Consume buffer, or on None when it was imported, and a Backlog on None, and whoever works on the owning team's projects changes it in Project settings. Moving a task earlier never moves a dependent. Adding or retyping a dependency shifts the blocked task when it now overlaps. A shift counts Working days and keeps each task's length; it never moves a closed task, a task in a Due date pause, a task of a project on None, or one the mover may not read or whose Due date they may not change; such a task keeps its dates and, when it now overlaps, is listed as kept with why, unnamed when the mover may not read it. A shift reaches at most 500 tasks and 50 dependencies in a row, and a move past that is refused. A shifted Due date is a push, whose reason is Hasana's own, not a preset and not removable: shifted by the task moved by hand at the head of the chain (or, for a new dependency, by its blocking task), by whoever moved it; the Original due date stays, the task's Shift pushes rise, not its Push count, and the Requester (and the lead past the Requested date) is told. The assignee of each open task a move leaves in conflict, kept for any reason but being closed, is told once per move in Activity, unless they made it, and so is the assignee of a task moved by hand that the move leaves in conflict with a task it waits on; nobody else is. A new dependency's own blocked task gets one notice, not two: the one saying it now waits on a task that is still open says so in conflict when the dependency leaves their dates in conflict.
_Avoid_: Auto-scheduling

**Related task**:
A task linked to another with no direction and no effect on either: it never blocks, shifts dates or warns, and each lists the other, open ones first by Due date and completed ones last, under a count of those completed. Any two tasks of the workspace may be related, but never a task and its own subtasks at any depth, and at most 100 to one task, by whoever may change either task and read the other. Newly mentioning a task in a saved description or a posted Comment relates it too, when the writer may link the two and they may be related, and otherwise the Mention stays plain; afterwards the link and the Mention live apart, so removing one keeps the other, and a removed link returns only when the task is mentioned anew. A related task the reader may not read shows only as "Private task" and is left out of the count. A link goes for good when either task is Deleted, moves to the surviving task when one is merged into another, and is not kept on a Recurring task's next copy. An Asana import writes each link to an Asana task it brought in, in a description or comment, as a Mention of that task, relating the two when they may be related and recording nothing in their Activity history; a link to a task it did not bring in stays as written.
_Avoid_: Linked task, Relation, Dependency (that blocks)

**Recurring task**:
A task with a Repeat: the first time it is completed, as Done, Approved, Rejected, Declined or Merged as a duplicate, its next copy appears and the Repeat moves to the copy, so the completed task keeps none. The copy starts To do, has the same creator and Requester, is assigned to the same Assignee or Team, landing in the Team's Intake when that person is deactivated, has left the team or became its Guest, starts a new Request chain holding only the Requester and, when it is assigned to a person, lands on top of their Recently assigned without a notice; it sits just above the completed task in each section of its Homes. It carries the Due date its Repeat gives it, its Start date (keeping the gap to the Due date), Requested date, Homes, fields, Tags, Followers, attachments and subtasks at every depth, reopened To do, their Start and Due dates moved by the same number of days as the parent's Due date. It carries no comments, Reviews, Decisions, Dependencies or Related tasks. Accepting a copy from the Intake keeps the Due date its Repeat gave it. A task in review, or returned along its Request chain, makes no copy until it closes. Neither a task above nor one below a Recurring task may have a Repeat; reopening the completed task and completing it again makes no second copy. An Asana import brings a recurring Asana task in as a task with no Repeat.
_Avoid_: Series, occurrence

**Scheduled date**:
The date a Repeat's pattern last gave: the task's Due date when the Repeat is set or its pattern changed, then the date of each copy. Moving the Due date by hand does not move it.

**Repeat**:
The pattern that dates a Recurring task's next copy: every Working day, weekly on chosen days, monthly on the same date, monthly on the same weekday, yearly or custom (every N days, weeks on chosen weekdays, months or years), counted from the Scheduled date, skipping every date up to and including the completion day, so the copy is dated on the next occurrence strictly after the completion day and a task completed early keeps the schedule; or after completion, counted from the completion day. A day 29 to 31 in a shorter month falls on its last day. Dates count in the organisation time zone. A Repeat needs a Due date and is refused on a task without one or on a closed task; clearing the Due date of a repeating task stops its Repeat. Whoever may change the task sets, changes and stops it, and a Requester who first set it changes and stops it even without that right; a stopped Repeat makes no further copy.

**Task template**:
A saved task of one project, with its subtasks at any depth, that new tasks are made from; its Start and Due dates count Working days from the day it is used, 0 being that day. It has a name of its own beside the name of the task it makes, which can be changed each time. Its assignee, and each subtask's, is a person, a team or whoever uses it, given under the usual assignment rules; the task goes to the team's Intake when the user may not assign the person, or that person left the team or is deactivated, and on work for another team its Due date becomes the Requested date and it has no Start date. It and its subtasks also hold Custom field values, Tags, attachments, Followers, dependencies between its subtasks, the milestone mark in a Delivery project, a Repeat where there is a Due date, and other projects the task is listed in; never a section, a review, a comment or a decision. A task made from it has attachments of its own, leaves out a project its user may not add tasks to, a Follower who is deactivated or may not read the template's project, a file still scanning or blocked and a field or Tag no longer on the project's list, and has no Repeat on work for another team; its user is told what was left out, and nobody is told of a subtask whose parent they are given too. Whoever may change the project keeps its task templates, up to 50 with up to 100 subtasks each, and whoever may read the project reads them; an agent only uses them. A task made from one keeps no tie to it, and a template shows who changed it last but has no history. Save as template makes one from a task, which stays as it is: the dates count from its Start date, or from the day it was made when it has none, every subtask comes along as open work, and what the person may not read of the task, such as a private project that lists it, is neither taken nor told. A template can be copied to another project the person may change, which leaves out and names what that project lacks.
_Avoid_: Recurring task (that makes its own next copy), Draft

**Request chain**:
The people a task has passed through by hand-off, from its Requester to its assignee, each hand-off adding the one who made it, also when it goes back to a team already there; Forwards, returns, Claims and assignments inside a team or by someone else than the assignee add nobody. The person just before the assignee decides which Review types the task offers. When a Work review is approved and they, or someone of the team they handed the task off from, are among those who approved, the task returns to them instead of completing, and their hand-off link and every later one close; it goes to that team's Intake when they are deactivated or no longer in it. A task nobody handed off completes on approval as the project says, and answering a Decision request returns nothing. A round approved as it is submitted, by Stale approvals, approves the review anew. Once the review has returned the task, its reviewers may ask a Review type again or change the request, so long as they no longer name themselves; one still waited on, or a Required reviewer, does not change it. Nobody approves their own submission. An assignment by a Rule adds nobody.

**Follower**:
A person who receives a task's updates and reads it, its subtasks at any depth and its parent tasks up to the top whatever its projects' visibility, however they came to follow. Anyone who may read a task can follow it or stop, only for themselves, except that someone who reads it only by following a task below it cannot make themselves its Follower, not by a Mention of themselves either, though another person's Mention does; its Requester, whoever is assigned it and whoever hands it off start following it then, and so does any active person, a guest too, whom a Mention new to a saved description or Comment names, an agent's save as much as a person's. A Mention kept by a later edit, removed again, in a draft, of a team or of a deactivated person makes nobody follow, and deleting the Comment does not unfollow. Being asked to answer a Wizard round does the same as being mentioned. A Rule may add a person too, but never one who stopped following the task. A task made from a Task template starts with the Followers the template holds, but for those who are deactivated or may not read the template's project.
_Avoid_: Collaborator

**Live-update watch**:
A browser's listening, while a project (its Timeline, Calendar view, Overview and Decisions tab included), a task, the list of projects, a team's intake, a project's custom fields, a project's tags, a portfolio, the Goals page, a Goal, a Rule's runs, a team's calendar, a Workload, their own drafts, their own saved searches in the sidebar, their own Inbox, the arrangement of their own Home page or their own My Tasks or Today strip is on its screen, for changes that affect that item, so the screen refetches it; allowed only for an item the person can read, and unrelated to being a Follower.
_Avoid_: Subscription, follow (a Follower is a person who receives a task's updates)

**Agent**:
An AI assistant a person connects to Hasana, acting as that person with their rights; its actions are shown as theirs, marked "[bot]" after their name. Hasana records that an agent did something, not which one. It works through MCP tools that call the same services as the app, so every team and review rule binds it; a Read only connection gets only the tools that read, and the Markdown they return names Mentions and inline attachments as its person may read them now, with a private item's address kept only where they may change the task. It may answer and finish a Wizard round for its person, each such answer marked "[bot]", but gives no verdict and answers no Decision request. It may send Forms, use Task templates and Project templates, and create projects and sections, but it only reads Goals, Rules and My Tasks sections, builds no Form, Rule or template, and sees no Report, Home page, Draft or Private note.
_Avoid_: Bot account (an agent has no account of its own)

**Actor**:
Who makes a change, a task, a comment or a notice: a person, their Agent, or something that is no person, such as GitHub, a Rule or a date that passed. Each has its own rights and is bound by the team, Visibility and review rules those rights meet. What an Actor that is no person did shows under its own name with an icon, never under a person's name or picture; nobody can undo it, and it is never a Requester, an assignee or a Follower.
_Avoid_: User, system user, service account

**Agent client**:
The program that connects as a person's Agent, known by the address of its metadata document or by registering itself; its name is its own claim, which the consent page shows unchecked. A workspace admin blocks one for everyone, which ends its connections and stops new ones, also for a client that returns with the same name, or at a website the blocked one connected from or is described at; a client without a name is called by the host it returns to.
_Avoid_: App, integration

**Agent connection**:
One person's consent for one Agent client to act as them, either Read only or Read and change. It keeps the Sign-in method of the session it was allowed from and is re-checked like that session, so turning password sign-in off ends one that came from a password, as the provider's groups becoming the Team source does unless its person is a workspace admin and the provider fails, removing its person's Allowed email domain ends one from the sign-in provider, and one from the sign-in provider follows its groups and ends 24 hours after they were last read, for itself or for that session, while they are the Team source; it ends after 30 days without a call, ends with its person's deactivation or Password reset, and its person or a workspace admin revokes it at once; its person is told of every new one in the Inbox.
_Avoid_: Grant, token

**Attachment**:
A file or a link to an outside service (such as Google Drive) on a task, comment, Review round, project (a Key resource) or Task template, downloadable by the people who can read what it is on; a file pasted or dropped into a text, or chosen for it, is an attachment too and stays one when it is taken out of the text. A file that waits for a Malware scan, or that one blocked, shows only its name and state, in lists and in the Attachment viewer, and nobody opens or downloads it, whoever added it, admins and Agents included. With S3 or Azure Blob storage a download goes through a signed link, which works for 60 minutes for whoever holds it. A task's attachments are those on it and on its Comments that are not deleted. Whoever may change the task adds and takes off its attachments, closed or not, except a person's answers file of a Wizard round, which only that person or a workspace admin takes off; a comment's go up with it as it is posted and only its author takes them off, all but the last one of a comment without words; a file for answers to a Form is seen by its sender alone until they send it, and is gone after a day if they do not; one added to a Task template goes on it as the template is saved, the same way, and one taken off a template is gone at once; those of a waiting Review round follow whoever may change the open task and does not review it or decide it. A file is at most the Attachment size limit, a link is an http or https address, and taking one off Deletes it: it comes back when an admin restores it, and is gone for good once purged.
_Avoid_: File (a link attachment has no file), Version (a same-named upload is a separate attachment)

**Attachment viewer**:
The layer over the whole window that shows an Attachment inside Hasana: pictures, video, audio, CSV and TSV as tables, code and text with line numbers and colours, and Markdown formatted or as its source. A file it cannot show, one over its limits, and one waiting for or blocked by a Malware scan show there as a card with their details; a PDF opens in a new tab instead. It moves through every file on the task, its Comments and its rounds, oldest first; a project's Key resources and a Recorded decision's files each make a run of their own. The open file has a link that only the people who can read what it is on can use. A Wizard round opens there to be answered, and its answers files as readable answers.
_Avoid_: Lightbox, Preview, Gallery

**Wizard round**:
A Decision Wizard questions file on a task that people answer in the Attachment viewer, one question at a time. Whoever may change the task adds it, by hand or through an Agent, and may name people to answer it, who become Followers if they could not read the task; anyone who reads the task may answer too. Each person, or their Agent for them, fills one set of answers of their own; others see only how many are answered until it is finished, and then it becomes an Attachment, the answers file, that everyone who reads the task can open. While a person asked has not finished, the task is their move, but its status does not change and nothing blocks completing it. A round closes by hand, with its task or when its file is taken off, and takes no answers while closed. It is never corrected, only closed and asked anew, and does not show in the Decisions tab.
_Avoid_: Round on its own (that is an asking of a Review), Decision request, Questionnaire, Form

**Malware scan**:
The check ClamAV makes of each file uploaded while the install names one; files uploaded before are never scanned. Until it answers, the file shows as scanning and is blocked, and comments, tasks, rounds and answers to a Form go up with it all the same; with no answer, or with scanning turned off while it waits, it is tried again until there is one. An infected file's content is deleted at once, its entry stays listed as blocked, and only whoever uploaded it is told, for answers to a Form once they are sent, and nobody for a file of an Outside request or a Task template. A file over ClamAV's size limit stays blocked as "Could not be scanned". A file ClamAV answers with an error for, or whose content is missing from storage, is tried three times and then stays blocked the same way. No answer changes a review, its verdicts or the Activity history. Logos are not scanned.
_Avoid_: Virus check, quarantine

**Draft**:
Text a person has typed in a new comment on a task or a Status update, in a new Status update or in the words of a Verdict, with the files and links added to a comment, or the answers of a half-filled Form, and not yet posted or sent. It is kept on the server for them alone, autosaved and restored on any of their devices, never searched, and never seen by an Agent. A person has at most one of each in one place, and the latest autosave wins. It goes when it is posted or sent, thrown away (which asks first) or cleared back to nothing, and never expires. It is hidden while its author cannot read the task, and returns with that right. A restored draft names its Mentions for its author as the editor does. The Drafts Widget of the Home page lists them. Descriptions have none, as they save themselves. A Form's draft stays while the Form is closed, unsendable, and goes when the Form is deleted. Someone without an account has none: a half-filled Public form stays in their browser.
_Avoid_: Unsaved changes, Autosave

**Deleted**:
A task, project, Goal, Form, Project template, Task template, attachment or comment removed from every view and search but kept for 30 days, during which a workspace admin can restore it exactly as it was (a comment's author restores their own too); an admin can purge it at once from the deleted list, and a nightly job purges it once the 30 days pass. A task goes with its subtasks at any depth, and a project with the tasks that live only in it and with its Forms, Rules and Task templates; a task another project lists passes to the next project that lists it, and is Deleted only while every project that lists it is. What went with its parent has no row of its own and returns with it; something Deleted earlier keeps its own row, which names the comment, task or project to restore first and keeps its Restore off until then. Open Review and Decision requests of a Deleted task stop asking. Its Requester (its creator when it has none), a lead or Dispatcher of its Assignee team (the owning project's team without one) or above, or an admin deletes a task; the owning team's lead or above, or an admin, a project; the entries of Goal, Form and the templates say who deletes those. A Goal's sub-goals and connected items stay, and its connections return with it. A Rule, a portfolio, a Status update and a team are never Deleted in this sense: deleting one is final. Nobody is told, but for a Goal owner whose goal someone else deletes.
_Avoid_: Trashed, Archived (an archived project stays visible)

## Inbox

**Notice**:
What Hasana tells people when something happens that concerns them, such as being assigned a task, or mentioned in a comment or a task's description (a saved description tells only those it did not mention before); produced once, kept in the Inbox, and sent on through each Notice channel its recipient turned on for it, worded in each recipient's language.
_Avoid_: Notification, alert

**Notice channel**:
A way a notice leaves Hasana for its recipient besides the Inbox: Slack or push. Each person chooses, for each Inbox queue and for Mentions apart from the rest of Activity, what each channel sends, except that Appreciations stay in the Inbox; a workspace admin may turn a channel off for everyone, which drops what waits and keeps everyone's devices and choices. The choice that counts is the one when the notice is sent; nobody else sees a person's choices, and no record keeps their changes. A notice waits a minute, or until the Reminder hour, and is not sent if its Inbox item was seen, archived or snoozed by then or what it asks no longer waits; when one change told a person several kinds of notice about a task, a channel sends the kind that asks most among those they left on for it and that still hold, though the Inbox item is for what asks most of all, so a Mention reaches them when Assigned to me is off or the task went to someone else meanwhile, and with every such kind off it sends nothing; notices about one task that wait together go as one message, which gives the sentence of the one that asks most, how many more there are, the kinds of one change counting once, and the start of what was written for that one, and opening it marks the Inbox item of each as seen; notices that form an Inbox group, or tell of Due dates one change moved on many tasks, go as one message, once a minute passes without another or after 5 minutes at most, which gives their count and names no task.
_Avoid_: Integration, notification settings

**Slack link**:
The tie between a person and their one Slack account, made by the person signing in with Slack; without it they get nothing in Slack.
_Avoid_: Slack user, connection

**Push device**:
A browser on one device where a person turned push on; signing out there, a Password reset in another browser or removing it from their list ends it. It goes quiet, and gets no messages, once 3 days pass without its person opening Hasana or a message there, and at once when a re-check there fails or the browser's push service no longer knows it; it stays on their list and starts again when they next open Hasana there signed in, while a notice made meanwhile stays only in the Inbox. An install offers push, and sends any, only while its address is set to an https one.
_Avoid_: Subscription, endpoint

**Reminder hour**:
The hour, 08:00 unless a workspace admin changes it, from which reminders tied to a date, and what a Rule did because of one, are sent through the Notice channels that day, in the organisation's time zone; the Inbox has the reminders from the start of the day and a Rule's notices once it has run.
_Avoid_: Quiet hours

**Inbox**:
A member's own list of notices, split into queues, each with a badge counting only what is new; the side menu shows their sum; nobody reads another person's, and an item about something the member may no longer read is left out. When one change, the rules it sets off included, concerns a member in several ways on one task, they get one item, for what asks most of them; reminders that the date of a review or decision is near or reached keep an item each.

**My Tasks**:
A member's own page of the tasks assigned to them and the tasks whose Work review verdict, decision or Wizard round answers they owe, grouped into Recently assigned and the member's own My Tasks sections. Each group shows the tasks that are their move first, then a fold of those waiting on others and a fold of the tasks assigned to them that closed in the last 7 days. They keep one order for all its layouts and Named views, or sort by Due date inside each group; dragging is off while a Filter or that sort is on. A task names what the member owes on it by kind, reviews and decisions apart, each with how many and the soonest date.

**Person page**:
A page for each person of the workspace, deactivated ones included, open to everyone in it: their name, avatar and teams, and the tasks assigned to them that the reader may read, those of Private projects among them, without a word about any others. The open ones stand in Overdue (late), This week (due by the end of the current week, or past a Due date that is paused), Later and No due date, above a fold of those closed in the last 7 days, as a List or a Board, last assigned first or by Due date, narrowed by a Filter. It shows nothing the person arranges for themselves, such as their My Tasks sections, order, Rules and Drafts, nor the verdicts and decisions they owe.
_Avoid_: Profile, user page

**My Tasks section**:
A group a member makes on their own My Tasks to sort their work, at most 50, which only they see. They name, order, fold and remove it; removing it asks nothing, puts its tasks in Recently assigned and can be undone for five minutes, which brings the section back in its place with the tasks they have not moved to another group since; a task they only moved within Recently assigned goes back too. A task keeps its section while it waits on others and for the 7 days after it closes, but not once it leaves My Tasks. Only the member or one of their own Rules moves a task between sections.
_Avoid_: Section on its own (that is a project's), folder, list

**Recently assigned**:
The fixed first group of My Tasks, where a task arrives when it is newly assigned to the member or newly asks a verdict, decision or Wizard round answers of them, unless it already sits in one of their My Tasks sections, and where it stays until they move it. It can be folded but not renamed, moved or removed.
_Avoid_: New (that is an unseen Inbox item), Inbox

**Your move**:
What the member must act on among their My Tasks: every task they owe a verdict or decision on (those of an unrouted team included, when they are asked to route for it: its own lead and Dispatchers, and while it has no lead the leads of the nearest team above with one), every task with an open Wizard round asked of them that they have not finished, and every open task assigned to them that does not wait on others. It is no group of its own but a quick filter: such tasks stand first in each group of My Tasks, and only they count in its number. A task newly asked of them goes to the top of the group it is in. A task that stops waiting on others, because nothing sits with reviewers any more, the decision is made, its Requester answered or its last open finish to start blocking task closed, goes to the top of its own group marked "Back to you" until it is moved or waits again, and a folded group shows the mark on its heading; a verdict while others are still awaited only notifies, and a cancelled or withdrawn request marks nothing.

**Waiting on others** (tasks):
The tasks assigned to the member while any Deliverable sits with its reviewers, a Decision request waits on its decider, or the Requester has not yet answered Ask requester, or a finish to start blocking task is still open, even when another Deliverable is back with the assignee; a task the member owes an answer on is their move instead. Each group of My Tasks folds its own at its foot, and a quick filter shows them all. This is wider than the Due date pause, which needs every Deliverable that is not optional to be with its reviewers.

**Home page**:
The page a member opens Hasana on: their Widgets, in the order and widths they chose, the same on every device and arranged on any screen but a phone's. It starts with every Widget but Recent activity, and Reset returns it to that.
_Avoid_: Dashboard, Home (that is a project a task is listed in)

**Widget**:
One part of the Home page: Today strip, Up next, My numbers, Team numbers, Projects, Upcoming deadlines, Waiting on others, Activity grid, Private notes, Drafts or Recent activity; at most one of each. Those about teams each follow the member's own teams, with the teams below those they lead or dispatch for, or any teams they tick; for a member in no team, the first pick in one also sets the others not yet set. Team numbers count work the member may not read, without detail; the lists never name it.
_Avoid_: Card, tile, gadget

**Private note**:
A titled piece of Rich text, with files, that a person keeps on their Home page and nobody else reads, workspace admins and their own Agents included; never searched, and gone for good once deleted or turned into a task.
_Avoid_: Draft (that is text not yet saved on a task or form), Comment

**Today strip**:
The Widget of the Home page of what the member should see to today: their tasks late or due today (not paused ones), the verdicts and decisions they owe that are due today or overdue, the Status updates they owe as Project owner (with no Project owner, the owning team's own lead and Dispatchers) that are due today or late until posted, and the items past the Triage target in the Intake of teams they lead or dispatch for directly. The verdicts owed on a task are one line and the decisions another, which counts all that are owed and shows the soonest date.

**Up next**:
The Widget of what else waits for the member, the soonest date first and what has no date last: the verdicts and decisions they owe, the tasks of their Your move that are assigned to them, and the items in the Intakes of teams they lead or dispatch for and of the teams below. The verdicts owed on a task are one line and the decisions another, as in the Today strip. What the Today strip shows is left out.

**Inbox queue**:
One part of the Inbox: Assigned to me for tasks assigned to the member and reminders of Status updates, of projects and goals, and of a goal's period ending, Team intake for tasks landing in the Intake of a team they lead or dispatch, or of a team below with neither a lead nor a Dispatcher when theirs is the nearest led, for unrouted team reviews and Decision requests, for items past the Triage target, for the dates of unrouted team reviews and decisions, for Departures that leave tasks to reassign, for Access requests to that team, or for an Organisation goal to the workspace admins, and for a Public form of that team reaching its daily limit, Reviews for me for rounds of a review asking for their verdict or their decision and reminders of their dates, and for Wizard rounds asking for their answers, their own Agent's included, Waiting on others for what happens on a task they requested (questions, Declines, merges, rejected work, Due date changes, verdicts, decisions, Pull request reviews and answers) for verdicts, decisions, Pull request reviews, answers and completed finish to start blocking tasks on a task assigned to them, and for finished answers to Wizard rounds they asked for, and Activity for everything else, such as new agent connections of their own, files they uploaded that were found infected, mentions of them or of a team they lead or dispatch, decisions and answers they asked for on another's task, Due dates passing the Requested date on a task in a team they lead, late reviews and Decision requests they asked for, blockers others add and dependency conflicts on tasks assigned to them, late milestones, projects and Status updates, comments on their Status updates, Decisions they decided, asked for or are assigned the task of that come to be superseded or stand again, answers to their Access requests, tasks a Form of a team they lead or dispatch assigned to nobody, their goals closed, reopened or deleted by someone else, Appreciations of tasks assigned to them, Rules of theirs or of a team they lead or dispatch that need fixing, Slack refusing the organisation's token or Cloudflare Turnstile its keys (workspace admins), their Slack link refused, and being named Project owner or Goal owner or added as a Project member, Portfolio member or Goal member.

**Inbox group**:
Two or more items of one Inbox queue shown as one row with a count, because they are the same kind of notice from the same person on the same day, whether one change or several caused them. It unfolds into its items, which each keep their own state; it is New while any of them is, counts as one in a badge, and takes new arrivals only while it is New. Only some kinds group: never Due date changes, Mentions, Appreciations or anything that asks the member for an answer. Outside requests group by the Form they came through.
_Avoid_: Bundle, digest, thread, stack

**New**:
An Inbox item its recipient has not yet seen; opening it or marking its queue seen clears this, and an item is New again when it comes back from its snooze, or when another person appreciates the task it tells of. An Inbox group is New while any item in it is; unfolding it does not clear this.
_Avoid_: Unread

**Snooze**:
Putting an Inbox item away for a chosen time (3 hours, 1 day or 1 week), after which it returns to its queue as new; until then it is listed under Snoozed, from where it can be moved back at once. Its return is not sent through a Notice channel.

**Archive**:
Taking an Inbox item out of its queue until its recipient moves it back from the Inbox's Archive; it is not a deleted item and does not affect the task.
_Avoid_: Delete (an archived Inbox item is not Deleted)

## Reviews

**Review**:
A request for a verdict on a task, answered in numbered rounds; it is either a Work review or a Decision request. The screen asks for one with a "Request approval" button.
_Avoid_: Approval, approval subtask (for the Review itself)

**Work review**:
A Review asking whether the task's output is good to use or merge, in one or more Deliverables. A task has at most one, asked for by whoever may change the open task. Its outcome comes from the Deliverables that are not optional: any rejected one makes the task Review rejected, otherwise any sent back makes it Changes requested, it is Approved once all of them are, and until then it is In review. An approval that returns the task along the Request chain leaves it open and In progress. Only the review gives those four statuses to the task. A Review rejected task is closed as Rejected or sent back to In progress for rework by whoever may change it, and is not marked Done until a new round is approved. Its Requester is told of the rejection and of the closing. A person sets only To do, In progress or Done by hand, and only while the review is not open; the closing of a Review rejected task as Rejected, or its rework as In progress, is the exception. A task closed as Approved, or as Rejected after a rejection, is not reopened by hand, but asking a new round of the review, by whoever may ask one, reopens it as In review. While the task is open, whoever may change it and does not review it can change the Deliverables, their reviewers and their Approval rules, and pending rounds can be cancelled, which puts the task back In progress unless another Deliverable was sent back. A Deliverable someone has answered or that holds Attachments stays, and one sent back and not approved since cannot be made optional. The rules of the task's owning project apply.

**Deliverable**:
One part of the work under a Work review, such as code or a video, with its own reviewers, Approval rule, rounds and verdicts. When the review has several, each has a name, except that one asked without a Review type may stay unnamed beside typed ones. An optional Deliverable is reviewed like any other but neither holds up the review nor sends the task back. A Deliverable may be of a Deliverable kind, which says what it carries and how it shows, or instead be a Pull request.

**Deliverable kind**:
A team's named sort of Deliverable, such as Link, Figma file, Brand deck or GitHub pull request: its name, what it carries (a link, an uploaded file or a Pull request), for a link the website it must be on (figma.com also takes its subdomains; a link elsewhere is refused with its reason), and an icon from a small fixed set. The team's lead, or a lead above, keeps them in the Team policies panel, and teams below inherit them and may add their own; changing them is recorded nowhere and tells nobody. Every team starts with a built-in Link kind and a built-in GitHub pull request kind, which it may rename or turn off but not add or change what they carry, and which show under Hasana's own name, in the reader's language, until renamed; the pull request kind starts off and can be turned on only while the workspace has a GitHub App, and is offered only then. A built-in kind of a team replaces the same built-in kind of the teams above it. A review request offers the turned-on kinds of the teams a task offers Review types of, else of every team its Requester is in; a Work review type may preselect one that carries a link or a file. A Deliverable of a kind shows the kind's icon and name, a link opens in a new tab, and a file is attached to the round as any Attachment; the link may be changed when the next round is asked. Turning a kind off keeps the Deliverables already of it showing it. A Deliverable with no kind is plain work named by its Author.

**Reviewer**:
A person the Author names to give a verdict on a Deliverable: active, not the Author, and not a guest of the task's owning or assigning team. Outside their own teams, an Author names a team instead—except the Requester, the person just before them in the Request chain, people named by a project review rule, and leads and Dispatchers above their team—which lands in Team intake for the team's lead or Dispatcher to route to a teammate (who stays the reviewer for subsequent rounds). Nothing names a reviewer by default but a Review type, and every round asks the same ones, less those who may no longer review, until the request is changed. A reviewer may Hand to a teammate (from the routed team if team-routed, or any team they belong to if named directly; a Required reviewer hands off their required slot too) or Decline to review with a comment (removing them and telling the Author; Required reviewers cannot decline, and a deliverable with too few remaining reviewers stays waiting). One who is deactivated or made a guest of those teams while asked gives no more verdicts, and stays waited for until the request is changed; those they gave stay. The Approve of a person taken off no longer counts; their objection does.

**Required reviewer**:
A person a project requires on every Deliverable that is not optional, whose Approve is needed whatever the Approval rule says. Added when a review is requested or changed and when a Deliverable is submitted again; never to their own submission, nor to a task they may not review. It may be someone who cannot read the project, whom the task asked about is then shared with; one who could and no longer may stops being required, which the Project activity records as a change of the Review rules, and nobody takes their place. Deactivation does not end it, but a deactivated person is not asked. None is added to a Pull request, which GitHub decides.

**Round**:
One submission of a Deliverable within a review, numbered from 1; asked for again once the previous one is decided or over, and keeping the earlier ones with their verdicts.

**Stale approval**:
An Approve given on a round before the current one, or on the current round before an Attachment was put on or taken off it, so for work that changed since. A project says, for each round as it is submitted, whether it still counts; where it does, the reviewer is not asked again and may still answer the round, and whoever objected last has to approve too. Where it does not, the reviewer is waited on again and the task's status follows. Objections never go stale. An Approve given before the task returned along its Request chain counts in no later round. On a task an approval closed the files of its rounds can no longer change.

**Verdict**:
A reviewer's answer on a Deliverable's current round: Approve, Request changes or Reject, one per reviewer per round (again once an Approve is stale), or a Comment, any number. An Approve of files that changed since the reviewer saw them is refused. All but Approve need words. The task's assignee is told of each one, or the round's Author while the task has no assignee. Any Reject rejects the Deliverable at once; otherwise any Request changes sends it back at once; otherwise it is approved once enough reviewers approve. A Pull request takes no Verdict in Hasana: its outcome is what GitHub says.

**Approval rule**:
How many Approves a Deliverable needs, chosen per request: all reviewers (the default), any one, or a number of them.

**Decision request**:
A Review asking one decider which way to go: a question, optionally options with their trade-offs, context, the date the answer is wanted by (two Working days ahead, or as many as its Review type says, unless named) and whether it is Required. A task may have any number, asked together or over time, and is Awaiting decision while one waits, unless a Work review has sent it back. Whoever may change the open task asks, changes and withdraws it. The decider is one active person, not the Author and not a guest of the task's owning or assigning team—or, outside the Author's own teams (with the same exceptions as for a Reviewer), a team whose lead or Dispatcher routes it to a teammate—and answers once with a Decision. A decider who is deactivated or made a guest of those teams while asked may no longer answer, and the request waits until it is changed or withdrawn. Each asking is a Round; after "None of these, revise" the request stays open and can be asked again, with any part changed. Asked again, it gets as many Working days as the round before, and routing a team request starts them over. An unanswered request past its date shows as the decider's (or the unrouted team's) lateness, with the reminders of a Review due date. Withdrawing keeps the rounds. A Rejected task, by hand, by Decline or as a duplicate, withdraws its open requests, and so does completing one by review. Completing a task by hand is refused while a Required request is open and otherwise withdraws its open requests; any other move of a task by hand is refused while a request is open.
_Avoid_: Decision (for the request itself; a decision is its outcome)

**Decision**:
The decider's answer to a Decision request: an option picked, an answer written, "None of these, revise" or "Decline the proposal", the last two with a comment; an option may carry one too. It puts the task back In progress, unless another request waits or a Work review gives the status. Only deciding the last Required request an approved task waited for completes it. Every outcome but "None of these, revise" closes the request and shows as the task's Decision field and as a card above its activity.

**Recorded decision**:
A decision made outside Hasana, such as in a meeting, that someone who may change a project records on it: what was decided, why, who decided, the date it was decided, the tasks it is about and attachments. It belongs to that one project, is read by whoever may read the project and shows in the Task pane of each task it links; those who may change the project edit it, withdraw it (it stays, marked withdrawn) and reinstate it, and every change is kept. It may supersede any number of earlier Recorded decisions or task's Decisions on the same project that still stand, neither withdrawn nor superseded, and never one that supersedes it along a chain; each then shows as superseded by it, on its task too, until the newer one is withdrawn or an edit takes it off the list. The newer one is named only to those who may read its project. Reinstated, the newer one supersedes again only the decisions no other came to supersede meanwhile; it drops the rest, which its history keeps. A linked task merged as a duplicate shows as the task it merged into, a deleted one as a deleted task, and one the reader may not read as a private task. A completed or archived project takes new ones too. It takes no comments.
_Avoid_: Decision (that is the answer to a Decision request), decision log entry

**Decisions tab**:
A project's list of what is settled, newest first: the Decisions of every task the project lists and of their subtasks at any depth (an option picked, an answer written or a declined proposal), and its Recorded decisions; superseded and withdrawn ones fold at the bottom.
_Avoid_: Decision log, decisions page

**Required**:
A Decision request the task cannot be completed past: while it is open, waiting or sent back for revision, nobody marks the task Done or Approved, and an approving Work review does not complete it until the request is decided or withdrawn. A request that is not Required holds nothing up, and is withdrawn when the task completes.

**Pull request**:
A Deliverable of the GitHub pull request kind, linked by its address when the review is asked: GitHub alone decides it, and everyone who reads the task sees its link, title, state and the GitHub names waited on. GitHub's required-review decision is taken as it is; where GitHub requires no review, one Approve by someone with write access, or as many as the Author says, approves it and one open request for changes sends it back, bot reviews counting only if switched on. Merged counts as approved, closed unmerged as rejected, and a draft stays with the assignee. After requested changes the next round starts when review is asked again on GitHub of someone who asked for them, when the pull request is reopened, or when the Author submits it again, whichever first. A closed task ignores GitHub. When GitHub cannot be read the last state stays and the Author may name reviewers instead. An approval on GitHub names nobody in Hasana, so it never returns a task along its Request chain.
_Avoid_: PR review, merge request

**GitHub App**:
The organisation's own read-only app on github.com or a GitHub Enterprise Server, installed on the repositories whose Pull requests it links. A Workspace admin creates it from Hasana or connects one made by hand; its keys are stored encrypted. Hasana reads a pull request again when GitHub reports a change, every half hour while it is open, and when its task is opened.
_Avoid_: GitHub integration, OAuth app

**Review rules**:
What a project says about the Work reviews of the tasks it owns: whether approval completes the task (it does unless turned off, and an approved task otherwise goes back In progress; an approval that returns the task along the Request chain never completes it), whether Stale approvals count, and its Required reviewers. The owning team's lead, or the lead of a team above it, sets them; whoever reads the project reads them. They also say whether a Pull request must be merged, not only approved (it need not unless turned on), for each round as it is submitted.

**Review type**:
A team's named preset of a Work review or Decision request, such as "Fixed needs verify": its name, its default reviewer (the person just before the assignee in the Request chain, or their team), its Review due date in Working days and, for a Work review, its verdict names, whether it offers Reject and its Approval rule, or, for a Decision request, its words for "None of these, revise" and "Decline the proposal", whether it offers the latter, and whether it is Required. The team's lead, or a lead above, keeps them in the Team policies panel, and teams below inherit them. A task offers the types of the team its assignee was handed it from, or, when nobody handed it off, of every team its Requester is in; whoever asks may change every default. A Work review type is one Deliverable of the task's Work review, and asking it again starts its next round. While a typed review waits, the task shows the type's name in place of In review or Awaiting decision, which it still counts as. A Work review type may preselect a Deliverable kind for its Deliverable. A review keeps the type's name and settings as it was asked, when the type is later changed or removed.

**Author**:
The person who asks for a Review or submits a round of it, usually the task's assignee.
_Avoid_: Review requester, submitter

**Review due date**:
The date a reviewer should give a verdict by, one per Deliverable: two Working days ahead, or as many as its Review type says, unless the Author names it, as many again for a later round and never fewer than one, and started over, with as many days, when a team routes it or a changed Attachment makes an approved Deliverable wait again. An answer-by date follows the same rules. A late review is the reviewer's lateness, or the unrouted team's; nobody is late on a Deliverable back with the assignee. Whoever is waited on is reminded the last Working day before and once after, and the Author is told once after. Of the reminders of one task sent together, a person gets at most one of each kind. Making a draft Pull request ready for review starts it over, with as many days.

## Search

**Search**:
Finding tasks, projects, teams, people, goals, open Forms and Recorded decisions by the words typed in the top bar. Every word must match, each anywhere in a task's texts or a Recorded decision's what and why (a word of one or two letters only at the start of a word); tasks with the words in their name and Recorded decisions with them in what come first, and a withdrawn Recorded decision, marked Withdrawn, comes after the standing ones that match as well. With a Filter or a Search scope it lists tasks only, or projects only with a Filter of projects, and needs no words. Matches the searcher cannot open are left out, counts included. Every search has a Search link that reopens it exactly.
_Avoid_: Lookup, find box

**Search operator**:
A word and a colon typed in the search box that turns the value after it into a chip of the Filter: `assignee:`, `requester:`, `follower:`, `reviewer:`, `team:` (Assignee team), `project:`, `section:`, `tag:`, `is:open`, `is:done`, `is:blocked`, `is:blocking` or `is:milestone`, and `due:` or `start:` with a relative day (`today`, `next-week`, `+3d`), a written date or none. `find:projects` switches to the Projects filter, where `kind:`, `team:` (Project team), `owner:`, `status:` (a Status update value or none), `start:`, `finish:` (Target finish) and `is:open`, `is:done` or `is:late` read as project conditions. English names always work and the interface's language adds its own. For a person, team, project, section or tag, suggestions list the matches the searcher may read and picking one makes the chip; `me` works as in the Filter. A value never picked stays in the words, with a short hint. The Form and Outside conditions have operators too.
_Avoid_: Prefix, keyword

**Search scope**:
The place a search is limited to, shown as a removable chip: a project (its tasks with a Home there, subtasks included), a team (tasks whose Assignee team is it or a team below it) or an Intake (the tasks waiting in that team's Intake or those below it). Searching from a project, team or Intake page starts with its chip. Like a Filter it makes the search list tasks only; a Filter of projects drops it. A scope the searcher may not read finds nothing.
_Avoid_: Search in, context

**Search link**:
The address of a search page that holds its words (`q`), Filter (`filter`), Search scope (`scope`, such as `project:12`) and the kind it shows most results of (`kind`), and reopens the search exactly. Its format is not versioned and stays stable for saved searches and an agent's search. A chip whose value names a project the opener may not read says "Private", and one naming a section, Tag or task they may not read says "No longer available", each just as when the thing is gone; such a condition of its Filter narrows nothing, and such a scope finds nothing.

**Searched text**:
What search reads of a task: its name, description, comments, verdict comments, deliverable names, Decision questions, contexts, answers, options and trade-offs, text custom field values the searcher may see, and the names of its attachments. Names inside Mentions and inline attachments are not searched.
_Avoid_: Index text

**Search result**:
A task, subtask, project, team, person, goal, open Form or Recorded decision that search found, shown grouped by kind with its total. Comments, attachments and tags are never results of their own. A Form is found when it is an Offered form or the searcher may read its project, and a closed one never is; a closed goal is shown dimmed. Portfolios and Rules are never results.
_Avoid_: Hit, match

**Saved view**:
A named record of a page's layout (List, Board, Calendar view or, for a Delivery project, Timeline), month or week for a Calendar view, Filter, sort, grouping of Done tasks and, for the Inbox, queue, kept as a row of its own. The Page default is the one of them a page opens on; further ones are Named views.
_Avoid_: Saved search, preset

**Page default**:
The Saved view a page opens on when its address holds no Filter, view or sort. A project page, an Intake page and a team's calendar have a shared one, saved by whoever may change the project, or for an Intake page or a team's calendar by that team's lead and Dispatchers and those of teams above; the last save wins, nobody is told and no history is kept. My Tasks and the Inbox (where it is the queue the Inbox opens on) have a personal one, and a project page has none for a member. "Me" in a shared default means each viewer. A condition that names something gone, such as a Custom field taken off the list, a removed Tag or section or a deactivated person, or something the viewer may not read, stays in the default, narrows nothing and shows as unavailable; each read works this out again. Reset to default puts a page that differs from its default back to it.
_Avoid_: Saved filter, home view

**Filter**:
The conditions that narrow the tasks of a project's List, Board, Timeline and Calendar view, a team's Intake or calendar, My Tasks, a Person page or a search, built in the filter builder from a task's fields, Custom fields included, the Forms it came through and whether it is an Outside request among them, and joined by AND or OR, in groups. The subtasks expanded under a task on the List or the Timeline show whatever it says of them. It lives in the page's address, so it survives a reload and can be sent as a link; the words of the top bar narrow its search further, and a search with a Filter lists tasks only. Across projects, Custom fields of one name and kind are one field. A search's Filter may instead be of projects, picked by the builder's Tasks or Projects switch, from a project's kind, owning team, start date, Target finish, lateness, completion, latest Status update value and Project owner; it then lists projects only, and the two kinds never mix in one Filter.
_Avoid_: Query, saved search

**Ready-made filter**:
A Filter offered on the search page: Waiting on me (tasks in Your move, and Ask requester questions to me), Requested by me, In my team's intake (the Intakes of every team I am a member of), Late (excluding review wait) (open, past the Due date and not paused) and Stale approvals (open reviews whose current round holds a Stale approval that does not count).
_Avoid_: Preset, smart filter

**Saved search**:
A Search, its words, its Filter and its scope, that a person keeps under a name, asked on saving and prefilled with the words. It sits under Saved searches in their own sidebar, in the order they drag, runs again each time it opens and shows no count; taking it off the sidebar deletes it. It is theirs alone to change: they may rename it from its sidebar menu and save changed words and Filter onto it from Search, and its name need not be unique. Its link names it by id and opens its latest version for anyone, with the results that reader may see, and a reader who is not its owner may Save a copy; once it is deleted, its link opens Search with a notice. It is recorded nowhere and an agent cannot manage it.
_Avoid_: Saved filter, smart folder, Filter (a Filter has no name)

**See all**:
The link under a group with more results than the preview shows, opening that one kind with up to 100 results.
_Avoid_: Show more, view all

**Command palette**:
A box over the page, opened from the keyboard, where a person types a few letters to go to a page or an item by name, act on the Selection or the open task or project, or create something. It lists only what the person may read and do, and hands any words on to Search.
_Avoid_: Search (that finds by content and filters), command bar, launcher

**Shortcut**:
A key or keys that open the same control a click would, with the same rights and reasons. Each person may turn off those that are plain letters or signs, and Shift pressed twice. With a Selection, the keys that can change several tasks act on all of it.
_Avoid_: Hotkey, accelerator

## Reports

**Report**:
A page of durations and Late review figures over a period, for a team with the teams below it, a project, a portfolio, or oneself (Me). A team's opens for members of the team and of the teams above and for workspace admins, and counts private tasks without detail; a project's or portfolio's opens for whoever may read it and leaves out what they may not read. It opens from the team, portfolio or project itself and from the Reports page, which lists only those the reader may open: their own, their teams' and those below teams they lead or dispatch for, their pinned projects', the portfolios' of their teams and of teams they are a guest of, and the ones they opened lately, remembered for each person. It stays as it was until opened again, and its numbers open Search on the tasks counted.
_Avoid_: Dashboard (charts people build), Status update, Import report

**My report**:
A person's own Report (Me): what became of the reviews and decisions asked of them in the period, beside the same number of days before it, and the Cycle time of the tasks that were theirs at completion, whole. Only they open it, and Agents have no tool for it. It never tells how often they approve or send back.

**Ask**:
One asking of a Review round or a round of a Decision request: who was asked (a person, an unrouted team or GitHub), when it reached them, the date they had, and when and how it ended. An answer given after it was settled without one is kept on it and changes nobody's lateness. Routing, handing over, a changed reviewer and a new round each end one ask and start another; Undo opens the same one again. It counts in the period it was asked in, not while its task is deleted, and not when it came pending from Asana.
_Avoid_: Assignment, review request (that is what the Author sends)

**Cycle time**:
How long a completed task took, from when it was first given to a person (or its later Start date, or In progress if that came first; a Start date the task was completed before is ignored) to its last completion, made of Working time and Review wait. It leaves out Intake wait, days outside the work week and the time between a completion and a reopening. Each team that held the task has its own part, which is all its Report tells of; a project's, a portfolio's and one's own tell of the whole. Milestones, Rejected tasks and tasks whose first assignment Hasana did not see have none, nor does a subtask that at completion was with its parent's assignee, or with nobody while the parent had an assignee; a Report does not tell of those subtasks as left out.
_Avoid_: Lead time, turnaround

**Working time**:
The part of a task's Cycle time that is not Review wait, time blocked by another task included.
_Avoid_: Time tracked, effort, Working day (that is a day of the work week)

**Review wait**:
The part of a task's Cycle time during which its Due date was paused, waiting on reviewers or a decider.
_Avoid_: Review time, approval time

**Intake wait**:
The time a task spent in a team's Intake with no assignee, counted for that team and outside Cycle time.
_Avoid_: Triage time, queue time

**Late review**:
A Review round, or an asking of a Decision request, answered after its due date or still unanswered past it. In a Report it belongs to whoever answered it, else to whoever it last waited on: a person, an unrouted team or GitHub. A team's, project's or portfolio's Report counts a review or decision once, however many people it was handed to or routed through, when it was first asked, and as late by the last one's answer and due date, a team's only those on a task it has while they wait, or had when they ended; reviewers asked separately count separately. Me counts each asking of oneself. A named person's figures are seen by that person, the leads of their teams and above, and workspace admins, unless an Organisation setting turns figures about named people off.
_Avoid_: Overdue approval

## Migration

**Bulk import**:
The one-time move of every crawled project into a workspace that has no tasks yet (deleted tasks do not count), usually right after an announced Asana freeze. It brings in every crawled portfolio too, empty ones included and those archived or not shared by Asana left out, and refuses while a trial remains or any crawled project, or any of those portfolios, has no team.

**Load**:
One run that builds Hasana rows from the Raw crawl, a trial, the bulk import or a later import, one crawled project at a time, then joins the projects: a Milestone also listed in a Delivery project of the load goes to that project, and the Dependencies between the tasks the load brought in are made. Where the Raw crawl lists a subtask under two tasks because it moved in Asana during the crawl, the load makes the subtask once, under the first of them it comes to and makes as a task; tasks listed as subtasks of each other end where the first of them would come again, and a subtask that the project lists too arrives in both places. A subtask with more than 50 tasks above it is made with 50. It goes on with one portfolio at a time and closes with a link step that writes the links between the Asana tasks it holds as Mentions. A crawl and a load never run at once and only one load runs at a time. A workspace admin may stop it, and a stopped load, or one that fails to bring a project or portfolio in or to join the projects, removes everything it added; joining the projects and the link step are each tried again later when they fail, the load running meanwhile, and once the link step has failed every try the load fails but keeps what it added, its page listing up to 20 of the links it could not make between tasks the reader may read; the workspace admins get one notice when it finishes or fails and nobody is told of the assignments, follows, mentions, comments or status updates it brings in.

**Trial import**:
Any crawled projects with a team, imported into the live workspace to check the mapping before the bulk import, with the portfolios that hold one of them, directly or in a portfolio inside them that comes along too, and the Goals those projects and portfolios are connected to, with every goal above them, then removed with everything they added. One trial stands at a time; a second waits until the first is removed.
_Avoid_: Test import, sample import

**Later import**:
The load of one crawled project not yet in Hasana, run on its own after the bulk import: a skipped project is ticked, crawled, then imported, fresh. A task already imported through another project only gains this project as another home, its content unchanged. It brings in no portfolio and no Goal, and adds the project to none. A stopped later import, or one that failed to bring its project in or to join it, removes what it added; one that finished, or failed only in its link step, stays, with no Remove.
_Avoid_: Re-import, partial import

**Imported approval**:
An Asana approval subtask whose approver arrives as a person (a pending one needs them active) becomes a Deliverable of a Work review on its parent task, named as the subtask, with the approver as reviewer and the subtask's creator as Author; any other approval stays an ordinary subtask. A pending approval of an open task opens a round, which puts the task In review and pauses its Due date from the import, with the approval's Asana due date as its Review due date, else the default. A decided approval, or any approval of a task that is done, is history only: it keeps its verdict, a Request changes or Reject given without words carrying "Imported from Asana without a comment", and never changes the task's status or Due date. Where another approval of the task is pending, a decided one is optional so it holds nothing up. The approval's other comments go on the parent task under its name. Imported reviews tell nobody.

**Closed import**:
The import after a workspace admin closed it, which needs no crawl or load running and no trial standing, and works also before any bulk import. It deletes the token and takes the Inbox notices of the mapping away. Afterwards the import can never be opened again: the page is read only but for downloading and deleting the Raw crawl.

**Import report**:
The list a Trial import, the Bulk import or a Later import leaves for workspace admins of what Asana held that did not arrive as it was: links to things not imported, owners and planning data a project's kind or team could not keep, status updates dropped (all of a Backlog's, and any with a status Hasana lacks), cut to fit or left without their author, tasks with comments whose author Asana did not name, comments on status updates, projects that arrived Private because Asana did not say who may see them, portfolios left out because Asana archived or did not share them, items of a portfolio left out, and who lost editing on a portfolio or, as an Asana team, reading it. It also lists the start dates and Dependencies Hasana could not keep. Of Goals it lists those given a period or measured by hand because Hasana lacks Asana's way, connections and items lost with both figures, owners and editors lost; of Task templates, missing assignees, subtask details, people, projects and files; and every Asana project template, with the newest imported project made from it. It says once that Forms, Rules and comments on goals were not brought in. Each load has its own, read on the import page project by project and portfolio by portfolio, what holds for the whole load first, also once the import is closed; it goes with its load, when a trial is removed or a load that stopped or failed removes what it added.
_Avoid_: Import log

**Skipped project**:
An Asana project a workspace admin unticked before the crawl, so it is neither crawled nor imported; ticking it and crawling again brings it in later, fresh.
_Avoid_: Ignored project

**Import stamp**:
The load and the Asana id kept on each imported project, portfolio, goal, task template, task and tag, so a load is removed exactly and a later load can tell what an earlier one brought in.

**Imported plan**:
What an imported project keeps of its Asana planning. A Delivery project keeps its start date, its due date as Target finish, its completion with Asana's date, and its Milestones with their assignment, dated or not; nobody is told of one whose date passed before the import. A Backlog keeps none of these nor its status updates, its milestones arrive as ordinary tasks with their Due dates, and one completed in Asana arrives archived; the Import report lists each loss. Tasks keep their Start dates in either kind. A Dependency arrives with Asana's type, finish to start where Asana gave none, only between two tasks of the same load; one whose other end is missing or deleted or that Hasana's rules refuse is dropped, and no Later import restores it. A project archived in Asana arrives archived whichever its kind.
_Avoid_: Imported schedule

**Imported status update**:
A status update of an Asana project that arrived in its Delivery project, marked From Asana, with one of the same six statuses, Asana's author and posting time, and no frozen progress. Its Next steps section is what's next and its other sections, each starting at a line that is one of Asana's headings or wholly bold, the current progress. It tells nobody, is in no Project activity and arrives leaving the project completed or open as Asana had it; a project completed in Asana stays completed whatever updates are then edited or deleted, until someone reopens it or posts another status than Complete. A project that has any starts on the 2 week Status cadence, its first update due at the end of the first full period after the import, and one that has none starts with it off. Comments on it in Asana are not brought in.
_Avoid_: Migrated update

**Former Asana user**:
Who an Imported status update shows as its author when Asana names nobody or somebody it no longer lists among its users; no person is made for an author, and the update names nobody even when somebody Asana no longer lists arrived as a deactivated person from the tasks they were assigned, followed or commented on. The Import report lists the name Asana gave. An imported comment shows one too when Asana does not say who wrote it: nobody holds its author's rights, and the Import report lists its task once. A comment whose author Asana names but no longer lists keeps that name, as a deactivated person.
_Avoid_: Unknown user, deleted user

**Imported from Asana**:
The one Activity entry of an imported task, dated the import; Asana's own change log is not replayed. The task keeps its Asana created and completed times, its comments keep their time and their Asana author, or show a Former Asana user, and likes on tasks, comments and Status updates arrive as Likes, telling nobody.
_Avoid_: Import history

**Project row**:
A crawled Asana project's row of the mapping: the Hasana team it goes to, prefilled with the best match of its Asana team's name, the kind it arrives as, prefilled Delivery project when Asana gave the project a date, a milestone or a status update and Backlog otherwise, completed or not, and where its sign-off stands. Every crawled project has one; a later crawl adds rows for new projects and keeps the rest, their kind too.

**Portfolio row**:
A crawled Asana portfolio's row of the mapping: the Hasana team it goes to, which is the one given most of the projects the portfolio lists itself, as the Project rows stand, until a workspace admin chooses another. It has none while teams tie or none of those projects goes to a team, and an import that would bring the portfolio in then refuses. A portfolio Asana did not share with the latest crawl keeps its row and team, though an import leaves it out; one archived in Asana has none. Only workspace admins see it, until the Bulk import is kept, nobody signs it off, and its team stays while a load runs.

**Goal team row**:
A row of the mapping for an Asana team that has goals: the Hasana team all of them go to, prefilled with the one most of that Asana team's projects go to, else the one its name matches, until a workspace admin chooses another. An import that would bring its goals in refuses while it has no team. Only workspace admins see it, until the Bulk import is kept, and nobody signs it off. Company goals have none: they arrive as Organisation goals.

**Sign-off**:
A signer approving a Project row, or sending it back with a note. The signer is a lead of the row's team or, while it has none, of the nearest team above with one, else any workspace admin. Only a workspace admin changes a row's team, which clears its sign-off. A workspace admin or a signer of the row changes its kind, which clears its sign-off too unless a signer of the row made the change. It is advisory: it never blocks a trial or bulk import, though a project with no team does. Each signer has one Inbox notice that counts the rows awaiting them and goes when none do; a row sent back is told to the workspace admins until it is signed or a change of its team or kind clears the sign-off.

**People table**:
The Asana users of the crawl, each joining the Hasana person with the same email (ignoring case) or arriving as a new person who awaits sign-in or an invite, or arrives deactivated. Every load creates the people it needs and they stay when a trial is removed or a load fails; no load sends an invite. Guests, leavers, users with no email and users whose membership the latest crawl was not told arrive deactivated, the last marked Membership unknown; one matching a deactivated person stays deactivated. A later crawl brings each row up to date and works out its arrival again, unless a workspace admin chose it; a choice to arrive active ends when the user has since left Asana, become a guest or lost their email to another Asana user. A later crawl's email replaces the row's, but not one a person in Hasana has, unless Asana now gives that one to another user; a crawl that gives no email leaves the known one. No crawl changes a person already in Hasana.

**Raw crawl**:
The copy of Asana's data and files exactly as fetched, kept for workspace admins to download, one project, with its status updates and task templates, at a time, with the teams, users, custom fields and tags every project uses and every portfolio Asana lists to the token (its items and members), every goal (its connections, members and Status updates) and the project templates, until one of them deletes it; deleting it is refused while a load runs. What those projects share goes with the last project's data. A link to a cloud drive is kept without its file.

**Crawl**:
The fetching of one Asana workspace into the Raw crawl, paced by Asana's rate limit. One runs at a time; any workspace admin may stop it, and crawling again after a stop or a failure skips what is stored, while crawling again after a finished one reads Asana afresh and keeps the files already held. A project unticked is left out. What Asana does not share with the token is counted, and the projects among it are named; a plan without portfolios or goals counts as having none.
_Avoid_: Sync, scrape
