# Moving from Asana

How an organisation moves its work from Asana to Hasana. A workspace admin runs it on the **Import from Asana** page (`/admin/import`); team leads sign off their teams' projects there (see [Sign-off](#2-map-check-and-run-a-trial-import)). Nobody is told of the assignments, follows, mentions, comments or status updates an import brings in. Workspace admins get one notice when a load finishes or fails, and the people who sign off get the Sign-off notices. No invite goes out until an admin sends it ([After the load](#after-the-load)).

Hasana reads Asana and never writes to it.

## The plan in one view

1. Crawl while people still work in Asana (the pre-crawl).
2. Run a Trial import; each lead checks a sample and signs off.
3. Announce a freeze of Asana for a week's end. Before it, each lead lists their team's forms and rules.
4. After the freeze, crawl again and run the Bulk import over the weekend, then rebuild the forms. All teams switch at once.
5. If the load fails: unfreeze Asana and try again another week.
6. In the first days, rebuild the rules and what else [no import brings](#rebuild-what-no-import-brings).
7. Close the import when you are done.

## Before anything: prepare Hasana

- Create the teams, in the shape you want them in Hasana. Each crawled project's Project row names the Hasana team it goes to. Hasana pre-fills the team whose name best matches the project's Asana team, and lists the Asana teams that match none so you can make a top-level team for one. A team made that way has no members or lead yet, so workspace admins sign its rows.
- **Put people in their teams before any import**, the trial included. A goal keeps its owner, and people keep their editing of goals and portfolios, only when Hasana's rules allow it: for a team's goal, when they work on that team's projects. People who are not in Hasana yet arrive with the trial and stay, so add those to their teams after the trial and before the Bulk import.
- **Set the start of your goal year** in Organisation settings before any import. Asana's dates are kept as they are, but a goal shows as a year, a half or a quarter only where its dates match your goal year, and a goal with no dates, or only an end date, is given a period from it. The import never changes this setting, and changing it later changes no goal already made.
- Set `Hasana__SecretKey` ([why, in Install](install.md#start-it)); the Asana token is stored encrypted with it.
- Make sure storage has room: the crawl keeps the files Asana shares, as the Raw crawl.
- The Bulk import needs a workspace with **no tasks**, deleted tasks not counting. A Trial import can run in a workspace that already has tasks.

## 1. Crawl while people still work

1. On the import page, paste an Asana personal access token, created in the Asana developer console by someone who can see everything you want to move, **every goal among it**: a private goal the token's owner cannot read does not arrive, and nothing tells you. It is stored encrypted. Choose the Asana workspace. A token sees only what its owner sees: what Asana did not share is counted, and the projects among it are named, so check that list. The count also holds files Hasana refused to download, because their address is not https, is not public or redirects too many times; the server's log gives the reason for each item left out. The crawl also downloads the photo of each user who has one; a photo that does not download, or is larger than 15 MB, is left out and counted too, does not stop the crawl, and is tried again by the next one. The crawl also reads portfolios, with their items and members, and each project's status updates, without the comments on them; every goal, open or closed, with what is connected to it, its members and its status updates; each project's task templates, with their files; and each team's project templates, by name, team and roles. For each task with dependencies it reads their types as well. **A personal access token brings in the portfolios its owner owns, is a member of or has starred**, and those inside them; a service account token brings in all of them. To add a portfolio that is open to the whole Asana workspace but not shared with the token's owner, star it in Asana as that person before you crawl. The count above also holds the list of shared or of starred portfolios when Asana refuses it, and the page names that list: the crawl goes on with the portfolios of the other lists. A plan without portfolios, goals, task templates or project templates crawls and imports as usual, with none.
2. **Skip projects by unticking them** in the Projects list **before the crawl**. A skipped project is neither crawled nor imported. Tick it and crawl again to bring it in later (see [Later projects](#later-projects)).
3. **Start crawl.** It runs on the server at the pace Asana's rate limit allows and shows how many minutes are left; when Asana asks it to wait, it says until when. One crawl runs at a time, and any workspace admin may stop it. If it stops or fails, crawling again skips what is stored.

When Asana refuses a project's list of tasks, the crawl goes on and the project's row in the Projects list says **Asana did not share its tasks**. Give the token's owner access to the project and crawl again, or its tasks do not arrive. When an earlier crawl did read the list, an import uses that one, with the subtasks, comments and files read then.

The first crawl is the long one. It lets you do everything below while Asana is still in use, and it lets you see what is left out. The Raw crawl can be downloaded project by project; keep it as your record. Each zip also holds what all projects share, such as the list of users and their photos.

## 2. Map, check and run a Trial import

On the same page:

- **Projects and teams** (the Project rows): check each project's team and kind. Only a workspace admin changes the team. Every crawled project needs a team: **an import refuses while a crawled project has no team.**
- **Kind:** a project arrives as a Delivery project or as a Backlog. Hasana pre-fills Delivery project when the Asana project has a start or due date, a milestone or a status update, and Backlog for the rest, also when Asana had it completed. Crawling again never changes the kind of a row that is already there. A workspace admin or the row's signer changes it; a change by anyone but a signer of the row clears its sign-off, as a change of team does. Check it before the load, because **a Backlog drops its planning**: its dates, its completion and its status updates.
- **Portfolios and teams** (the Portfolio rows), when the crawl holds portfolios: Hasana pre-fills the team that gets most of the projects a portfolio lists itself, not counting those in portfolios inside it, and the choice follows the Project rows until a workspace admin picks another team. **An import refuses while a portfolio it would bring in has no team**, because teams tie or none of its projects goes to a team, and names those portfolios. Their teams cannot be changed while an import runs. Portfolios archived in Asana have no row: they are left out. One Asana did not share with the latest crawl is marked and keeps its team, and an import leaves it out until a later crawl reads it. When Asana refuses the list of the portfolios the token's owner owns, the page says so, and the rows stay as the crawl before left them, marked if its crawled data was deleted. When it refuses only the list of shared or of starred portfolios, the rows also stay as an earlier crawl left them if that one read the list, but if its crawled data was deleted, the rows of the portfolios no other list names go, with the teams chosen for them. The rows go once the Bulk import is in, because no later import brings portfolios.
- **Goals and teams** (the Goal team rows), when the crawl holds goals of teams: one row for each Asana team that has goals, and all of its goals go to the Hasana team it names. Hasana pre-fills the team most of that Asana team's projects go to, else the one its name matches. **Check each row**: only workspace admins see them, and nobody signs them off. **An import refuses while a row whose goals it would bring in has no team.** A company goal has no row and becomes an Organisation goal, as does a goal with no team, which the Import report lists. The rows go once the Bulk import is in.
- **People from Asana** (the People table): shows how each user will arrive. A user joins the Hasana person with the same email, ignoring case, or arrives as a new person. Guests, leavers and users with no email arrive deactivated, and an email Asana gives that is no valid address counts as none; someone matching a deactivated person stays deactivated. A user marked **Membership unknown** arrives deactivated too: Asana refused the crawl its list of workspace memberships, or left the user or their status out of it. Check those and choose another arrival for the ones who are members.
  - Crawling again brings each user's name, email and status up to date and works out their arrival again, unless an admin chose it. A user Asana's list of users no longer names counts as having left. When Asana refuses that crawl its list of memberships, a member of the earlier crawl becomes Membership unknown; known guests and leavers stay so.
  - An arrival an admin chose stays, also for someone Hasana knew to be a guest when you chose. Only a choice to arrive active ends, when the user has left Asana or become a guest since, or their email now belongs to another Asana user: they arrive deactivated, and you may choose again unless they have no email.
  - A crawl that gives no email for a user, such as one with another token, leaves the email known from before.
  - **No crawl or import changes a person already in Hasana**, those a Trial import made among them: someone who left Asana after it is marked **Inactive in Asana** but stays active in Hasana until you deactivate them. A user whom a crawl or load matched by email with a person, or made one for by email, stays with that person, active or deactivated, when their email changes in Asana or in Hasana. Only when Asana now gives another user the email that person still has in Hasana does it count as theirs: the other user joins that person, and the first one goes by the email the new crawl gives.
- **Sign-off:** the signer of a Project row, a lead of the project's team (or, while it has none, of the nearest team above with one, else any workspace admin), approves the row or sends it back with a note. It advises the admin and **never blocks** an import, apart from a project having no team. Each signer has one Inbox notice that counts the rows awaiting them; a row sent back is told to the workspace admins until it is signed or a change of its team or kind clears the sign-off.
- **Trial import:** pick any crawled projects that have a team and start it. It loads them into the live workspace to check the mapping, with every portfolio that holds one of them, directly or in a portfolio inside it that comes along too: one held only through an archived portfolio stays out. It also brings the goals connected to those projects and portfolios, with every goal above them; you first see the others after the Bulk import. **One trial stands at a time**; a second waits until the first is removed. **Remove trial** takes away everything the trial added: its projects with their Task templates, its portfolios, its goals and its Import report. **What people made on its projects goes too, forms and rules included**, so do not rebuild those on a trial.
- **Import report:** each load that stays lists, by project, portfolio and goal, what did not arrive as it was in Asana, starting with what holds for the whole load. It also lists each project template of Asana, none of which arrives. A line about a task links to it while it is in Hasana; one about a dropped dependency links to the task that waits. **Each file a task lost has a line of its own**, and so has each list Asana refused: a project's tasks, sections or status updates, or a task's subtasks, comments or files. The line says whether nothing arrived or an earlier crawl's list was used, which may be old. Read the report after the trial, change kinds and teams where it shows a loss you do not want, and run another trial.

Run the Trial import, and have each lead open a sample of their team's projects and check them: tasks, sections, assignees, comments, attachments, tags, approvals. Then they sign off their rows.

Things to expect in the result:

- **Photos** from Asana become Person pictures shortly after a load ends, also when it was stopped or failed. They go to everyone from Asana's list of users who is a person in Hasana by then, those who were in Hasana before and those outside the trial's projects included. A picture the person uploaded, or one from the sign-in provider, shows instead of the Asana photo, and a person whose picture was removed keeps their initials until they pick a picture again. A file Hasana cannot read as a picture, larger than 15 MB or over 4,096 pixels on a side is not used; the server's log names the user. The photos come from the Raw crawl, so an import needs nothing from Asana for them. **A crawl made before Hasana downloaded photos holds none**: crawl again before the import. A crawl that stopped or failed before then and goes on now finishes without them too, so it needs one more crawl after it.
- Each imported task has one Activity entry, **Imported from Asana**, dated the import; Asana's change log is not replayed. Tasks keep Asana's created and completed times, and comments keep their Asana author and time. A comment whose author Asana does not name shows as **Former Asana user**; the Import report lists its task.
- **A project's description** arrives as its Project description, whichever its kind. One longer than Hasana keeps is shortened, and the Import report lists it.
- **Formatting** of the descriptions of projects, tasks, Task templates and goals, of comments and of the words of an approval's verdict is kept: bold, italics, strikethrough, headings, lists, quotes, code and links. **Underline is lost**, and so is the layout of a table; their words stay. Where bold, italics or strikethrough meet inside a word, some of it may be lost. Status updates keep only their section headings.
- **Mentions** arrive in the descriptions of projects, tasks, Task templates and goals, comments, the words of an approval's verdict and status updates. A person someone mentioned becomes a mention of the Hasana person they arrive as, a deactivated one too; someone Asana no longer lists among its users becomes `@` and their name as plain text. A link to an Asana project becomes a mention of the project it became, when that came in with the same import or an earlier one; any other stays a link to Asana, as does one to a project view Hasana does not know. Such an address shows without the name of its item. When the writer gave such a link words of their own, the words stay before the mention. Links to Asana tasks become mentions in task descriptions and comments only. A mention an import brings in tells nobody and makes nobody a Follower.
- **Pictures** in the descriptions of tasks and Task templates, comments and the words of an approval's verdict show where Asana had them. Any other file there, and any link to a file, becomes a link to the attachment. Each file is listed once among the attachments of the task or template. A file that did not arrive leaves its Asana address, or a link to it, in the text, which stops working when the Asana workspace is gone. The descriptions of projects and goals and the status updates keep such addresses too, because the crawl does not read their files.
- **Only approval subtasks become reviews.** One whose approver arrives as a person becomes a Deliverable of a Work review on the parent task, with that approver as reviewer. A pending approval on an open task opens a round, which puts the task In review and pauses its due date. A decided approval is history only and changes nothing about the task. Every other approval becomes an ordinary task: one that stands on its own in a project, one without an approver, and a pending one whose approver arrives deactivated. The Import report lists each with the status it had in Asana. A verdict without words says so in the organisation's default language.
- A Delivery project arrives with Asana's start date, with Asana's due date as its Target finish, and completed on Asana's date when it was completed there. It starts with no Dependency shift; turn one on in Project settings.
- A Backlog arrives without its dates and status updates, and its milestones become ordinary tasks that keep their due dates. One completed in Asana arrives archived. The Import report lists each of these losses.
- Tasks arrive with their start dates, whichever the kind of their project. Hasana allows a Start date only on or before a Due date, so one that breaks this is dropped and listed.
- Milestones of a Delivery project stay milestones and keep their assignment; one without a date has none here either. Nobody is told of a milestone whose date passed before the import. One listed in both a Backlog and a Delivery project of the same import belongs to the Delivery project, whichever loads first; every other task in several projects belongs to the first that loads it.
- Dependencies arrive with Asana's type, or as finish to start where Asana did not give it, once every project of the import is in. They move no dates and tell nobody. **An import links only tasks it brings in itself**: a dependency on a task of a skipped project, of a project the trial did not take, of an earlier import, hidden from the token or gone is dropped and listed, and no later import restores it. So is one on an approval that becomes a Deliverable, one that would make a task wait on itself, one past the 30 dependencies a task may have, and one whose task was deleted while the import ran. The report names the task that waits and the one it waits on, by its Asana id when Asana did not name it.
- A project archived in Asana arrives archived, whichever its kind.
- A project Asana shows its whole workspace arrives Public, any other Private with its Asana members. The Import report lists each project that arrived Private because Asana gave no privacy setting Hasana knows.
- Asana's project owner becomes the Project owner only when they are already in Hasana, active, and work on the projects of the team the project goes to as it arrives. Otherwise the project has no owner and the Import report lists it. The people a trial brings in stay, so **put them in their teams after the trial and before the Bulk import** to keep the owners.
- Nobody is told of a Target finish that passed before the import; the project still shows late. One that passes later, or is moved and passes again, is told of as usual, and so is one that a completed project is reopened past.
- A Delivery project's status updates arrive with Asana's author, posting time and status, marked **From Asana**. What stood under **Next steps** becomes what's next, and the other sections become the current progress under their headings; a line wholly in bold starts a section too, and sections with headings in another language than English all arrive as current progress. They show no task progress, and arrive without completing or reopening the project. One with no title takes its day as its title. One longer than Hasana keeps is shortened, and one with a status Hasana does not have is dropped; the Import report lists both. Web addresses in them, those of Asana tasks too, arrive as plain text to copy, not as links; mentioned people and links to projects arrive as mentions (see above).
- A project completed in Asana stays completed when its status updates are edited or deleted; it reopens when someone reopens it or posts an update with another status than Complete.
- An author Asana names no more, or no longer lists among its users, shows as **Former Asana user**; the Import report lists the names.
- **Comments on Asana status updates are not brought in**, nor crawled; the Import report says so once. Copy by hand what you want to keep.
- A Delivery project that posted status updates in Asana starts with a Status cadence of every 2 weeks, its first update due at the end of the first full 2 weeks after the import. One whose last update was On hold, Dropped or Complete owes none until it posts again; after a Complete one, reopening the project starts the cadence too. One that never posted starts with the cadence off. Change it in Project settings.
- A date field of a project arrives as a Date field, and one with a time keeps only its day, in the organisation's time zone.
- A duration field of a project arrives as a Duration field: 24h 00m stays 24h. It is rounded to whole minutes, one above zero to at least one minute, and one that is negative or over 100,000 hours is left off and listed in the Import report. One of a portfolio arrives as a Number field in minutes whose name says so: 24h 00m in "Effort" becomes 1440 in "Effort (minutes)". In a goal's description it keeps Asana's text, "24h 00m".
- A portfolio lists the projects and portfolios that came in with it. Whatever else it held in Asana is dropped from it and listed in the Import report: a project you skipped or did not pick for the trial, or a portfolio that is archived or that Asana did not share. The Bulk import brings in every other portfolio, the empty ones too, and the Import report names those left out.
- When Asana has portfolios holding each other, the listing that would close the loop is dropped and listed.
- The custom fields of a portfolio become its Portfolio fields, with the value of each project and portfolio in it. Text, number and single-choice fields keep their type; a duration arrives in minutes, as above; any other type, a date too, arrives as Text. A portfolio's dates, colour and Asana owner are not kept.
- A portfolio open to the whole Asana workspace arrives Public, any other Private. In Hasana only people who work on the owning team's projects change a portfolio. Anyone else Asana shared a Private one with becomes a Portfolio member, who reads it. The Import report lists everyone who could edit a portfolio, Public or Private, and no longer can, and the Asana teams a Private one was shared with, or that could edit a Public one, that did not become its team. An Asana team became the team most of its crawled projects go to or, with none or a tie, the one its name matches. When Asana does not share who a portfolio is shared with, even if it did with an earlier crawl, the crawl knows only its owner, who could edit it, and the names of its members: the Import report then lists the owner alone, and other editors and Asana teams are not known. **Put people in their teams before the Bulk import** to keep their editing.
- An Asana AI teammate who owns a project, portfolio or goal, or is a member of one, becomes no person, owner or member, and the Import report does not list them.
- **Goals** arrive open or closed as they were, connected to the sub-goals, projects and portfolios that came in with them, with weights in the same proportions; one with weight 0 becomes related work. A connection to anything else is dropped and listed, and no later import restores it. So is one to a task, because a goal takes no tasks, and one that would put a goal under itself.
  - **Dates:** a goal keeps Asana's exact dates. One with only an end date starts on the first day of the goal year that date falls in. One with no dates gets the goal year of its newest status update, else the one the import runs in, and is listed. An open goal whose period is over shows as overdue.
  - **Progress:** a goal set by hand keeps its start, target and current value. One measured from sub-goals, or from the milestones of its projects, stays automatic and counts what arrived; when that changes its figure, the report gives Asana's and Hasana's. **One that Asana worked out from completed tasks, or that another tool measured, is now set by hand** at Asana's last figure, with its projects as related work, and is listed. The progress line starts at the import.
  - **People:** the owner stays only where Hasana lets that person own the goal. The report lists the owners who were not kept, everyone who can no longer edit a goal and the Asana teams a goal was shared with. A goal open to the whole Asana workspace arrives Public, any other Private.
  - **Status updates** arrive marked **From Asana**, without progress figures. An open goal that posted updates is reminded monthly, first at the end of the first full month after the import; one that never posted has reminders off. Comments and history of goals are not brought in; the report says so once.
- **Task templates** come with their project: name, description, field values, Followers, files and links, dates, the other projects they list the task in, and their subtasks with the same details. The report lists what is left off: a follower who is no active person in Hasana, a project not imported, a file Asana did not give, a value for a field the project does not have.
  - **They assign nobody**, because Asana does not tell the assignee; the report lists each. Tags and comments are not brought in, which it says once. Dependencies between subtasks are dropped and listed.
  - **Dates count Working days**, where Asana counts every day. With five Working days a week, 7 days become 5, 14 become 10 and 3 become 2. Only 0 stays 0. A template keeps at most 999 Working days; a longer count is shortened to that and listed.
  - A milestone template stays one, but becomes an ordinary one in a Backlog. An approval template becomes an ordinary one. Both losses are listed.
  - A project keeps at most 50 Task templates, and a template at most 100 subtasks; the rest is left out and listed.
  - **A crawl made before Hasana read templates holds none**, neither task templates nor project templates, and the Import report says so: crawl again before the import.
- **Forms and rules are not brought in**: Asana lets no program read them, so Hasana cannot tell which projects have any. The report says so once. Tasks that Asana's forms made arrive as ordinary tasks.
- A task that is in several projects is imported once and gains each project as a home.

Fix what the trial shows (teams, kinds, team names, the People table), remove the trial and run another if you want. **Stopping a load or removing a trial removes everything it added**, except people and their photos ([Imported people](#imported-people)).

## 3. Announce the freeze

Pick the week's end. **Before it, each lead lists their team's forms and rules in a table like this one**, with a screenshot of every form's questions and every rule's settings, because nobody may be able to open them later:

| Project | Form or rule | What it does | Who rebuilds it | Done |
| --- | --- | --- | --- | --- |
| Spring release | Form: Design request | Asks for a size and a due date, makes a task in Requests. Linked from the intranet and the Slack channel | Lina | |
| Spring release | Rule: Done | Moves a completed task to the Done section | Lina | |

For a form, note every place its link stands: you replace each of them.

Tell everyone in Asana and by email:

- Asana stops being used for new work from the freeze. Whether it is made read-only, and when it is switched off, is the Asana admin's choice, made in Asana.
- Hasana is the place from the Monday that follows.
- What to do about work done in Asana after the freeze (see [after the load](#after-the-load)).
- Asana's forms close at the freeze, and new links replace them after the weekend.
- Each person notes the sections of their own My Tasks in Asana, which only they can see.

All teams switch at once, because the Bulk import loads every crawled project in one run.

## 4. The weekend load

1. At the freeze, **close every form in Asana**, so that nobody sends a request there.
2. **Crawl again** so the Raw crawl matches Asana as it now stands, then check the People table again: who left or became a guest since, and who is marked Membership unknown. Crawling after a finished crawl reads Asana afresh and keeps the files already held, and the photos whose address did not change, so it is faster than the first.
3. Check that the Trial import is removed, every Project row, Portfolio row and Goal team row has a team, the leads have signed off, and the workspace has no tasks.
4. **Start bulk import.** A dialog says how many projects it takes and how many of them are not signed off or were sent back; that warns you and stops nothing. It runs once, and **once it has finished it cannot be undone**. While it runs you can see progress; you may stop it, and a stopped or failed load removes everything it added.
5. When it finishes, read its Import report, open a few projects and goals in each team and check.
6. **Rebuild the forms now**, before people come back: see [Rebuild what no import brings](#rebuild-what-no-import-brings).

### If the load fails

A failed load removes what it added (the people stay). Fix the cause (the page shows it; a refused token, Asana not answering, storage that cannot keep a file), **unfreeze Asana**, open its forms again, and let people work. Try again another week with a new freeze. 

## After the load

- **Invites.** No import sends an invite. People who arrive with no sign-in yet are on the import page's People from Asana list; an admin sends invites from **Invite people** (`/invites`), when ready. An invite link works for 7 days, and only while the admin who sent it is an active workspace admin; otherwise another admin resends the invite. With a [sign-in provider](sign-in-google-workspace.md), people simply sign in.
- **Work done in Asana after the freeze is redone in Hasana by hand.** There is no second bulk import.

## Rebuild what no import brings

Work from the leads' tables, in this order.

**On the weekend, right after the Bulk import: the forms.**

1. Make each form again on its project's **Forms** page.
2. Open it for answers.
3. Offer it on the Intake of the project's team when other teams send their requests through it.
4. Copy its new link and put it wherever the old one stood: the intranet, chat channels, email signatures, other tasks.

**In the first days: the rules.** Make each one again on its project's **Rules** page. No rule runs on work the import brought in.

**After that:**

- **Project templates.** The Import report lists each with its team, its roles and the newest imported project made from it. Asana lists them by team: when it does not show the list of teams or the templates of one, the report says so, and you look those up in Asana. Open that project, choose **Save as template**, and add the roles. A template that no imported project was made from is made again from nothing.
- **Gaps in Task templates.** Choose who each one gives its tasks to, and add the Tags and the dependencies between subtasks. A template made from a task in Asana may still have that task in the same project, completed and named `[Converted to template]` and its name: look there for the assignee, Tags and comments.
- **Goals the report lists.** Look through those now set by hand, and either keep their figure up to date or give them a measure Hasana works out. Check the period of those that got one from Hasana.

**Each person** makes the sections of their own My Tasks again.

## Later projects

A project you skipped, or created in Asana later, can be imported on its own after the Bulk import. Tick it, crawl again, then use **Import** under **Import a project on its own**. It is imported fresh. A task already imported through another project only gains this project as another home; its content is not changed, so a milestone that arrived as an ordinary task stays one, and no dependency between it and the project's own tasks is made. It brings its Task templates along. **A later import brings in no portfolio and no goal, and connects its project to none**; add it by hand on the page of the portfolio or goal. Forms and rules of the project are made again by hand here too, and the report names the project template it was made from. A failed or stopped later import removes what it added, but **one that finished stays and cannot be removed.** It leaves an Import report of its own; pick the load above the list to read an earlier one.

## Imported people

- They are never removed by Stop, Remove trial or a failed load: they stay, deactivated or awaiting an invite. Deactivate one if you do not want them.
- Their Asana photos stay with them, also after the Raw crawl is deleted. A later import replaces a photo that changed in Asana since; one taken off in Asana stays in Hasana.
- They cannot sign in until they have a way: a sign-in provider, or an invite from **Invite people**.

## Close the import

When you are done, **Close the import**. It needs no crawl or load running and no trial standing. It deletes the Asana token, removes the Inbox notices of the mapping (the Sign-off notices and the sent-back notices; a load's notices stay), and **is final**: the import can never be opened again. The page stays, read only except for downloading and deleting the Raw crawl, and still shows the Import reports. Delete the Raw crawl when you no longer need it; this is refused while a load runs. Revoke the token in Asana too.
