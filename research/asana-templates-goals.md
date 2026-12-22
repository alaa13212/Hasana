# How Asana's templates and Goals behave

Research for ticket 353. Read on 2026-12-22. Help Center pages were last updated on 2026-11-18 unless noted. The API facts come from Asana's OpenAPI spec at commit `b3d899aa` (2026-12-18) and the developer docs. Nothing was tried against a live Asana account. Lines marked "Reading" are my inference, not Asana's words. Forum answers are marked as such, because they are weaker than the Help Center.

## 1. Task templates

**Where they live and which plan.** A task template exists only inside a project. Plans: Starter, Advanced, Enterprise, Enterprise+ and the older Premium, Business, Legacy Enterprise. Not available on mobile. ([Task templates][tt])

**What a template holds.** Task type (task, milestone, approval), title, assignee, relative due date or date range, projects, dependencies, all custom fields, description, collaborators, subtasks, attachments. The page also mentions tags under "Components", but not in its main list or its edit list. Dependencies need subtasks in the template. ([Task templates][tt])

**Dates.** Dates are a number of days ahead. The help page says relative to "when the template is created"; the API says days after the task "has been instantiated", for both start and due, with an optional due time. The API wording is the one that makes sense. ([Task templates][tt], [spec: TaskTemplateRecipe][oas])

**Making one.** Convert an existing task, or use Customize > Add template. Converting closes the original task. ([Task templates][tt])

**Who may make and edit.** Guests cannot make or edit them. Project admins can restrict editors from adding, editing or removing them; that restriction is documented for Enterprise, Enterprise+ and Legacy Enterprise. Otherwise the project's workflow settings let admins and editors change them. ([Task templates][tt], [Project permissions][pp], [Editor access][ed])

**Who may use.** Templates show in the project's "Add new" menu and by the + on sections. No page says which project access level is needed to use one. ([Task templates][tt])

**Roles.** None are described for task templates. A template has a plain assignee. ([Task templates][tt])

## 2. Project templates

**Plan.** The help page lists every plan, Personal included, but the "management dashboard" for templates is Starter and up, and the pricing page lists custom templates in Starter's features. So whether Personal can save its own templates, as opposed to using Asana's ready-made ones, is unclear. ([Project templates][pt], [Template dashboard][ptd], [Pricing][price])

**What is copied.** Tasks, milestones, subtasks, descriptions, due dates, assignees, sections, custom fields, forms, rules, bundles and attachments. The customize menu also carries task templates. ([Create projects quickly with templates][cpt], [Project templates][pt])

**Settings carried to each new project.** Title, description, team, privacy, collaborators, portfolios to add the project to, roles, dependency settings, and project permissions (who may change workflow, share, edit restricted fields, share tasks to other projects). A project made from a template takes the template's settings. A template made from scratch takes the organisation's defaults. ([Project templates][pt], [Domain-wide admin controls][dom])

**Making one.** "Save as template" on an existing project makes a separate template, or build one from scratch. On saving you choose team shared, team can edit, or private. ([Project templates][pt])

**Dates.** All dates are relative: any number of days before or after the project's start date or its due date. Options: no dates, skip weekends, and add a time. The user gives the start or end date on use. ([Project templates][pt])

**Roles filled in on use.** Named placeholders, such as "Designer", stand in as assignees. Plans: Advanced, Enterprise, Enterprise+, and older Business and Legacy Enterprise. On use, the person picks an assignee for each role, or skips. If skipped, the assignee stays blank, and the page says it "cannot be added afterwards". Reading: this means the role step cannot be re-run, not that a task's assignee can never be edited. ([Project templates][pt])

**Tasks inside a template** do not show in the assignee's My tasks. ([Project templates][pt])

**Who may edit and use.** Two member levels. "Can edit" may add, edit and delete anything in the template. "Can use" may only create projects from it. The template has an owner, who decides this; a member can be made the new owner. ([Project templates][pt])

## 3. What happens to earlier copies when a template changes

