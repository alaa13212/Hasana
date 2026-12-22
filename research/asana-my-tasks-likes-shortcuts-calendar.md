# Asana: My Tasks sections, likes, shortcuts and Calendar

Read on 2026-12-22. Answers issue 354.

How to read this:

- Main sources are Asana's Help Center, its public OpenAPI file and browser vendors' own pages.
- "Forum, Asana staff" means a post by an Asana employee. Those posts are dated because some are old.
- "Forum, user" means weak evidence, used only where official pages say nothing.
- "Inference" marks our own reasoning, not a sourced fact.
- Nothing here was tested in a live Asana account.

## 1. My Tasks sections

### Making and ordering

- A person can create, rename, reorder and delete their own sections. [My Tasks][mt]
- Sections are reordered by dragging them up or down. There is no stated need for a set number. [Using My Tasks well][max]
- In a list, `Tab+N` creates a section. [Sections][sec], [Shortcuts][ks]
- One section is special: **Recently assigned**. It can be renamed but not deleted. [My Tasks][mt]
- In project board view a section must be empty before it can be deleted. Whether My Tasks works the same way is not stated. [Board view][bv]
- Tasks can be reordered by dragging, unless the list is sorted by due date. [My Tasks][mt]
- Sorting in list view keeps tasks inside their sections and sorts within each one. Group by can use sections or another field. [My Tasks][mt]
- My Tasks saves its sort, filter and view choices by itself. Project views do not. [My Tasks][mt]
- Sections belong to the assignee only. The API returns `assignee_section` only when the caller is the assignee, and it can only be set to a section in that person's own list. [OpenAPI][oas] (`assignee_section`)
- Someone looking at another person's My Tasks without granted access cannot see sections, make them or reorder tasks. The owner can grant access to manage it. That access does not reveal tasks the visitor could not already see. [My Tasks][mt]

### Where new tasks land

| How the task arrives | Where it goes |
|---|---|
| Assigned to you | Recently assigned. [My Tasks][mt] |
| Emailed to Asana | Recently assigned. [My Tasks][mt] |
| "Add task" under a section | The page offers this under "the desired section", so it goes there. [My Tasks][mt] |
| "+ Add task" button at the top | Not stated. |

- A task made in My Tasks is assigned to you and private to you. Adding it to a project shows it to that project's members. [My Tasks][mt]
- Top or bottom of Recently assigned: not stated for the app. The API's "add task to section" call inserts at the top unless told otherwise. [OpenAPI][oas] (`/sections/{section_gid}/addTask`) The API's old, deprecated field put "inbox" and "upcoming" items at the top and others at the bottom. [OpenAPI][oas] (`assignee_status`)

### Auto-promotion and rules

- **There is no built-in auto-promotion today.** To get the old Later to Upcoming to Today behavior, a person adds two rules: one for a due date coming close, one for due today. [Rules in My Tasks][rules]
- Before 2021 there were four fixed sections (Recently Assigned, Today, Upcoming, Later), and tasks moved between them by due date. Asana replaced them with sections the user fully controls. [Forum, Asana staff, 2021-02-09][api2021]
- These rules act on a task in any section, including Recently assigned. They run between midnight and 1am, not at once. [Rules in My Tasks][rules]
- Ready-made triggers include due date approaching, task overdue and task completed. A lightning bolt marks a section that has a rule. [Rules in My Tasks][rules]
- On the free Personal plan, "Due date is approaching" is the only rule on offer. Custom rules need a paid plan. [Rules in My Tasks][rules]
- Rules can also act on a section move. Asana's example is a Snooze section that pushes the due date out a week. [Using My Tasks well][max]
- Older posts and articles that describe automatic Today and Upcoming moves are about the pre-2021 version.

## 2. Likes

### What can be liked, and where it shows

- A like is a thumbs up. It works on tasks, task comments, task attachments and task completion. Clicking again removes it. [Task fields][tf]
- A task's like shows beside its name in the list and at the top of its details. It can also be given from an Inbox notification. [Task fields][tf]
- Emoji reactions on comments are separate from likes. [Comments][com] The API has `likes` and `reaction_summary` as separate fields on a comment. [OpenAPI][oas] (`StoryResponse`)
- Merging a duplicate task carries its likes to the main task. [Task actions][ta]
- Likes can be used as a sort in My Tasks. [My Tasks][mt]

### Who sees them

