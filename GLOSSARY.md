# Hasana

Hasana is an open-source, self-hosted work manager in the shape of Asana that keeps its portfolio, project and task model and changes how work is assigned across teams, how approvals work, and how completed work is filtered.

This glossary holds only the terms of Hasana's own domain, by the rules in [Write an entry](docs/agents/domain.md#write-an-entry).

## Organisation

**Organisation**:
The body that runs a Hasana install and whose people work in it; one install serves exactly one organisation.
_Avoid_: Company, tenant, customer

**Workspace**:
The single shared space of an organisation's install, holding all its teams, projects and tasks.

**Organisation setting**:
A workspace-wide rule with a default that only workspace admins change; one value for the whole workspace.
_Avoid_: Preference, config

**Change list**:
The record of organisation setting, sign-in, team policy and Intake Rule changes, of teams deleted, retired or brought back, and of what workspace admins do to a person's access: who changed what, from what, to what and when.

**Member capacity**:
The number of open tasks a member carries before triage shows them as full; an organisation setting. Unrelated to Weekly capacity.

**Weekly capacity**:
The most a member should carry in one week on a Workload, in tasks or in the sum of one Number or Duration field name; an organisation default per measure that may be set otherwise for one member.
_Avoid_: Workload capacity, capacity on its own

**Workload**:
A view of a team's or a portfolio's members by week, showing each member's dated, assigned, open tasks against their Weekly capacity. It counts all of a member's dated tasks, those outside the view as other work, by task count or by a Number or Duration field name matched across projects.

**Activity grid**:
A square for each day of a year, darker the more work was finished that day, for the organisation, a team, a portfolio or a project; never for a person. It counts the work its subject holds now, private work included as a number only. Pages head it Finished work.
_Avoid_: Contribution graph, heatmap, activity feed (Project activity and the Activity history are the records of changes)

**Backlog completion window**:
How many days of completed work a Backlog shows by default; an organisation setting.

**Due date reason preset**:
A named reason a workspace admin offers for changing a Due date.

**Workspace admin**:
A person who manages the workspace and its organisation settings.
_Avoid_: Admin user, superuser, owner

**Deactivated person**:
A person a workspace admin turned off: they can no longer sign in; their work and history stay.
_Avoid_: Disabled, suspended, deleted, offboarded

**Person picture**:
The picture everyone in the workspace sees of a person in place of their initials. It is one the person uploaded, or else the one from their account at the sign-in provider, or else their photo from Asana, unless they pick another. They or a workspace admin remove it, and then the initials show until the person chooses a picture again.
_Avoid_: Avatar, profile picture, photo

## Teams