- The Help Center pages for task and project templates do not state a rule. Domain defaults and the relative date wording speak only about creation time.
- Forum users, asked directly, say earlier copies do not change: task template edits affect only tasks made after the edit, and project templates do not push task changes to projects already made. ([Forum, 2024][f1]) An older thread, with a reply that appears to be from Asana staff (2019), says pushing changes to projects based on a template is not available. ([Forum, 2019][f2])
- **The exception is bundles** (Enterprise, Enterprise+, and per one page Legacy Enterprise). A bundle holds rules, fields, sections and task templates, and an edit reaches every project and project template that uses it. Bundles do not hold tasks. Asana's FAQ contrasts this with templates: bundles reach "current, in-flight projects". ([Bundles][b], [Bundles FAQ][bf])
- **A link back is kept, but only for looking.** A dashboard lists every project created from a template, and the API gives `created_from_template` on a project (null if none). ([Template dashboard][ptd], [spec: ProjectResponse][oas])

## 4. Goals

**Plans.** Advanced, Enterprise, Enterprise+, and older Business and Legacy Enterprise. A few pages also name Premium, so Asana's own pages disagree there. People on lower plans cannot create or change goals, but can be an owner or collaborator. Mobile is view only. ([Goals FAQ][gf], [Get started][gs], [Privacy][gp])

**Owner and team.** One owner, "assigned" on creation. One accountable team, or the company itself for a company goal. Changing the accountable team does not remove the old team from the goal's access. Deleting a team does not delete its goals. In a plain workspace all goals are at workspace level. ([Get started][gs], [Privacy][gp], [Goals FAQ][gf])

**Levels.** Company goals, Team goals, and "My goals" (the ones you own). ([Get started][gs])

**Time periods.** A goal is given a time period: year, half or quarter, or a custom due date. Periods follow one fiscal year for the whole organisation, starting 1 January unless an admin changes it. Changing it shifts every goal without a custom due date, past years included, with no automatic undo. ([Organisation settings][org], [Set and track goals][st], [Filtering][vf], [Progress][pr])

**Parent and sub-goals.** A goal can be made a sub-goal of another, and has its own measurement and timeline. The API returns a list of parent goals, so more than one parent is possible in the data model. ([Set and track goals][st], [spec: parentGoals][oas])

**Goal types** (objective, key result, individual goal) are labels only; changing one alters nothing else. **Goal templates** fill in defaults (title, type, level and team, reminder cadence, description, privacy, members), which the creator can change before or after saving. Organisation admins make them for all, team admins for their team; drafts can be unpublished. Both features: Enterprise, Enterprise+, Legacy Enterprise. ([Goal types and templates][gt])

**Custom fields** can be put on goals and shown as columns or used in reports. ([Get started][gs])

### How progress is worked out

| Method | Rule |
| --- | --- |
| By hand | Percentage, number or currency, with a current and a target value. Edited in a status update or in progress settings. |
| From sub-goals | Percentage: average of the sub-goals. Number or currency: sum of the sub-goals. |
| From projects | Average, across projects, of each project's percentage of tasks complete, or of milestones complete. "Tasks complete" counts tasks, milestones and approvals. |
| From tasks | Based on completion of the connected tasks. |
| From an outside system | Only named in the API (`external`, for example Salesforce). |

Sources: [Progress][pr], [spec: GoalMetricBase][oas].

- One source at a time: the API field `progress_source` takes a single value. ([spec][oas])
- **Portfolios never drive progress.** They can only be attached as "Related work", which is reference only. The API also has no portfolio progress source, though it accepts a portfolio as supporting work. ([Progress][pr], [spec][oas])
- Weights: equal by default, or custom and adding to 100%. Only for automatic goals, and for sub-goals only when measured in percent. Advanced, Enterprise, Enterprise+. ([Weighted goals][wg])
- Limits: 100 items feed automatic progress, 120 items connected in total. ([Progress][pr])
- Changing by hand to automatic: connected sub-goals start to count, projects and tasks stay as related work. Changing back: sub-goals stay connected but stop counting, projects and tasks move to related work. ([Progress][pr])
- An item can be taken out of automatic progress, or disconnected completely. ([Progress][pr])
- A chart shows progress over time for goals with a target to raise or lower a value. ([Progress][pr])

### Status updates and closing

- Open states: On track, At risk, Off track. Closed states: Achieved, Partial, Missed, Dropped. Closing is done by posting a status update. ([Progress][pr])
- An update has a title and sections, and is sent to goal members. The owner, and only the owner, can set weekly, biweekly, monthly or quarterly reminders, and is reminded to close the goal near its end. ([Progress][pr])
- Status is chosen by a person. The pages do not describe status being worked out from progress. ([Progress][pr])
- Owners and collaborators are notified of status changes. Team members are not, unless added as owner or collaborator. ([Get started][gs])
- Comments and an activity history sit on each goal. ([Get started][gs])