- Anyone with access to a task sees its comments. [Comments][com] The Help Center gives no separate privacy rule for likes. Inference: whoever sees the task or comment sees its likes.
- Likes are not anonymous. The API returns `num_likes`, `liked` and `likes`, a list naming each user, for tasks and comments. [OpenAPI][oas] (`Like`, `TaskResponse`, `StoryResponse`)
- The Help Center does not say how the app shows the names, for example on hover.
- Who may like is stated two ways on one page. The table lets editors, commenters and viewers post comments and likes. The text says viewers cannot comment, and can comment and like only when assigned the task. [Task permissions][tp]

### Who is told

| What is liked | Who is told | Source |
|---|---|---|
| Task | Its creator and assignee (Inbox page) | [Inbox][inbox] |
| Task | Its collaborators (two other pages) | [Understanding tasks][ut], [Email notifications][email] |
| Comment | The comment's author | [Inbox][inbox], [Email notifications][email] |
| Attachment | "Your attachment receives a like" | [Inbox][inbox], [Email notifications][email] |
| Completion | "Your task completion receives a like" | [Inbox][inbox], [Email notifications][email] |

- **Asana's own pages disagree on task likes**: creator and assignee, or every collaborator.
- Nobody is notified of their own actions. [Inbox][inbox]
- Email types can be switched on and off one by one in settings. [Email notifications][email]
- Phone push lists do not include likes. [iOS][ios], [Android][and]
- For Inbox, official pages name no like switch. In 2026 a community leader posted a screenshot of a setting called "When someone likes or reacts to your work", without being sure what it covers. [Forum, user, 2026][react]
- Whether several likes are grouped into one notification is not stated.

## 3. Keyboard shortcuts

### Full list

From [Shortcuts][ks]. Keys are the same on Mac and Windows unless two are shown (Mac, then Windows). `Cmd+/` or `Ctrl+/` opens the list inside Asana.

**Inbox**

| Action | Keys |
|---|---|
| Up, down | `K`, `J` |
| Activity tab | `A` |
| Archive tab | `D` |
| Join or leave task | `F` |
| Archive | `I` or `E` |
| Move to Inbox | `U` |

**Tasks**

| Action | Keys |
|---|---|
| Quick add task | `Tab+Q` |
| Delete selected | `Tab+Del` |
| Complete selected | `Cmd+Return`, `Ctrl+Enter` |
| Open details | `Tab+Enter` |
| Close details | `Esc` |
| Set due date | `Tab+D` |
| Assign to me | `Tab+M` |
| Assign to someone | `Tab+A` |
| Go to description | `Tab+R` |
| Like | `Tab+K` |
| Comment | `Tab+C` |
| Add collaborators | `Tab+F` |
| Join task | `Tab+J` |
| Leave task | `Tab+L` |
| Add tag | `Tab+T` |
| Add to project | `Tab+P` |
| Add or focus subtasks | `Tab+S` |
| Full screen or focus mode | `Tab+X` |

**Making and moving**

| Action | Keys |
|---|---|
| New task | `Enter` |
| New task above | `Shift+Enter` |
| New section | `Tab+N` |
| Follow-up task | `Shift+Tab+F`, `Shift+Ctrl+F` |
| Change selected task | `Up`, `Down` |
| Move task up, down | `Cmd+Up/Down`, `Ctrl+Up/Down` |
| Move to next or previous section | `Cmd+Shift+Up/Down`, `Ctrl+Shift+Up/Down` |
| Copy tasks | `Cmd+C`, `Ctrl+C` |
| Paste tasks, one per line | `Cmd+V`, `Ctrl+V` |
| Select a range | `Shift+Click`, or `Shift+Up/Down` |
| Add one to the selection | `Cmd+Click`, `Ctrl+Click` |

**Getting around and app**

| Action | Keys |
|---|---|
| My tasks | `Tab+Z` |
| Inbox | `Tab+I` |
| Home | `Tab+H` |
| Collapse sidebar | `Tab+O` |
| Search | `Tab+/` |
| Move between fields in a list | `Right`, `Right` |
| Show shortcuts | `Cmd+/`, `Ctrl+/` |
| Close right pane | `Esc` |
| Post comment, from the comment box | `Tab+Enter` |
| "What it sounds like" (must first be turned on in Settings, Hacks) | `Tab+B` |

**Desktop app only**

