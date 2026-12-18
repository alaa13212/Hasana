# How Asana's Timeline, dependencies and milestones behave

Research for issue #171 (child of map #170). Facts only, taken from primary sources and read on 2026-12-18:

- Asana Help Center articles. All of them showed "Last updated November 18, 2026", except Dependency types, which showed November 25, 2026.
- Asana's published OpenAPI spec, `Asana/openapi` `defs/asana_oas.yaml` at commit `074afa4`, dated 2026-12-17. This spec drives developers.asana.com.

Each claim links its source. The last section lists the questions the sources leave unanswered.

## Sources

| Key | Source |
| --- | --- |
| [TL] | [How to use timeline view in Asana](https://help.asana.com/s/article/timeline?language=en_US) |
| [TLD] | [How to manage tasks with timeline view (dependencies, date shifting, work schedules)](https://help.asana.com/s/article/managing-tasks-and-dependencies-with-timeline?language=en_US) |
| [TLG] | [How to use Asana Timeline (Timeline vs Calendar vs Gantt)](https://help.asana.com/s/article/plan-and-execute-projects-with-timeline?language=en_US) |
| [AS] | [Auto-shifting dates for dependent tasks](https://help.asana.com/s/article/auto-shifting-dates-for-dependent-tasks?language=en_US) |
| [DEP] | [Task dependencies](https://help.asana.com/s/article/task-dependencies?language=en_US) |
| [DT] | [Dependency types](https://help.asana.com/s/article/dependency-types?language=en_US) |
| [CP] | [Critical path on timeline](https://help.asana.com/s/article/critical-path-on-timeline?language=en_US) |
| [GV] | [Gantt view](https://help.asana.com/s/article/gantt-view?language=en_US) |
| [SCH] | [Schedule tasks: start dates, due dates and times](https://help.asana.com/s/article/scheduling-tasks-using-start-dates-due-dates-and-times?language=en_US) |
| [TT] | [Task types: subtasks, milestones and more](https://help.asana.com/s/article/different-types-of-tasks?language=en_US) |
| [PS] | [Project progress and status updates](https://help.asana.com/s/article/project-progress-and-status-updates?language=en_US) |
| [API] | [Asana OpenAPI spec](https://github.com/Asana/openapi/blob/074afa4479cf852587f782883e9e1ea1e459d5e9/defs/asana_oas.yaml), rendered at [developers.asana.com/reference/tasks](https://developers.asana.com/reference/tasks) |
| [API-DEP] | [Set dependencies for a task](https://developers.asana.com/reference/adddependenciesfortask) and [Set dependents for a task](https://developers.asana.com/reference/adddependentsfortask) |

## Tier availability

- Timeline, dependencies, auto-shifting and Gantt are available on Starter, Advanced, Enterprise and Enterprise+, and on the legacy Premium, Business and Legacy Enterprise tiers. [TL] [TLD] [DEP] [AS] [GV]
- Start dates and start times are available on the same paid tiers. [SCH]
- Critical path is available only on Advanced, Enterprise and Enterprise+, and on the legacy Business and Legacy Enterprise tiers. [CP]

## Task dates

- A task has a due date. It can also have a due time, and it can have a date range made of a start date plus a due date. You set a start date through the Due date field. [SCH]
- Task dates default to today's date in four cases: you set a start time without a date or a due time; you set a start and due time without a date; you remove the due date after setting the time range; or you set only a start time or start date. [SCH]
- In the API, `start_on` is a date and `start_at` is a UTC date and time. Use one or the other, not both. `due_on` and `due_at` follow the same rule. "`due_on` or `due_at` must be present in the request when setting or unsetting the `start_on` parameter", and "`due_at` must be present in the request when setting or unsetting the `start_at` parameter". [API]
- In the API, a task cannot have a start date without a due date. This follows from the rule above and matches the help center's "defaults to today" behavior. [API] [SCH]

## Which tasks appear on the Timeline

- "Any task in your project with a due date or date range will automatically show up on your timeline." [TL]
- Tasks without due dates appear in an **Unscheduled tasks** section to the right of the timeline. A toolbar toggle hides that section. To schedule a task, drag it from the unscheduled bucket onto dates, or give it a due date in list or board view. [TL]
- A bar's length shows the span from the start date to the due date. Dragging a bar moves both dates, and dragging an edge changes the duration. Changes sync to all project views. [TLG]
- You can multi-select tasks (Cmd or Ctrl) and drag them together to reschedule them in bulk. [TL]
- Clicking a date on the timeline creates a task there. [TL]
- A filter shows Incomplete, Complete or All tasks. [TL]
- Zoom levels are Hours, Days, Weeks, Months, Quarters, Half-year and Years. [TLD]
- Bar colors come from Asana default colors or from a chosen custom field. You can save the color choice as the view for everyone. [TL]
- Anyone with access to the project can see its timeline. [TLD]

## Subtasks on the Timeline

- "Subtasks do not automatically inherit the project or assignee from their parent tasks. You need to manually add a subtask to a project and add a due date/date range for it to appear in the project's timeline." [TL]
- The same article also says that clicking the arrow left of a task box shows its subtasks, with a subtask count next to the task name. From there you can open a subtask, draw dependencies for it, and see its unscheduled subtasks. [TL]
- "Only the first level of subtasks will be displayed." Subtasks show only at zoom Days or larger. You cannot create subtasks from the timeline. [TL]
- A parent's expanded or collapsed state is shared: "Any of these actions taken on the timeline will become the timeline's default layout." [TL]
- Auto-shifting does not apply to subtasks by default. "You can mark subtasks as dependent on the parent task if you want to use auto-shifting for subtasks." [AS]
- Critical path leaves subtasks out of its calculation. [CP]
- Gantt view shows subtasks. [GV]

## Sections on the Timeline

- "Sections add a new level of categorization to your project plan." [TL]
- You can sort the timeline by start date, due date or assignee, and save the sort as the default view. "Once you sort your tasks on your timeline by start date, due date, or assignee, the project sections will disappear. To navigate back to your sections, sort by None." [TL]
- In Gantt view, the left-hand list is "divided into sections identical to your project's List view". [GV]

## Dependencies: kinds and limits

- A task can be marked as **blocked by** another task, or as **blocking** one. The blocking task is the precedent and the blocked task is the dependent. [DEP] [DT]
- "A single task can be dependent on multiple tasks, and multiple tasks can be dependent on a single task." [DEP]
- List view has separate **Blocked by** and **Blocking** columns. The help center says this split gives a "more accessible way to see extra-project dependencies", meaning dependencies on tasks outside the project. [DEP]
- There are four dependency types. Finish to start (FS) is the default at creation, and you can change the type afterwards. [DT]
  - **FS**: B cannot start until A is complete. Uses A's due date and B's start date.
  - **FF**: B cannot finish until A is complete. Uses A's due date and B's due date.
  - **SS**: B cannot start before A starts. Uses A's start date and B's start date.
  - **SF**: B must start before A can be completed. Uses A's start date and B's due date.
- In Gantt view, you pick a dependency's type from a drop-down on it after you create it. You can also multi-select tasks and choose "Chain dependencies" to link them in bulk. [GV]
- On the timeline, you draw a dependency by dragging the connector icon from one task to another. [TLD] [DEP]
- Limit: "A task can have at most 30 dependents and dependencies combined." [API-DEP] [API]
- The help center does not say whether Asana blocks circular dependencies. The critical path article says only: "Your critical path won't be highlighted if the task presents circular dependencies. For example, A is blocking B is blocking C is blocking A." [CP]
- Notifications: the assignee of the dependent task is notified when a precedent task is marked complete, or when its due date changes or is removed. A task with several precedents gets one notification, once all of them are complete. [DEP]

## Conflicts shown on the Timeline

- With no date conflict, a grey line connects a dependent task to its precedent. [TLD]
- "If dependent tasks overlap on your timeline, for example, if one task has a start date that starts before a task it is dependent on is completed, a red dependency line will show up on your timeline to indicate a potential conflict." [TLD]
- Critical path: "the longest chain of dependent tasks that need to be completed for your project to be finished". It counts task durations plus the gaps between tasks, and it is highlighted in yellow. It needs tasks with due dates, dependencies, and a last-due task that depends on other tasks. It works only for projects with at most 2000 tasks that have due dates. [CP]

## What happens to dependents when a task moves (auto-shifting)

- You set auto-shifting per project, under the project drop-down's "Manage dependencies" or under Timeline Options, "Project dependency settings". There are three modes. [AS] [TLD]
  - **Maintain buffer (lag shifting)**: keeps the gap between dependent tasks. It has two sub-options: "all dependent tasks", where the whole chain moves including the precedent, and "downstream dependent tasks", where the precedent stays put and only downstream tasks shift. [AS]
  - **Consume buffer (slack shifting)**: uses up the gap, and other tasks move only when a move causes an overlap. If you move a precedent's due date into an overlap, the dependent moves. If you move a dependent earlier into an overlap, the precedent moves earlier too. [AS]
  - **None (ignore)**: dates change without any regard to dependencies, and "Blocked tasks can still be slated to be completed before tasks that they are dependent on." [AS]
- Defaults: "None is the default setting for dependency date shifting. Only new projects with a Gantt tab will be set to Consume buffer." [AS]
- Auto-shifting needs four things: a dependency link; due dates on both tasks ("This also works when a start date and a due date are set"); a mode of maintain or consume; and incomplete tasks ("Auto-shifting dates will not impact completed tasks"). Consume buffer also needs the change to cause an overlap. [AS]
- "Any change to the start date as a result of the auto-shifting dependency dates feature also changes the due date of that same task (and vice-versa)." In other words, a shift keeps the task's duration. [AS]
- The dependency type decides which dates Asana compares when it shifts tasks. See the types above. [DT]
- Outside Timeline and Gantt, changing the dates of a task with dependencies opens a modal that previews the resulting date changes. You can adjust them before you confirm. The help center says nothing about a modal in Timeline or Gantt. [AS]
- Weekends: "The auto-shifting dependency dates feature automatically skips weekends. You can also edit this from the Project settings in the Customize menu." [AS] A project **work schedule** (Customize, then Project settings, then "Choose work hours": timezone, work days, hours) is used "to automatically avoid scheduling tasks on weekends when shifting the due dates of dependent tasks". It also affects timer custom fields. [TLD]

## Gantt auto-scheduling (related)

- Gantt gives new tasks consecutive one-day date ranges by default. At half-year or year zoom, the default duration is 5 days. This is on by default and you can turn it off. [GV]
- "If auto-scheduling is on, your first task created will have a start date of the project start date. If there is no project start date, the first task's start date will be set to today." [GV]
- Each project has one baseline, a snapshot of dates you can compare against the current plan. A new snapshot overwrites the old one. [GV]

## Milestones

- A milestone is a task. You create a task, or open an existing one, and choose "Mark as milestone". [TLG] [TT]
- "Milestones will appear as diamond-shaped icons." [TT] [TLG]
- In the API, `resource_subtype` takes `default_task`, `milestone`, `approval` or `custom`. "The resource_subtype `milestone` represent a single moment in time. This means tasks with this subtype cannot have a start_date." [API]
- The project Overview tab shows the project's milestones and lets you add new ones. [PS]
- The API project schema has read-only counts: `num_milestones`, `num_incomplete_milestones` and `num_completed_milestones`. [API]

## Project start and due dates

- The project Overview tab lets you "View or change the project due date, or date range". [PS]
- Gantt auto-scheduling uses the project start date when one exists. [GV]
- In the API, a project has `start_on` and `due_on`. `due_date` is deprecated in favor of `due_on`. The spec says: "`due_on` or `due_at` must be present in the request when setting or unsetting the `start_on` parameter. Additionally, `start_on` and `due_on` cannot be the same date." [API]
- When you duplicate a project through the API, `schedule_dates` (`should_skip_weekends` plus either `start_on` or `due_on`) shifts the copied task dates by an offset. [API]

## What the API exposes

| Concept | API surface | Source |
| --- | --- | --- |
| Task dates | `start_on`, `start_at`, `due_on`, `due_at` on task | [API] |
| Milestone | `resource_subtype: milestone` (no start date) | [API] |
| Dependency links on a task | `dependencies` and `dependents`, opt-in arrays of `{gid}` only (read-only) | [API] |
| Dependency type | `dependency_type` (`finish_to_start`, `finish_to_finish`, `start_to_start`, `start_to_finish`). Returned on each item from `GET /tasks/{gid}/dependencies` and `GET /tasks/{gid}/dependents`, whose items are `TaskDependencyCompact` | [API] |
| Add dependencies | `POST /tasks/{gid}/addDependencies` and `addDependents`, with optional `dependency_type` for new links (default `finish_to_start`). "Existing dependencies keep their type, even when a different type is supplied." | [API] [API-DEP] |
| Dependency limit | 30 dependents and dependencies combined per task | [API-DEP] |
| Project dates | `start_on`, `due_on` (`due_date` deprecated) | [API] |
| Default project view | `default_view` enum includes `timeline` | [API] |

The spec has no fields for these settings. A search of the spec for "buffer", "lag", "work_schedule", "critical", "baseline" and "weekend" matched only the `should_skip_weekends` duplication option.

- The project dependency-shifting mode (maintain, consume or none, and the all-tasks or downstream-only sub-option).
- The project work schedule.
- Critical path.
- Gantt baseline.
- Gantt auto-schedule.
- A dependency lag value.

[API]

## Where the sources are silent

- Whether Asana prevents circular dependencies when you create them. The help center only mentions that they break critical path highlighting. [CP]
- Whether dependency lag can be set explicitly as a number. The help center describes lag only as a preserved gap, under Maintain buffer, and the API has no lag field.
- How sections render on the Timeline beyond "a new level of categorization", for example as lanes or headers, or whether bars can be dragged between sections.
- Whether, or how, a project's own start and due dates show on the Timeline.
- Whether a milestone shows on the Timeline when it has no due date.
- The exact rule for the red conflict line under each of the four dependency types. The help center gives only the FS-style example.
- How a shifted task lands with respect to weekends: whether its duration stretches or the whole task moves. The help center says only that weekends are skipped.
- The "Subtasks on timeline" section and the note saying subtasks need manual project membership both appear in [TL]. The article does not say whether expanding a parent shows subtasks that are not in the project.
- Whether dependencies across projects take part in auto-shifting. [DEP] mentions extra-project dependencies only for list-view visibility.