**Team**:
A group of people that owns work; a person may belong to several teams, all equal, with a role in each.
_Avoid_: Home team, group (a group is the sign-in provider's)

**Team source**:
Where a workspace's team memberships and roles come from: managed in Hasana by default, or the sign-in provider's groups through a group mapping; one per workspace.

**Group mapping**:
A workspace admin's rule that members of one sign-in provider group hold a given role in a given team, or are workspace admins.

**Sub-team**:
A team placed under exactly one other team, its parent; teams nest to any depth, and a sub-team's members are not members of its parent.

**Retired team**:
A team a workspace admin has taken out of use once nothing in it was open: it takes no new work, while its people, history, links and access stay. An admin can bring it back.
_Avoid_: Archived team, deleted team

**Parent lead**:
The lead of a team, acting as lead of every team below it.

**Dispatcher**:
A person who triages a team's intake and assigns its members on the lead's behalf, in that team and every team below it.

**Guest**:
A role in a team whose holder sees and comments on that team's tasks shared with them and may request work, but is never assigned and never reviews.

**Departure**:
A person leaving a team: removed from it, by hand or through the group mapping, or deactivated, which leaves every team. A change of role is not one.
_Avoid_: Offboarding, leaver event

**Needs reassignment**:
An open task whose assignee is not in its Assignee team, after a Departure or never having been in it, or is deactivated. It stays assigned and is flagged, apart from the Intake, until it is reassigned or sent to another team, closed, or the person is an active member of the team.
_Avoid_: Orphaned task, unassigned (it keeps its assignee)

**Lead-only team**:
A team in which only its lead and Dispatchers, and those of teams above it, assign its tasks, not every member.

**Assignee team**:
The team a task is assigned to; its rules say who assigns the task, and until a task has one the owning project's team's rules do.

**Intake**:
A team's queue of open tasks assigned to the team with no person yet; a task needing reassignment is listed apart from it.

**Forward**:
Moving an intake item to another team's intake, keeping its requester; one without a requester gets whoever forwards it.
_Avoid_: Hand-off (that is an assignee passing their task to another team)

**Hand-off**:
An assignee passing their open task to another team, which adds them to the task's Request chain; the task waits in that team's Intake, unless they name a person there they may assign directly.
_Avoid_: Forward (that moves an Intake item nobody is assigned), Return (that keeps the team)

**Triage**:
What a team's lead or Dispatcher does with an Intake item: assign a member, Ask requester, Decline, Merge as duplicate or Forward. Other members at most Claim it or send it to another team.

**Ask requester**:
Asking an Intake item's Requester a question, kept as a comment on the task, which stays in the Intake. The task waits on the Requester until they comment on it, it is assigned to a person or it closes.

**Decline**:
Turning an Intake item down with a reason; the task becomes Rejected and its Requester is told.
_Avoid_: Decline to review (that is a reviewer's answer)

**Merge as duplicate**:
Closing an Intake item as Rejected because another task asks for the same work; each task's Activity history names the other, and the duplicate's Likes are added to the task that stays.

**Claim**:
A member taking an Intake item of their own team for themselves, while the team allows claiming.
_Avoid_: Pick up, self-assign

**Suggested assignee**:
A person in another team named when assigning that team, or asked for by someone who may not assign them directly; the team's lead or Dispatcher decides whether to assign them.

**Triage target**:
How many Working days a team aims to triage an Intake item within; set by its lead as a Team policy.

**Form**:
A set of questions of one project, or of a Project template that copies them to new projects. It turns each submission into a task, or, filled in when a team is assigned, puts its answers on the task at hand; the task remembers it. It assigns a team's Intake or nobody, never a person. The task's name comes from a required question or a **name pattern** of answers, the sender's name and the Form's.
_Avoid_: Intake form (a Form a team offers is still a Form), survey, template

**Public form**:
A Form open to anyone with its link, without an account; it sends its tasks only to its own team's Intake or to nobody.
_Avoid_: Portal, external form, Public project (that is about who reads a project)

**Outside request**:
A task sent through a Public form by someone without an account, marked Outside for good. It has no Requester until someone inside sends it to another team.
_Avoid_: Guest request (a Guest has an account), anonymous task, external ticket

**Offered form**:
A Form of a team's own project, sending to that team's Intake, that is shown as one of the team's request types to whoever assigns the team.
_Avoid_: Request type (on its own), team form

**Form requirement**:
A Team policy under which someone outside the team, or an Agent, assigns it a task only by filling in one of its Offered forms. Hand-offs, Forwards, Rules, Task templates, other teams' Forms and Repeats go through without one.
_Avoid_: Intake form required

**Rule**:
Something a project, a team's Intake or a person's My Tasks does by itself: one trigger, optional conditions written as a filter, and actions in order, which may end in Branches, of which the first that matches runs. A trigger is something that happens to a task, or a day counted from one of its dates. No Rule asks for or answers a Review.
_Avoid_: Automation, workflow, Review rules (what a project says about its reviews), Approval rule

**Branch**:
One of the alternatives a Rule's actions may end in: an If or an Otherwise if with conditions of its own, or the Otherwise for the tasks none of them match. It has actions, and may end in Branches too.
_Avoid_: Path, fork, sub-rule

**Rule run**:
One time a Rule ran on a task: when, what set it off, which Branches the task took, and which actions were done, perhaps with a note, or skipped and why. A change that missed the Rule's conditions is no run. The task's Activity history keeps the changes themselves.
_Avoid_: Execution, log

**Needs fixing**:
The mark on a Rule that names something it can no longer use, such as a removed Section, a Retired team, a person who left the team or a Template role nobody filled. Missing actions are skipped while the rest runs; a missing trigger or condition, one of any Branch included, stops the Rule until it is fixed.
_Avoid_: Broken rule, failed rule

## Tasks

**Delivery project**:
A project, owned by one team, that has an end: it may have a start date and a Target finish, owns any Milestones, and is completed in Hasana by posting a Complete Status update. Its open tasks stay open when it completes.

**Target finish**:
The optional day a Delivery project is planned to end. The project is late once it has passed while the project is not completed; the first one ever set is kept through later moves.
_Avoid_: Project due date

**Milestone**:
A task marked as a point a Delivery project reaches, owned by that project and reached by completing it, though a Rejected one is dropped. It may have a date but never a Start date; that date is not a Due date commitment, so it keeps no original and moves without a push or a reason.

**Backlog**:
A project, owned by one team, that never ends. Its List view shows open tasks and those closed within the Backlog completion window by default.

**Archived project**:
A Delivery project or Backlog put away, and able to be brought back: it leaves navigation, the default project list and project pickers, but still opens and changes as before and its tasks still count. It owes no Status update while archived.

**Completion filter**:
The choice, on a project's views and the calendar of My Tasks or a team, of which tasks show by whether they are completed: Incomplete, Incomplete plus completed within a window, Completed only within a window, or All. A filter that asks for completed tasks shows them whatever the choice.

**Completed task**:
A task whose status is Done, Approved or Rejected. Every other status leaves it open, Changes requested and Review rejected among them, because the assignee still has to rework or reject the task.
_Avoid_: Resolved task

**Review path**:
The statuses in which a task can go many ways: In review, Awaiting decision, Changes requested, Review rejected, Approved and Rejected. A task in To do, In progress or Done is on the **simple path**, between open and Done.

**Done group**:
The view option that gathers every completed task of a project's sections into one group at the end, instead of leaving each in its section.

**Public project**:
A project every person in the workspace may read, with its tasks; the default.
_Avoid_: Open project

**Private project**:
A project only workspace admins, the people who work on its owning team's projects (its members, leads and Dispatchers, and the leads and Dispatchers of every team above) and its Project members may read, with its tasks.
_Avoid_: Hidden project, restricted project

**Project member**:
A person added to a Private project so that someone outside its owning team may read it and its tasks; a project member may not change it.
_Avoid_: Collaborator, guest (a guest is a team role)

**Portfolio**:
A named collection of projects and other portfolios, belonging to one team; Public or Private as a project is. An item may sit in many portfolios, but a portfolio never inside itself, and being listed in one grants nothing on the item.
_Avoid_: Program, folder

**Portfolio rollup**:
What a portfolio sums up for a reader, on its own page, in the list of portfolios and in its row in a parent, over the projects they may read in it at any depth: how many stand at each status, have none or are late, and the earliest start and latest Target finish.
_Avoid_: Aggregate, totals

**Access request**:
A reader's request, from a portfolio's or a Goal's banner of items they may not read, to be added as a Project member, Portfolio member or Goal member of one of them. The owning team's lead and Dispatchers answer it in Team intake (a lead above while the team has none), or workspace admins for an Organisation goal.
_Avoid_: Share request, permission request

**Portfolio member**:
A person added to a portfolio so that they may read it while it is Private; a portfolio member may not change it, and reads none of the projects in it by that alone.
_Avoid_: Portfolio viewer, collaborator

**Portfolio field**:
A Text, Number or Dropdown field that belongs to one portfolio, with a value per project or portfolio in it; the same project may hold different values in different portfolios.
_Avoid_: Custom field (that belongs to a project and is valued per task)

**Goal**:
A result aimed for in a Goal period, belonging to one team, or to none as an Organisation goal; Public or Private as a portfolio is. It connects sub-goals, projects and portfolios, each with a weight and none gaining access by it, and closes as Achieved, Partly achieved, Missed or Dropped.
_Avoid_: Objective, key result, OKR, target

**Organisation goal**:
A Goal no team owns, made and changed by workspace admins and the leads of teams with no team above them.
_Avoid_: Company goal

**Goal owner**:
The one person a Goal may name as answerable for it, its maker by default. Being named does not by itself let them change an Organisation goal, only post its Status updates and set its current value.

**Goal period**:
The year, half, quarter or custom dates a Goal runs for; every goal has one. Years start in the month an organisation setting names, January by default.
_Avoid_: Time period, cycle

**Goal progress**:
How far a Goal is, measured one way: by hand as a percentage or a number with a unit, from its sub-goals, or from the Milestones reached in its Delivery projects; or not at all. It is the same for every reader, private items counted. Values set by hand or brought by an import, and the one an automatic goal is at each day, are kept on its **progress line**.
_Avoid_: Metric, score

**Goal activity**:
A Goal's record of its own changes, each with who and when. Values set by hand are kept on its progress line instead.
_Avoid_: Goal log, goal history

**Goal member**:
A person added to a Private goal so that they may read it; a goal member may not change it, and reads nothing connected to it by that alone.

**Project headline**:
The one line that sums up a project in a portfolio's row and heads its Overview: a Delivery project's task progress, status and Target finish, or a Backlog's Backlog health.
_Avoid_: Project summary, project card

**Project owner**:
The one person a project may name as answerable for its Status updates, its creator by default, from among the people who work on the owning team's projects.
_Avoid_: Project lead, project manager

**Status update**:
A Delivery project's posted report of how it is going: On track, At risk, Off track, On hold, Complete or Dropped, with text and its progress frozen as it was when posted. A Goal posts them too, with its own closing statuses and no comments; a Backlog posts none and shows its Backlog health.
_Avoid_: Status report, check-in

**Status cadence**:
How often a Delivery project or a Goal owes a Status update, in calendar periods: weekly, every 2 weeks, monthly or off, with the quarters of the goal year also for a Goal. An update is due on the last Working day of each period, and any posted in the period counts.

**Status late**:
A Delivery project whose Status update is past its due day: a late mark shows beside its last status, or the lack of one, until an update is posted. A Goal is never Status late.

**Backlog health**:
What a Backlog shows in place of a Status update, counted live and the same for every reader: its open tasks, subtasks not counted, the age of its oldest open task, and how many tasks it completed within the Backlog completion window.

**Overview**:
A project's tab that says what the project is and how it stands, headed by its Project headline: among others its Project description, Project roles, Key resources, latest Decisions and Project activity, and a Delivery project's Milestones and Status updates.
_Avoid_: Project home, project brief

**Project activity**:
A project's record of its own changes, shown on its Overview, each with who and when: such as its dates, completion, Status updates, Milestones, roles, settings, Recorded decisions, Forms and Rules. A Goal has its Goal activity; portfolios, templates and teams keep no such record.
_Avoid_: Project log, project feed

**Project description**:
The text on a project's Overview saying what the project is for.
_Avoid_: Project brief

**Project role**:
A person named on a project's Overview with a label of free text, such as "Designer", at most one per person. A role grants nothing and tells nobody.
_Avoid_: Project member (that grants reading a Private project), project team

**Key resource**:
An Attachment on a project itself, shown on its Overview.
_Avoid_: Project file, project link

**Project template**:
A team's saved setup for new projects of one kind, Delivery project or Backlog, holding such things as sections, fields, views, forms, rules and Template roles but never tasks. A project made from it keeps no tie to it.
_Avoid_: Blueprint, project copy

**Template role**:
A label in a Project template, such as "Designer", that is filled with a person or a team, or skipped, each time the template is used. A person who fills it becomes that Project role.
_Avoid_: Project role (that is a person on a real project), placeholder

**Pin**:
A project, portfolio, team or named view a person keeps in their own menu, in the order they choose; it is theirs alone and gives no rights.
_Avoid_: Favourite, starred project, bookmark

**Visibility**:
The one check of whether a person may read an item, reused by every view, search, attachment, Inbox and agent path. An item a person may not read is shown as if it did not exist, except where it is named only as a private item of its kind or counted in a bare number. A task is read through any project that lists it, and by those tied to it, such as its Requester, assignee, Followers and reviewers.

**Section**:
A named group of a project's tasks, or of a task's subtasks, kept in an order. A task's section in a project is part of its Home; a task may sit in no section.

**Section progress**:
How many of the tasks listed in a project's section are Completed tasks, subtasks left out unless the project lists them, whatever a filter hides. A Backlog's sections show instead their open tasks and those completed within the Backlog completion window.
_Avoid_: Completion rate, percentage

**Home**:
A project, and optionally a section of it, that a task is listed in. A task has one or more Homes, but its owning project's team keeps the rights over it; a subtask inherits its parent's Homes and can be added to other projects.
_Avoid_: Multi-homing, location

**Custom field**:
A named field of kind Text, Number, Dropdown, Date (a day) or Duration (hours and minutes) that belongs to one project and whose value is set per task. A task shows the listed fields of the Homes its reader may read.
_Avoid_: Property, attribute

**Tag**:
A coloured label that people put on tasks: one for the whole workspace, matched by name without regard to case, and offered by the projects that list it. A task shows a Tag only while one of its Homes lists it.
_Avoid_: Label, Mention

**Named view**:
A page's layout, filter, sort, grouping and shown Tags and Custom fields saved under a name. A project's, an Intake's or a team calendar's are shared with every reader of the page, and one may be marked its default; My Tasks' are personal.
_Avoid_: Saved view, custom view, tab (a tab is a layout)

**Subtask**:
A task under another task, owned by the project that owns its parent, in one of its parent's sections or in none.

**Mention**:
A link in a text that names a person, task, team, project or portfolio and shows its current name, or a private item of its kind ("Private task") to a reader who may not read it. Mentioning a person can make them a Follower; mentioning a task relates it (see Related task).
_Avoid_: Tag, @-name

**Comment**:
What a person or a Rule writes on a task, with Attachments, or on a Status update, without them. Its author may edit it, which shows as "edited". Anyone who can read the task or the update's project may add one; only those on a task record their Mentions and make Followers.
_Avoid_: Reply, Note

**Like**:
One person's thumbs up on a task, a Comment on a task or a Status update. It tells nobody, makes nobody a Follower and gives no say in a Review or a Decision.
_Avoid_: Reaction, vote, favourite

**Appreciation**:
A playful celebration that a person gives a task closed as Done or Approved to thank the assignee it had then; one per person per task and never from its assignee. In Arabic: شكر.
_Avoid_: Like (that is the thumbs up), kudos, celebration (that is the animation it plays), badge (it shows as a sticker)

**Activity history**:
A task's record of its changes, who made each and when, shown in one line of time with its Comments. A change made by GitHub or a Rule shows as made by it; undoing a change erases its entries.
_Avoid_: Audit log, Change list (that is the organisation setting and team policy record)

**Requester**:
The person who asked for a task's work: whoever assigned it to a team, or the sender of the Form that made it; for a separate task a Rule makes, or a subtask it sends to an Intake, the Requester, or else the creator, of the task that set the Rule off. They read and follow the task whatever its projects' visibility; an Outside request has none until someone sends it to another team.
_Avoid_: Review requester (that is the review's Author)

**Requested date**:
The date the Requester needs a task delivered.

**Due date**:
The date a team commits to deliver a task, against which lateness is measured. It is paused while the task waits on reviewers or a decider and nothing is back or left with the assignee (see Due date pause).
_Avoid_: Committed date (in screens; the requirements use it as a synonym)

**Due date pause**:
The time a task waits on the reviewers of a Work review or the decider of a Decision request, with nothing left for the assignee to deliver, while its Due date stands still and it is not late. When it ends, the Due date and Original due date normally move out by the paused Working days, at least one unless such waiting already moved the Due date that day; optional Deliverables never affect it.
_Avoid_: Freeze, hold

**Working day**:
A day of the organisation's one work week, in the organisation's time zone; holidays and personal leave still count as working days.

**Original due date**:
The first Due date the team committed to, kept when the Due date is pushed by hand, by a Rule or by a shift; it moves only with the time a task waits on reviewers or a decider.

**Push count**:
How many times a person or a Rule moved a task's Due date later, less the moves undone; moves made by a shift are Shift pushes.

**Shift pushes**:
How many times a shift moved a task's Due date later, less the shifts undone, counted apart from its Push count.

**Date change**:
One move of a task's Start date, Due date or both, with the shifts it made. Whoever made it may undo it for five minutes, which erases its activity entries and pushes, unless a date it moved has changed since.
_Avoid_: Reschedule

**Start date**:
The day a task's work is planned to begin, on or before its Due date; a task has one only while it has a Due date. Lateness is never measured against it, and changing it is not a push.

**Dependency**:
A link saying one task, the **blocked task**, waits on another, the **blocking task**: finish to start unless it names another type, and never in a circle. It warns but does not stop the blocked task from starting or completing, and does not pause a Due date.
_Avoid_: Blocker (that is the blocking task, not the link)

**Shifting**:
Moving a task's dependents later when its dates move later, as the **Shift mode** of each dependent's owning project chooses: None, Maintain buffer (every gap kept) or Consume buffer (only dependents that would overlap move). Moving a task earlier never moves a dependent.
_Avoid_: Auto-scheduling

**Related task**:
A task linked to another with no direction and no effect on either: it never blocks, shifts dates or warns. Added by hand, by newly mentioning a task in a description or Comment, or by a Rule that makes a separate task; afterwards the link and the Mention live apart.
_Avoid_: Linked task, Relation, Dependency (that blocks)

**Recurring task**:
A task with a Repeat: the first time it is completed, its next copy appears and the Repeat moves to the copy, so the completed task keeps none. No task above or below it may have a Repeat.
_Avoid_: Series, occurrence

**Scheduled date**:
The date a Repeat's pattern last gave: the task's Due date when the Repeat is set or its pattern changed, then the date of each copy. Moving the Due date by hand does not move it.

**Repeat**:
The pattern that dates a Recurring task's next copy, counted from the Scheduled date (the next occurrence strictly after the completion day) or, for after completion, from the completion day. It needs a Due date.

**Task template**:
A saved task of one project or Project template, with its subtasks, that new tasks are made from; its Start and Due dates count Working days from the day it is used. A task made from one keeps no tie to it.
_Avoid_: Recurring task (that makes its own next copy), Draft

**Request chain**:
The people a task has passed through by hand-off, from its Requester to its assignee; a Forward, return or Claim adds nobody. The person just before the assignee, else the assignee, decides which Review types the task offers, and gets it back once they or their team approved its Work review and no Expected deliverable is missing; with nobody assigned, the Requester decides, else the person asking.

**Follower**:
A person who receives a task's updates and may read it, its subtasks and its parent tasks whatever its projects' visibility. People follow by choice, or by being its Requester, assigned it, handing it off, newly mentioned, newly asked to answer a Wizard round or added by a Rule.
_Avoid_: Collaborator

**Agent**:
An AI assistant, or the Hasana CLI, that a person connects to Hasana, acting as them with their rights, or only reading with them; its actions are shown as theirs, marked "[bot]" after their name. It may triage, tidy the Inbox, send Forms and answer Wizard rounds, but builds no Forms and only reads Goals and Rules; it gives verdicts and answers Decision requests only when connected to review.
_Avoid_: Bot account (an agent has no account of its own)

**Actor**:
Who makes a change, a task, a comment or a notice: a person, their Agent, or something that is no person, such as GitHub, a Rule, a date that passed or whoever sends an Outside request. One that is no person acts under its own name and is never a Requester, an assignee or a Follower.
_Avoid_: User, system user, service account

**Attachment**:
A file or a link to an outside service on a task, comment, Review round, project (a Key resource), Task template or Private note, downloadable by the people who can read what it is on. A file pasted into the text of one of these is one too, and stays one when taken out of the text.
_Avoid_: File (a link attachment has no file), Version (a same-named upload is a separate attachment)

**Text picture**:
A picture that belongs to a text itself: the description of a Goal, of a Project template or of a task in a Task template, or the introduction of a Form, and one that a Project's description took over from a Project template or another text. Whoever may read the text sees it. Unlike an Attachment it goes 30 days after leaving the text, or after a day if no saved text showed it; a draft keeps it.
_Avoid_: Attachment, inline image, embedded picture

**Wizard round**:
A Decision Wizard questions file on a task that people answer in Hasana, each with one set of answers of their own; a finished set becomes an Attachment, the **answers file**. It never blocks completing the task and is never corrected, only closed and asked anew.
_Avoid_: Round on its own (that is an asking of a Review), Decision request, Questionnaire, Form

**Deleted**:
A task, project, Goal, Form, Project template, Task template, attachment or comment removed from every view and search but kept for 30 days, during which a workspace admin can restore it or purge it at once. A Rule, a portfolio, a Status update and a team are never Deleted in this sense: deleting one is final.
_Avoid_: Trashed, Archived (an archived project stays visible)

## Inbox

**Notice**:
What Hasana tells a person when something happens that concerns them, such as being assigned a task or mentioned; produced once, kept in the Inbox, and sent on through the Notice channels its recipient turned on for it, except that of an Appreciation, which stays in the Inbox.
_Avoid_: Notification, alert

**Notice channel**:
A way a notice leaves Hasana for its recipient besides the Inbox: Slack or push. It also carries the reminder of the Daily routine, which is no Notice.
_Avoid_: Integration, notification settings

**Slack link**:
What a person makes by signing in to their one account in the Slack workspace the organisation connected, so that their notices can reach them there.
_Avoid_: Slack member, matched account

**Slack tie**:
What a workspace admin says of whose a Slack account is, so that a **Daily check** recognises a person who has no **Slack link**; no notice goes through it.
_Avoid_: Slack member, matched account, admin's link

**Daily check**:
A report posted in one Slack channel on Working days that shows, for each member of the channel it does not skip, figures about their open tasks and whether they posted in the channel that day.
_Avoid_: Daily report, standup, digest

**Skip date**:
A date on which a Daily check posts no report, or on which nobody has the Daily routine, such as a public holiday; it stays a Working day for everything else.
_Avoid_: Holiday, day off, exception

**Reminder hour**:
The hour, in the organisation's time zone, from which reminders tied to a date are sent through the Notice channels that day and the Daily routine appears; the Inbox has the reminders from the start of the day.
_Avoid_: Quiet hours

**Daily routine**:
The steps a person goes through at the start of a Working day, each done by the work itself.
_Avoid_: Morning ritual

**Today's update**:
What a person writes that they will do today, as a step of their Daily routine.
_Avoid_: Status update (that tells how a project goes), Private note

**Inbox**:
A member's own list of notices, split into Inbox queues, which nobody else reads but their own Agents. When one change and the Rules it sets off concern a member in several ways on one task, they get one item, for what asks most of them, and one more when it replaced words they had saved in its description. A later reminder of the same thing, or comment on the same task, replaces the earlier one.

**My Tasks**:
A member's own page of the tasks assigned to them and the tasks whose Work review verdict, decision or Wizard round answers they owe or, stalled, must ask somebody else for, grouped into Recently assigned and the member's own My Tasks sections. Until the member makes a section, it groups by due date instead: today with what is late, this week, later and no due date.

**Person page**:
A page for each person of the workspace, open to everyone in it: their name, picture and teams, and the tasks assigned to them that the reader may read. It shows nothing the person arranges for themselves, unlike their My Tasks.
_Avoid_: Profile, user page

**My Tasks section**:
A group a member makes on their own My Tasks to sort their work, which only they see. Only the member or one of their own Rules moves a task between sections.
_Avoid_: Section on its own (that is a project's), folder, list

**Recently assigned**:
The fixed first group of My Tasks, where a task arrives when it is newly assigned to the member or newly asks something of them, unless it already sits in one of their My Tasks sections, and stays until they or one of their own Rules move it.
_Avoid_: New (that is an unseen Inbox item), Inbox

**Your move**:
What the member must act on among their My Tasks: tasks they owe a verdict, decision or Wizard round answers on, stalled ones left to them as lead, and open tasks of theirs not waiting on others. A quick filter, not a group. One no longer waiting is marked **Back to you** unless a lead has the move. An open task says it to who it waits for: a triager, its Requester, a review's Author or a lead.

**Waiting on others** (tasks):
The tasks assigned to the member that wait on a reviewer, a decider or a finish to start blocking task; one the member owes an answer on is their move instead. Wider than the Due date pause, which needs every Deliverable that is not optional to be with its reviewers and nothing left to deliver.

**Home page**:
The page a member opens Hasana on: its parts, such as the Today strip, in the order and widths they chose. One with nothing to show stays in its place as a slim card, and a member without work first sees what they can begin with.
_Avoid_: Dashboard, Home (that is a project a task is listed in)

**Private note**:
A titled text, with files, that a person keeps on their Home page and nobody else reads, workspace admins and their own Agents included.
_Avoid_: Draft (that is text begun on a task, project, goal, Status update or form and not posted yet), Comment

**Today strip**:
The part of the Home page with what the member should see to today: tasks, verdicts, decisions and Status updates of theirs that are due today or late, Wizard rounds they are asked to answer, and items past the Triage target in the Intake of teams they lead or dispatch for directly.

**Inbox queue**:
One part of the Inbox: Assigned to me, Team intake (what a team's lead or Dispatcher must handle), Reviews for me (verdicts, decisions and Wizard round answers asked of the member), Waiting on others (what happens on tasks they requested, and answers they wait for) or Activity (everything else).

**Inbox group**:
Two or more items of one Inbox queue shown as one row with a count, which have in common their kind, their day and the person they come from, or the Rules of one project, one Intake or their own My Tasks; outside requests group by their Form. Not every item groups, and one that asks the member for an answer never does.
_Avoid_: Bundle, digest, thread, stack

**New**:
An Inbox item its recipient has not seen since it came, came back from its snooze or another person appreciated the task it tells of. What is done to its task, broken Rule or Daily check and leaves nothing to do ends New too, but the item that tells an assignee of their task stays New when somebody else closes it. An Inbox group is New while any item in it is.
_Avoid_: Unread

**Snooze**:
Putting an Inbox item away for a chosen time, after which it returns to its queue as New, or as seen when a change dealt with it meanwhile.

**Archive**:
Taking an Inbox item out of its queue until its recipient moves it back; it does not affect the task.
_Avoid_: Delete (an archived Inbox item is not Deleted)

## Reviews

**Review**:
A request for a verdict on a task, answered in numbered rounds; it is either a Work review or a Decision request.
_Avoid_: Approval, approval subtask (for the Review itself)

**Work review**:
A Review asking whether the task's output is good to use or merge, in one or more Deliverables; at most one per task. Its outcome comes from the Deliverables that are not optional, and only it gives a task the statuses In review, Changes requested, Approved and Review rejected.

**Deliverable**:
One part of the work under a Work review, such as code or a video, with its own reviewers, Approval rule, rounds and verdicts. An optional one is reviewed like any other but neither holds up the review nor sends the task back.

**Deliverable kind**:
A team's named sort of Deliverable, such as Link, Figma file or GitHub pull request, which says what it carries (a link, an uploaded file or a Pull request) and how it shows; teams below inherit it, a built-in one while they have not saved their own. A Deliverable with no kind is plain work that goes by its name or its place in the review.

**Expected deliverable**:
One thing wanted from a task at the least, listed on it by its asking side or a Rule, or on the task a Task template makes; not a Deliverable, which is work under review.

**Reviewer**:
A person named to give a verdict on a Deliverable, never its Author, nor the assignee when it is handed over for an Expected deliverable. Outside their own teams an Author usually names a team instead, whose lead or Dispatcher routes it to a teammate. A reviewer may **Hand to a teammate** or, unless a Required reviewer or that assignee, **Decline to review**.

**Required reviewer**:
A person a project requires on its Deliverables that are not optional, whose Approve is needed whatever the Approval rule says; never on their own work, nor on a Pull request.

**Stand-in**:
A teammate who took a Required reviewer's review over, and whose Approve counts as theirs on that Deliverable, in its later rounds too.

**Round**:
One submission of a Deliverable, or one asking of a Decision request, within a Review; numbered from 1, and asked for again once the previous one is decided or over. On a Deliverable's round the Author may write the reviewers a note, such as what changed.

**Stale approval**:
An Approve given on a round before the current one, or before an Attachment of the current round was put on or taken off, so for work that changed since. The project says whether it still counts. Objections never go stale.

**Verdict**:
A reviewer's answer on a Deliverable's current round: Approve, Request changes or Reject, one standing per reviewer per round, which they may change until somebody acts on it, or a Comment, any number. Any Reject rejects the Deliverable; otherwise any Request changes sends it back. A Pull request takes none in Hasana.

**Approval rule**:
How many Approves a Deliverable needs, chosen per request: all reviewers (the default), any one, or a number of them.

**Decision request**:
A Review asking one decider which way to go: a question, optionally with options and their trade-offs, answered once with a Decision. A task may have any number. The decider is one person, not the Author, or a team whose lead or Dispatcher routes it to a teammate.
_Avoid_: Decision (for the request itself; a decision is its outcome)

**Decision**:
The decider's answer to a Decision request: an option picked, an answer written, "None of these, revise" or "Decline the proposal". Every outcome but "None of these, revise" closes the request.

**Recorded decision**:
A decision made outside Hasana, such as in a meeting, recorded on one project: what was decided, why, by whom and when, and the tasks it is about. It may be withdrawn, and may supersede earlier Recorded decisions or Decisions on the same project.
_Avoid_: Decision (that is the answer to a Decision request), decision log entry

**Decisions tab**:
A project's list of what is settled: the Decisions of the tasks it lists and of their subtasks, and its Recorded decisions.
_Avoid_: Decision log, decisions page

**Required**:
A Decision request the task cannot be completed past until it is decided or withdrawn. One that is not Required holds up no completion, and is withdrawn when the task completes.

**Pull request**:
A Deliverable of the GitHub pull request kind, linked by its address: GitHub alone decides it, not Verdicts in Hasana, though the Author may name reviewers instead when GitHub cannot be read. Its state there is its own, apart from the state of the Work review, and may move on after that is over.
_Avoid_: PR review, merge request

**Review rules**:
What a project says about the Work reviews of the tasks it owns: whether approval completes the task, whether Stale approvals count, whether a Pull request must be merged and not only approved, and its Required reviewers.

**Review type**:
A team's named preset of a Work review or Decision request, such as "Fixed needs verify": its default reviewer, Review due date in Working days, verdict names and Approval rule or answer wording, and the Deliverable kind it starts with. Teams below inherit it, and whoever asks may change every default.

**Author**:
The person who asks for a Review or submits a round of it, usually the task's assignee.
_Avoid_: Review requester, submitter

**Review due date**:
The date a reviewer should give a verdict by, one per Deliverable, set in Working days unless the Author names it. A late review is the reviewer's lateness, or the unrouted team's, not the assignee's. A decision's answer-by date follows the same rules.

## Views and filters

**Saved view**:
A named record of a page's layout (list, board, calendar or timeline), filter, sort, grouping and shown Tags and Custom fields. The Page default is the one a page opens on; further ones are Named views.
_Avoid_: Saved search, preset

**Page default**:
The Saved view a page opens on unless its link names another filter, view or sort. It is shared on a project page, an Intake page and a team's calendar, and personal on My Tasks and the Inbox; "Me" in a shared one means each viewer.
_Avoid_: Saved filter, home view

**Ready-made filter**:
A filter for a common question that Hasana keeps, such as Requested by me, Late (excluding review wait) or Stale approvals. Lists of tasks offer it among their quick filters, where Waiting on me is called Your move.
_Avoid_: Preset, smart filter

**Saved search**:
A search, with its words, its filter and the number of a Report it lists, that a person keeps under a name in their own sidebar and that runs again each time it opens. Only its owner may change it; anyone with its link sees the results they may read.
_Avoid_: Saved filter, smart folder

**Selection**:
The tasks a person has picked on one page to change together: a change is made to every one of them or to none. In the queues of the Inbox it holds items instead, which are only put away or moved back and whose tasks never change; the Intake view there selects tasks. Unlike a Saved view, it is never kept.
_Avoid_: Multi-select, bulk edit, batch

## Reports

**Report**:
A page of durations and Late review figures over a period, for a team with the teams below it, a project, a portfolio, or oneself (Me).
_Avoid_: Dashboard (charts people build), Status update, Import report

**My report**:
A person's own Report (Me), which only they open: what became of the reviews and decisions asked of them in the period, and the whole Cycle time of the tasks that were theirs at completion. It never tells how often they approve or send back.

**Ask**:
One asking of a Review round or a round of a Decision request: who was asked (a person, an unrouted team or GitHub), when it reached them, the date they had, and when and how it ended. Routing, handing over, a changed reviewer and a new round each end one ask and start another.
_Avoid_: Assignment, review request (that is what the Author sends)

**Cycle time**:
How long a completed task took, from when it was first given to a person (or its later Start date, or In progress if that came first) to its last completion, made of Working time and Review wait. It leaves out Intake wait, days outside the work week and the time between a completion and a reopening. Milestones and Rejected tasks have none.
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
A Review round, or an asking of a Decision request, answered after its due date or still unanswered past it. In a Report it belongs to whoever answered it, else to whoever it last waited on (a person, an unrouted team or GitHub), and also to a team that routed it late.
_Avoid_: Overdue approval

**Former member**:
A reviewer whom a Report counts without a name: a deactivated person or, among the reviews a team gives, one who left that team or became its Guest.
_Avoid_: Ex-member, inactive user

## Migration

**Bulk import**:
The one-time move of every crawled project, with the crawled portfolios and Goals, into a workspace that has no tasks yet, unlike a Trial import, which is removed again, or a Later import of one project.

**Load**:
One run that brings the Raw crawl into Hasana: a Trial import, the Bulk import or a Later import. Only one runs at a time, and never beside a Crawl.

**Trial import**:
A Load of any crawled projects with a team, with their portfolios and Goals, into the live workspace to check the mapping before the Bulk import, then removed with everything it added. One stands at a time.
_Avoid_: Test import, sample import

**Later import**:
The Load of one crawled project not yet in Hasana, run on its own after the Bulk import. A task already imported through another project only gains this one as another home, and it brings in no portfolio and no Goal.
_Avoid_: Re-import, partial import

**Imported approval**:
An Asana approval subtask whose approver arrives as a person, turned into a Deliverable of a Work review on its parent task, with the approver as reviewer; any other approval becomes an ordinary task. A pending one of an open task opens a round; a decided one is history only.

**Closed import**:
The import after a workspace admin closed it for good: it can never be opened again, only read and its Raw crawl downloaded or deleted.

**Import report**:
The list each Load leaves for workspace admins of what Asana held of its projects, tasks, Task templates, portfolios and goals that did not arrive as it was. It names every Asana project template, with the newest imported project made from it, and says once that Forms and Rules are not brought in.
_Avoid_: Import log

**Skipped project**:
An Asana project a workspace admin unticked before the crawl, so it is neither crawled nor imported; ticking it and crawling again brings it in later, fresh.
_Avoid_: Ignored project

**Imported plan**:
What an imported project keeps of its Asana planning: a Delivery project its start date, Target finish, completion and Milestones, a Backlog none of these. Tasks keep their Start dates in either kind, and a Dependency arrives only between two tasks of the same Load.
_Avoid_: Imported schedule

**Imported status update**:
A status update Asana held that arrived with its Delivery project or goal, marked From Asana, with Asana's status, author and posting time and no frozen progress, except the final figure on one that closed a goal. It is in no Project activity and never changes whether a project is completed; the update an import makes itself to close a goal is none.
_Avoid_: Migrated update

**Project row**:
A crawled Asana project's row of the mapping: the Hasana team it goes to, the kind it arrives as (Delivery project or Backlog), whether it is completed, and where its Sign-off stands. Every crawled project has one.

**Goal team row**:
A row of the mapping, seen only by workspace admins until the Bulk import is kept, for an Asana team that has goals: the Hasana team they go to, prefilled with the one most of its projects go to, else the one its name matches. An import that needs a row without a team refuses; a company goal has no row and becomes an Organisation goal.

**Sign-off**:
A signer approving a Project row, or sending it back with a note. The signer is a lead of the row's team or, while it has none, of the nearest team above with one, else any workspace admin. It is advisory: it never blocks a trial or bulk import.

**People table**:
The Asana users of the crawl, each joining the Hasana person with the same email or arriving as a new person, who awaits sign-in or an invite, or is deactivated.

**Raw crawl**:
The copy of Asana's data and files exactly as fetched, its portfolios, goals, Task templates and the names of its project templates among them, which every Load reads and workspace admins may download until one of them deletes it. A link to a cloud drive is kept without its file.

**Crawl**:
The fetching of one Asana workspace, its projects with their Task templates, portfolios, goals and list of project templates, into the Raw crawl; a plan without one of these counts as having none. One runs at a time, and never beside a Load, which brings it into Hasana.
_Avoid_: Sync, scrape