| Action | Mac | Windows |
|---|---|---|
| New window | `Cmd+N` | `Ctrl+N` |
| New tab | `Cmd+T` | `Ctrl+T` |
| Close tab | `Cmd+W` | `Ctrl+W` |
| Close window | `Cmd+Shift+W` | `Ctrl+Shift+W` |
| Reopen tab | `Cmd+Shift+T` | `Ctrl+Shift+T` |
| Next tab | `Cmd+Option+Right` | `Ctrl+Tab` |
| Previous tab | `Cmd+Option+Left` | `Ctrl+Shift+Tab` |
| Move tab right | `Ctrl+Shift+PgUp` | `Ctrl+Shift+PgUp` |
| Move tab left | `Ctrl+Shift+PgDn` | `Ctrl+Shift+PgDn` |
| Minimize | `Cmd+M` | `Ctrl+M` |
| Hide | `Cmd+H` | `Ctrl+H` |
| Quit | `Cmd+Q` | `Ctrl+Q` |
| Create task | `Cmd+Shift++` | `Ctrl+Shift++` |

**Text editing**, from [Text formatting][txt]

| Action | Mac | Windows |
|---|---|---|
| Bold | `Cmd+B` | `Ctrl+B` |
| Italic | `Cmd+I` | `Ctrl+I` |
| Underline | `Cmd+U` | `Ctrl+U` |
| Strike | `Cmd+Shift+X` | `Ctrl+Shift+X` |
| Monospace | `Cmd+Shift+M` | `Ctrl+Shift+M` |
| Bulleted list | `Cmd+Shift+8` | `Ctrl+Shift+8` |
| Numbered list | `Cmd+Shift+7` | `Ctrl+Shift+7` |
| Indent | `Cmd+]` | `Ctrl+]` |
| Outdent | `Cmd+[` | `Ctrl+[` |
| Link | `Cmd+K` | `Ctrl+K` |

Asana's pages clash on `Tab+K`: like a task in [Shortcuts][ks], global search in the [screen reader guide][sr].

### Conflicts with browsers

Asana publishes no conflict list. This compares its list with the browsers' own lists. A shared key is a possible clash. It does not prove that the page or the browser wins.

| Asana key | Browser meaning |
|---|---|
| Any `Tab` + letter | `Tab` moves focus through a page in [Chrome][chr] and [Safari][saf]. Holding it as a modifier competes with keyboard access. |
| `Ctrl+Up`, `Cmd+Up/Down` (move task) | Top of page in [Firefox][ff]. Top or bottom of page in [Safari][saf]. |
| `Ctrl+K` (link) | Search from the address bar in [Chrome][chr] and [Edge][edge], Windows. |
| `Ctrl+U` (underline) | View source in [Chrome][chr] and [Edge][edge], Windows. |
| `Ctrl+Shift+M` (monospace) | Switch user or guest in [Chrome][chr] and [Edge][edge]. |
| `Cmd+[`, `Cmd+]` (outdent, indent) | Back and forward in [Chrome][chr] and [Safari][saf]. |
| `/` inside `Tab+/` | Quick find in [Firefox][ff]. |
| `Ctrl+N`, `T`, `W`, `Shift+T`, `Tab` (desktop app) | The same window and tab actions in [Chrome][chr] and [Edge][edge]. |
| `Ctrl+H` (desktop app) | History in [Chrome][chr] and [Edge][edge]. |
| `Ctrl+M` (desktop app) | Mute tab in [Edge][edge] and [Firefox][ff]. |
| `Ctrl+Shift++` (desktop app) | Very close to zoom in, `Ctrl++`, in [Edge][edge]. |

- `Ctrl+/` and `Tab+Q` are not on the Chrome, Edge or Safari lists we read.
- `Ctrl+Enter` only has an address bar meaning in [Edge][edge], so it is low risk in a page.
- The single letter Inbox keys raise an accessibility point. WCAG 2.1.4 says letter-only shortcuts must be possible to turn off or remap, or work only while their part of the page has focus. [W3C][wcag] Asana's shortcut page mentions neither turning off nor remapping.
- The Firefox facts come from a search extract of Mozilla's page. The page would not load in our tools.

### Right to left and other keyboards

