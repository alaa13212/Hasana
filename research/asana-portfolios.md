# How Asana's portfolios, status updates and project Overview work

Research for issue #173 (child of the Phase 2 map #170). It also gives the API facts that #188 (crawl Asana portfolios and status updates) needs.

Facts only, taken from Asana's Help Center and developer reference, read on 2026-12-18. Help Center articles were all marked "Last updated November 18, 2026". Places where the sources say nothing are marked **Sources silent**.

## Sources

- [H-PO] Help Center: [Portfolios overview](https://help.asana.com/s/article/portfolios-overview?language=en_US)
- [H-PV] Help Center: [Portfolio views](https://help.asana.com/s/article/portfolio-views?language=en_US)
- [H-PP] Help Center: [Portfolio progress and reporting](https://help.asana.com/s/article/portfolio-progress-and-reporting?language=en_US)
- [H-PS] Help Center: [Portfolio privacy and sharing](https://help.asana.com/s/article/portfolio-privacy-and-sharing?language=en_US)
- [H-PI] Help Center: [Individual portfolio permissions](https://help.asana.com/s/article/individual-portfolio-permissions?language=en_US)
- [H-PF] Help Center: [Portfolios FAQ](https://help.asana.com/s/article/portfolios-faq?language=en_US)
- [H-SU] Help Center: [Project progress and status updates](https://help.asana.com/s/article/project-progress-and-status-updates?language=en_US)
- [H-OV] Help Center: [Project overview tab](https://help.asana.com/s/article/project-overview-tab?language=en_US)
- [A-PF] API: [Portfolios schema](https://developers.asana.com/reference/portfolios), [GET /portfolios](https://developers.asana.com/reference/getportfolios), [GET /portfolios/{gid}](https://developers.asana.com/reference/getportfolio), [GET /portfolios/{gid}/items](https://developers.asana.com/reference/getitemsforportfolio)
- [A-PM] API: [GET /portfolio_memberships](https://developers.asana.com/reference/getportfoliomemberships), [GET /memberships](https://developers.asana.com/reference/getmemberships)
- [A-SU] API: [Status updates schema](https://developers.asana.com/reference/status-updates), [GET /status_updates](https://developers.asana.com/reference/getstatusesforobject)
- [A-PS] API: [Project statuses (deprecated)](https://developers.asana.com/reference/project-statuses), [GET /projects/{gid}](https://developers.asana.com/reference/getproject)
- [A-ER] API: [Errors](https://developers.asana.com/docs/errors)

## Plans

- Portfolios are available on Advanced, Enterprise and Enterprise+, plus the legacy Business and Legacy Enterprise tiers. Starter and Personal are not listed. [H-PO, H-PF]
- Project status updates and the project Overview tab are listed for Personal, Starter, Advanced, Enterprise, Enterprise+, Premium, Business and Legacy Enterprise, so every plan. [H-SU, H-OV]
- Custom fields inside a project status update need Advanced, Enterprise, Enterprise+, Business or Legacy Enterprise. [H-SU]
- Restricting portfolio customization and sharing to admins only, and the portfolio PDF summary export, need Enterprise or Enterprise+ (the first also Legacy Enterprise). [H-PS]
- Individual portfolio permissions are "in limited release and not yet available for all users". [H-PI]

## Portfolios

### What a portfolio holds

- Projects and other portfolios (nested portfolios). Items are added with **Add work** (search an existing one, or create a new project or portfolio from the drop-down). [H-PO]
- Nesting depth: **Sources silent** on any depth limit. A portfolio that contains portfolios has its Timeline tab disabled until the nested portfolios are removed. [H-PO]
- Project templates can be attached to a portfolio; they then appear in the Add work drop-down to create projects from. [H-PO]
- A project can be in several portfolios: the project Overview has a "Connected portfolios" list from which it can be removed from each one. [H-PO]
- Limits: at most 1500 projects per portfolio, archived projects included [H-PF]; the API states "Each portfolio holds a maximum of 1500 items" [A-PF]. At most 100 custom fields per portfolio [H-PF]. Up to 20 portfolios in Recents [H-PF].
- Adding a project to your portfolio makes you a status follower of it: "You will get notified when any of the projects in your portfolio have a status update." [H-PF]
- Portfolios can be archived: an archived portfolio shows a banner and an archive icon and stays reachable by search, links and parent portfolios. [H-PO]

### Columns and views

- **List view** shows the projects and portfolios in the portfolio, with each item's owner, priority, rollups, status, due date, and task or milestone progress. [H-PV]
- Custom fields can be added, hidden or removed as columns. Milestone progress can be toggled on; at most 12 milestones show before truncation. A "Connected goals" column can be toggled on. [H-PV]
- Filter (up to 10): status, team, owner, single/multi-select, people and date custom fields, start/due date, goals. Sort (up to 10): name, status, owner, start/due date, duration, time remaining, priority, the same custom field kinds, goals. Group by owner, status, due date and other fields. A layout can be saved as the default for everyone. [H-PV]
- **Timeline** shows items (up to 1500) on a grid; project tasks do not show, project milestones do. [H-PV]
- **Progress** tab: the portfolio's own status (on track, at risk, off track, on hold, complete, dropped), counts of projects on track, at risk, off track and total, owner, date range, description, connected goals, and the most recent status update. [H-PP]
- **Dashboard** tab: task count cards (complete, incomplete, overdue, total) and four customizable preset charts (incomplete tasks by project, projects by status, upcoming tasks by assignee, projects by owner). Data includes nested portfolios and is limited by the viewer's permissions. [H-PP]
- **Rollups** sum numeric global custom fields or time tracking fields across the portfolio's projects; they are being migrated to formula custom fields. [H-PP]
- Clicking an item opens a right pane showing its latest status update, past status updates, description, members, and dates, with actions to update or request a status. [H-PO]

### Progress

- Progress is shown per item as task progress or milestone progress (a choice in the view). [H-PV]
- The portfolio's own status is set by hand through a portfolio status update. **Sources silent** on any automatic roll-up of child project statuses into the portfolio status beyond the counts on the Progress tab. [H-PP]

### Sharing, roles and private projects

- A portfolio is private (only members) or public to the organization or workspace. [H-PS] The API exposes this as `privacy_setting` (`public_to_domain`, `members_only`) and the boolean `public`; new portfolios are private by default in the API, and admins can restrict `privacy_setting` values. [A-PF]
- Admins can set the default privacy for new portfolios (Public to organization or Private to members) in the admin console. [H-PS]
- Member access levels: Admin, Editor, Viewer (plus No Access). Only admins assign admins. Public portfolios give non-members Editor by default, adjustable by admins. If a user has two levels through different roles, the higher wins. [H-PI] The API lists portfolio access levels `admin`, `editor`, `viewer` and notes that commenter is not yet supported. [A-PM]
- Editors can set status (including complete), add or remove items, create projects or portfolios inside, and post messages. Viewers can view, export, and comment on statuses or messages when added as collaborators. Acting on an item inside depends on that item's own project permissions. [H-PI]
- Private items: a viewer without access sees a banner "This portfolio contains projects or portfolios you don't have access to" and a **View all** list showing only who added the item, when, whether it is a project or portfolio, and who its admins are, with a **Request access** button. Details stay hidden until access is granted; items cannot be hidden from the list. [H-PI, H-PS, H-PF]
- New members get an inbox notification and, with email notifications on, a weekly report email (at most 20 such emails a week, 50 projects per email). [H-PS, H-PF]
- Public portfolio status updates are fully visible on the Progress tab even to users who cannot see every project in the portfolio. [H-PP]

## Status updates

### Status values

- Projects and portfolios: `on_track`, `at_risk`, `off_track`, `on_hold`, `complete`, `dropped`. Goals: `on_track`, `at_risk`, `off_track`, `achieved`, `partial`, `missed`, `dropped`. [A-SU, H-SU, H-PP]
- A project is completed by choosing **Complete** as its status; Asana recommends completing before archiving, since archiving does not change the status. [H-SU]

### What an update carries

- In the UI: a status, a title, details (progress, project or portfolio owner, dates), chosen custom fields, sections (Summary, What we've accomplished, What's blocked, Next steps; reorderable), highlights dragged in (for projects: completed milestones, overdue tasks; for portfolios: projects on track or at risk), charts, and attachments (portfolio). Asana remembers the block structure for the next update. [H-SU, H-PP]
- A portfolio update needs a status of on track, at risk, off track or on hold and at least one text block before it can be posted. [H-PP]
- Updates are snapshots: project name, custom fields, task names, due dates and assignees in an update are frozen when it is posted. [H-SU]
- Through the API an update has `title`, `text`, `html_text` (opt-in; includes tables), `status_type`, `author`, `created_by`, `created_at`, `modified_at`, `parent` (project, portfolio or goal), `resource_subtype` (`project_status_update`, `portfolio_status_update`, `goal_status_update`), likes and `reaction_summary`. Updates can be created and deleted but not modified. [A-SU]
- **Sources silent** on whether highlights, charts and custom field snapshots appear in the API's `html_text` (only tables are mentioned).

### Who posts and who sees

- "Any project member can set a status." [H-SU] For portfolios, Editors and Admins can set status. [H-PI]
- You can delete only your own project status update. [H-SU]
- Collaborators added to an update see its whole content even without project access; clicking an item they cannot access shows a request-access page. [H-SU, H-PP]

### Where it appears

- In the project's Overview tab (current status, plus a dots diagram of past updates) and in the project's Messages. [H-SU]
- In a portfolio's right pane for that project (latest and past updates) and in the portfolio list's status column. [H-PO, H-PV]
- Portfolio owners following the project are notified of each new update. [H-PF]
- Members can turn off notifications for an update with a checkbox. [H-SU]

### Reminders and cadence

- "Each project's owner will receive a weekly task each Thursday to update the status of their project due Friday." The owner can turn this off with the **Remind me to update the status every Friday** switch. [H-SU]
- Anyone can **request** a status update from the Overview or a portfolio pane. [H-SU, H-PO] **Sources silent** on how a request is delivered.
- **Sources silent** on reminders for portfolio statuses and on any configurable cadence other than the weekly Friday one.

## Project Overview tab

Available on every plan. [H-OV] It shows:

- The project's **description** (free text). [H-OV]
- **Project roles**: the owner plus a free-text role per member (examples: Approver, Contributor); from here a member can be made owner or removed. [H-OV]
- **Connected goals** and **Connected portfolios** (only portfolios the viewer can access). [H-OV, H-SU]
- **Key resources**: attached files (computer, Dropbox, Google Drive, OneDrive/SharePoint) and an optional **project brief**, a rich-text document with mentions, tables, images, embeds and text-to-task conversion. [H-OV]
- **Milestones** (paid plans), with a + to add one. [H-OV]
- **Status**: the current status, "Request a status update or update the project's status", a dots diagram of past updates, due date or date range, and a way to send Messages to members. [H-SU]

## API for the crawl (#188)

Base URL `https://app.asana.com/api/1.0`. OAuth scope `portfolios:read` for portfolio endpoints. List endpoints page with `limit` (1 to 100) and `offset`; `next_page` comes back only when `limit` is set, and offsets can expire. [A-PF, A-SU]

### Portfolios

- `GET /portfolios?workspace={gid}` lists portfolios. `workspace` is required. **Owner rule:** for a regular user (personal access token or OAuth) it returns only portfolios owned by that user; `owner` defaults to the current user and, if given, must be that user. A **Service Account** without `owner` gets every portfolio in the workspace. [A-PF]
- Useful `opt_fields` (from its enum): `name, archived, color, created_at, created_by.name, owner.name, members.name, privacy_setting, public, default_access_level, start_on, due_on, permalink_url, resource_subtype, workspace.name, current_status_update, current_status_update.title, current_status_update.resource_subtype, custom_field_settings.custom_field.name, custom_field_settings.custom_field.type, custom_fields, custom_fields.display_value, project_templates.name`. [A-PF]
- `GET /portfolios/{portfolio_gid}` returns one portfolio with the same fields. [A-PF]
- `GET /portfolios/{portfolio_gid}/items` lists the portfolio's items, each a compact project (`resource_subtype` `default_project` or `custom`) or compact portfolio (`default_portfolio` or `custom`), so nesting is read by recursing into portfolio items. The `opt_fields` enum lists only `offset, path, uri`; **sources silent** on which project fields can be added there. At most 1500 items per portfolio. [A-PF]
- Members: `GET /portfolio_memberships?portfolio={gid}` with `opt_fields=access_level,user.name,portfolio.name` (its schema is named `DeprecatedPortfolioMembershipCompact`), or the newer `GET /memberships?parent={portfolio_gid}` whose portfolio `access_level` values are `admin`, `editor`, `viewer`. [A-PM]
- A project's own record has no `portfolios` field, so which portfolios hold a project is read only from the portfolio side. [A-PS]

### Status updates

- `GET /status_updates?parent={project_or_portfolio_or_goal_gid}`; `parent` is required, `created_since` (ISO 8601) is optional. [A-SU]
- `opt_fields` enum: `author, author.name, created_at, created_by, created_by.name, hearted, hearts, hearts.user, hearts.user.name, html_text, liked, likes, likes.user, likes.user.name, modified_at, num_hearts, num_likes, offset, parent, parent.name, parent.resource_subtype, path, reaction_summary, reaction_summary.count, reaction_summary.emoji_base, reaction_summary.reacted, reaction_summary.variant, resource_subtype, status_type, text, title, uri`. The `hearts` fields are deprecated in favour of `likes`. [A-SU]
- For #188's "status, title, text, author, date": `opt_fields=status_type,title,text,html_text,author.name,created_by.name,created_at,modified_at,parent,resource_subtype`. [A-SU]
- **Sources silent** on result ordering.
- Project `current_status_update` (opt_fields `current_status_update`, `.title`, `.resource_subtype`) points at the latest update. The older `current_status` and the project statuses resource are deprecated: "New integrations should prefer using status updates." [A-PS]

### Plans and errors

- `402 Payment Required` means "the request was valid but the feature is only available to premium organizations and workspaces". [A-ER]
- **Sources silent** on exactly what `GET /portfolios` or `GET /status_updates?parent={portfolio}` return on a plan without portfolios (402, 403 or an empty list). The endpoint pages list only 400, 401, 403, 404 and 500. [A-PF, A-SU]
- **Sources silent** on whether status updates of private projects the token's user cannot see are returned; the general rule is 403 or 404 for objects without access. [A-ER]