### Access

Public to the organisation, or private to owner and members. Admins set the default. Members can be people or whole teams. Levels, from the Help Center table ([Privacy][gp]):

| Action | Admin | Editor | Commenter | Viewer |
| --- | --- | --- | --- | --- |
| View, like | yes | yes | yes | yes |
| Comment on a status update, share as commenter | yes | yes | yes | no |
| Post status, close, edit description, change time period | yes | yes | no | no |
| Add sub-goals, link contributing or reference work, grant edit access | yes | yes | no | no |
| Rename, change progress metric, change privacy, remove owner or team, delete | yes | no | no | no |

- Asana contradicts itself: the same page says editors "cannot manage permissions", yet the table lets them grant edit access. It also says "goal admins and editors" can change privacy, yet the table gives that to admins only. ([Privacy][gp])
- A public goal can be open to all for editing or only for commenting. ([Privacy][gp])
- A private goal is invisible to others everywhere: lists, parent and sub-goal lists, sub-goal counts, project and portfolio pages, search. A link shows as "Private link". ([Privacy][gp])
- Creating goals, and creating company goals, are separate permissions in custom roles. ([spec: role permissions][oas], [Custom roles][rb])

### Where goals show

The Goals page (Company, Team, My goals, personal saved views), the strategy map, a Home widget, a project's Overview tab, a portfolio's Progress tab and its "Connected goals" column, and reporting dashboards. ([Get started][gs], [Strategy map][sm], [Project progress][ppr], [Portfolio progress][po], [Progress][pr])

## 5. What the API exposes

All rows are from the [OpenAPI spec][oas], with scopes also listed in [OAuth scopes][sc].

| Need | Read endpoint | Granular OAuth scope |
| --- | --- | --- |
| Project templates | `GET /project_templates` (by workspace or team), `GET /project_templates/{gid}` | `project_templates:read` |
| Task templates | `GET /task_templates?project=`, `GET /task_templates/{gid}` | `task_templates:read` |
| Goals | `GET /goals` (by workspace, team, project, portfolio; filter by time period), `GET /goals/{gid}`, `/parentGoals` | `goals:read` |
| Goal comments and history | `GET /goals/{gid}/stories` | `stories:read` |
| Sub-goals, supporting work, weights | `GET /goal_relationships?supported_goal=` | none, needs Full permissions |
| Time periods | `GET /time_periods?workspace=`, and `time_period` on a goal | none, needs Full permissions |
| Goal status updates | `GET /status_updates?parent=` | none, needs Full permissions |
| Goal members | `GET /memberships?parent=` | none, needs Full permissions |

### Templates through the API: gaps for an import

- **A project template cannot be read in full.** It returns name, description, owner, team, public flag, colour, the date questions and the role names. The schema has no field for tasks, sections, fields, rules, members or offsets. The only documented way to get the content is to create a project from it (`POST .../instantiateProject`, `projects:write`) and read that project. That writes to the customer's Asana. (Last two sentences: Reading.)
- Creating a project takes a value for each date (gid `1` is start, `2` is due) and role. With `is_strict: false`, missing dates get a default, such as today for the start date. It runs as a job.
- **A task template reads much better**: name, type, description, project memberships, start and due offsets, due time, dependencies, followers, attachments, custom fields, subtasks. The schema has **no assignee and no tags**. Subtasks and dependencies are listed by name and type only.
- Neither kind can be created directly or edited through the API. Project templates can be made from a project (`saveAsTemplate`); both can be deleted and used.

### Goals through the API: what is there and what is not

- Present: name, notes, start and due dates, time period, owner, one team, company level flag, followers, metric (unit, start, target and current value, source, custom weights flag), status, latest status update, privacy, default access level, custom fields, likes.
- Each supporting item comes with its weight. When adding one through the API, the weight defaults to 0, and must be above 0 to count.
- Status updates: full text, type, author, time. They can be created and deleted, not edited.
- Memberships carry `viewer`, `commenter`, `editor` or `admin`, for people or teams.
- Not in the schema: goal type, goal templates, reminders, the mission statement, and past metric values.

### Plan and token