- Asana warns that some shortcuts may not work on a non-English keyboard. It does not say which. [Shortcuts][ks]
- **Asana gives no right to left baseline.** Its language list has no Arabic, Hebrew or other right to left language. [Display settings][disp] Staff said in 2017 that right to left was not supported. We found no later official word. [Forum, Asana staff, 2017-10-03][rtl]
- The shortcuts page has no mirrored keys. The keys tied to left and right are `Right, Right` for fields, `Cmd+Option+Left/Right` for desktop tabs, and `Cmd+[` and `Cmd+]` for indenting. [Shortcuts][ks], [Text formatting][txt]
- With `dir="rtl"`, table columns run from right to left. [W3C][dir] Inference: "next field" should be the left arrow there, and indent keys need a choice about direction. Up, down and `Tab` chords are not affected by direction.
- Browsers report a pressed key in two ways: `key` is the character produced, and `code` is the physical key whatever the layout. [MDN][code] Inference: on an Arabic layout, matching only the Latin letter in `key` misses letter shortcuts. Matching `code` finds the same physical key, but its printed letter differs on layouts such as AZERTY.

## 4. Calendar view

### Which places have one

| Place | Calendar? |
|---|---|
| Project | Yes. [Calendar view][cal] |
| My Tasks | Yes, month and week. [Calendar view][cal] |
| Team | Yes, read-only, across all its projects. Tasks cannot be added there. [Teams][team] |
| Search results | Yes, as list or calendar. [Search][search] |
| Portfolio | **None documented.** |

- The portfolio views page documents list and timeline only. The portfolio timeline shows projects and their milestones, not their tasks. [Portfolio views][pv] A user request for a portfolio calendar dates from 2019. [Forum, user][pcal]
- A saved advanced search shown as a calendar, or a team calendar, are the closest documented substitutes.

### Month and week

- Both projects and My Tasks have month and week view, chosen from a menu in the header. [Calendar view][cal]
- Project week view shows 5 to 7 days, with switches for weekends and multi-day tasks. [Calendar view][cal]
- The first day of the week can be Saturday, Sunday or Monday, as a personal setting. [Display settings][disp]
- Filters work in both views. Colors can follow a custom field. The task card shows a subtask count. [Calendar view][cal]
- In a project, "Save view" saves the layout for everyone. [Calendar view][cal]
- A repeating task shows only its next date, not all future ones. [Scheduling][sch]

### Multi-day, undated and completed tasks

- A task with a start and due date shows its date range in the calendar. [Forum, Asana staff, 2017-10-17][start] Start dates need a paid plan. [Scheduling][sch]
- Multi-day tasks can be hidden. That switch is documented for week view only. [Calendar view][cal]
- Undated tasks are not on the grid. The project calendar has an option to view them. In My Tasks, "No date" opens a side list and a small calendar, and tasks can be dragged from it onto a day in week view. [Calendar view][cal]
- The two pages differ on the name and place: one says "No date", the other says "Unscheduled" and that it appears only in week view. [Calendar view][cal], [My Tasks views][vmt]
- Subtasks show on a project calendar only if they have a due date and were added to the project themselves. [Calendar view][cal]
- A task is completed by hovering its name and clicking the check. [Calendar view][cal]
- The My Tasks calendar can show all, incomplete or completed tasks. [Calendar view][cal] The default for calendars is not stated. The API file calls incomplete-only "the default view for My Tasks", without naming calendar. [OpenAPI][oas] (`/user_task_lists/{gid}/tasks`)

### Creating and dragging

- Clicking empty space on a day creates a task there. Week view also has "+ Add task" at the bottom of each day. [Calendar view][cal] Another page says to double click. [Planning with calendar][plan]
- Dragging a task to another day changes its due date. [Calendar view][cal]
- In the My Tasks 7-day view, tasks can be dragged up and down within a day to set their order. [Calendar view][cal] This is not stated for projects or month view.
- What happens to the start date when a multi-day task is dragged is not in the Help Center. A 2017 user report says the end date moved by calendar days and could land on a hidden weekend. [Forum, user][start]
- Pulling a task's edge to make it longer is documented for neither view. A December 2025 feature request says My Tasks calendar lacks it. [Forum, user, 2025-12-15][edge2]

### Phone

- The mobile app has a calendar, for reviewing and rescheduling. [Planning with calendar][plan]
- It has been on iOS and Android since 2017 and shows start dates. [Forum, Asana staff, 2017-10-17][start]
- The website in a phone browser is not supported. [Browser support][brow]
- Portfolio pages for iOS and Android describe no calendar. [iOS portfolios][pios], [Android portfolios][pand]

## 5. Where sources are silent

- My Tasks: where the top "+ Add task" button puts a task, where a new section appears, top or bottom order inside Recently assigned, and what happens to the tasks in a deleted section.
- Likes: how names are shown, a privacy rule of their own, an official Inbox switch, and grouping. Asana's pages conflict on who is told of a task like.
- Shortcuts: conflicts with browsers, turning keys off or remapping, which non-English layouts fail, and anything about right to left.
- Calendar: default for completed tasks, crowded days in month view, multi-day drag and resize, multi-day bars crossing weeks, and month or week layout, dragging and undated tasks on a phone.
- Portfolios: no official statement that a calendar is missing. It is just absent from the pages.

[mt]: https://help.asana.com/s/article/my-tasks?language=en_US
[max]: https://help.asana.com/s/article/maximize-productivity-with-my-tasks?language=en_US
[bv]: https://help.asana.com/s/article/board-view?language=en_US
[sec]: https://help.asana.com/s/article/sections?language=en_US
[ks]: https://help.asana.com/s/article/keyboard-shortcuts?language=en_US
[rules]: https://help.asana.com/s/article/rules-in-my-tasks?language=en_US
[vmt]: https://help.asana.com/s/article/views-in-my-tasks?language=en_US
[oas]: https://github.com/Asana/openapi/blob/master/defs/asana_oas.yaml
[api2021]: https://forum.asana.com/t/upcoming-changes-coming-to-my-tasks-in-asana-and-the-api-breaking-changes/109717
[tf]: https://help.asana.com/s/article/task-fields?language=en_US
[ta]: https://help.asana.com/s/article/task-actions?language=en_US
[com]: https://help.asana.com/s/article/task-comments-and-attachments?language=en_US
[tp]: https://help.asana.com/s/article/task-permissions?language=en_US
[inbox]: https://help.asana.com/s/article/inbox?language=en_US
[ut]: https://help.asana.com/s/article/understanding-tasks?language=en_US
[email]: https://help.asana.com/s/article/email-notifications?language=en_US
[ios]: https://help.asana.com/s/article/asana-for-ios?language=en_US
[and]: https://help.asana.com/s/article/android-basics?language=en_US
[react]: https://forum.asana.com/t/is-there-a-way-to-turn-off-notifications-for-emoji-reactions-on-task-comments/1145990
[txt]: https://help.asana.com/s/article/text-formatting-in-asana?language=en_US
[sr]: https://help.asana.com/s/article/asana-overview-for-screen-reader-users?language=en_US
[chr]: https://support.google.com/chrome/answer/157179?hl=en
[edge]: https://support.microsoft.com/en-us/microsoft-edge/keyboard-shortcuts-in-microsoft-edge-50d3edab-30d9-c7e4-21ce-37fe2713cfad
[saf]: https://support.apple.com/guide/safari/keyboard-and-other-shortcuts-cpsh003/mac
[ff]: https://support.mozilla.org/en-US/kb/keyboard-shortcuts-perform-firefox-tasks-quickly
[wcag]: https://www.w3.org/WAI/WCAG22/Understanding/character-key-shortcuts.html
[disp]: https://help.asana.com/s/article/display-settings?language=en_US
[rtl]: https://forum.asana.com/t/rtl-support-for-arabic-hebrew/9134
[dir]: https://www.w3.org/International/questions/qa-html-dir
[code]: https://developer.mozilla.org/en-US/docs/Web/API/KeyboardEvent/code
[cal]: https://help.asana.com/s/article/calendar-view?language=en_US
[plan]: https://help.asana.com/s/article/planning-with-asana-calendar?language=en_US
[team]: https://help.asana.com/s/article/team-basics?language=en_US
[search]: https://help.asana.com/s/article/search-and-search-views?language=en_US
[pv]: https://help.asana.com/s/article/portfolio-views?language=en_US
[pcal]: https://forum.asana.com/t/calendar-view-for-portfolios/63447
[sch]: https://help.asana.com/s/article/scheduling-tasks-using-start-dates-due-dates-and-times?language=en_US
[start]: https://forum.asana.com/t/start-dates-are-here/9845
[edge2]: https://forum.asana.com/t/allow-to-drag-start-and-due-dates-in-calendar-view/1114161
[brow]: https://help.asana.com/s/article/troubleshooting-browser-and-connectivity-issues?language=en_US
[pios]: https://help.asana.com/s/article/portfolios-on-ios?language=en_US
[pand]: https://help.asana.com/s/article/portfolios-on-android?language=en_US