- A personal access token acts as the person who made it, so it reads only what that person can see. The docs list it as valid on all these endpoints and give it no scopes. ([Personal access token][pat], [spec][oas])
- An OAuth app with granular scopes can read goals and templates, but not goal relationships, time periods, status updates or memberships. Asana says to turn on Full permissions for endpoints without scopes. ([OAuth][oa], [OAuth scopes][sc])
- `402` means the object is only for paying organisations. `GET /goals` lists it as a possible answer, but no page names the plan needed. ([Errors][err], [spec][oas])
- Service accounts must be given Full Permissions to use the normal API. ([OAuth scopes][sc]) The full JSON organisation export through the API is only for service accounts on Enterprise+. ([Organisation exports][oe])
- The graph export endpoint names goals as a possible starting object, while its guide lists only team, portfolio and project, and limits it to Enterprise and Enterprise+. ([spec: /exports/graph][oas], [Graph exports][ge])

## 6. Where the sources are silent or disagree

- No Help Center rule on what happens to earlier copies when a template changes. Only the forum says so.
- Which project access level is needed to use a task template; whether guests may use project templates.
- Whether comments, completion state or likes are copied by "Save as template".
- How tasks from a template are assigned when an assignee has left or has no access to the new project.
- How automatic goal progress treats private or inaccessible sub-goals and projects: hidden goals leave the count a person sees, but nothing says whether the percentage changes too.
- Whether archived projects or subtasks count, how an empty project counts, and what stops loops of parent goals.
- What a closed goal does with its automatic progress.
- What guests may do with goals.
- Which plan each template or goal endpoint needs, and what the API returns after a downgrade.
- Why the API leaves out a task template's assignee. This should be checked with a real token before the import is designed.
- Whether the organisation export contains templates and goals.

[tt]: https://help.asana.com/s/article/task-templates?language=en_US
[pt]: https://help.asana.com/s/article/project-templates?language=en_US
[ptd]: https://help.asana.com/s/article/management-dashboard-for-project-templates?language=en_US
[cpt]: https://help.asana.com/s/article/create-projects-quickly-with-templates?language=en_US
[pp]: https://help.asana.com/s/article/project-permissions?language=en_US
[ed]: https://help.asana.com/s/article/editor-access-level?language=en_US
[dom]: https://help.asana.com/s/article/domain-wide-admin-controls?language=en_US
[b]: https://help.asana.com/s/article/bundles?language=en_US
[bf]: https://help.asana.com/s/article/bundles-faq?language=en_US
[price]: https://asana.com/pricing
[f1]: https://forum.asana.com/t/updating-created-projects-after-a-template-is-edited/709486
[f2]: https://forum.asana.com/t/keeping-projects-created-from-templates-and-templates-in-sync/55293
[gs]: https://help.asana.com/s/article/get-started-with-asana-goals?language=en_US
[gf]: https://help.asana.com/s/article/asana-goals-faq?language=en_US
[gp]: https://help.asana.com/s/article/goals-privacy-and-sharing?language=en_US
[gt]: https://help.asana.com/s/article/goal-types-and-templates?language=en_US
[pr]: https://help.asana.com/s/article/progress-status-and-connecting-work-to-goals?language=en_US
[st]: https://help.asana.com/s/article/setting-and-tracking-progress-towards-goals?language=en_US
[vf]: https://help.asana.com/s/article/viewing-and-filtering-your-goals?language=en_US
[wg]: https://help.asana.com/s/article/weighted-goals?language=en_US
[sm]: https://help.asana.com/s/article/goals-strategy-map?language=en_US
[org]: https://help.asana.com/s/article/managing-organization-settings?language=en_US
[rb]: https://help.asana.com/s/article/role-based-access-control-with-custom-roles?language=en_US
[ppr]: https://help.asana.com/s/article/project-progress-and-status-updates?language=en_US
[po]: https://help.asana.com/s/article/portfolio-progress-and-reporting?language=en_US
[oas]: https://raw.githubusercontent.com/Asana/openapi/master/defs/asana_oas.yaml
[sc]: https://developers.asana.com/docs/oauth-scopes
[oa]: https://developers.asana.com/docs/oauth
[pat]: https://developers.asana.com/docs/personal-access-token
[err]: https://developers.asana.com/docs/errors
[oe]: https://developers.asana.com/reference/organization-exports
[ge]: https://developers.asana.com/docs/graph-exports
