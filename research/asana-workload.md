# How Asana's Workload measures effort and capacity

Research for issue #172 (child of map #170). Facts only, taken from Asana's own help center, product pages, product blog and developer docs. Retrieved 2026-12-18. The help center articles cited show "Last updated November 18, 2026".

## Sources

- [H1] Help center, "Workload" (How to use workload to manage team capacity): https://help.asana.com/s/article/portfolio-workload-and-universal-workload?language=en_US
- [H2] Help center, "Reporting with workload": https://help.asana.com/s/article/reporting-with-workload?language=en_US
- [H3] Help center, "Capacity planning": https://help.asana.com/s/article/capacity-planning?language=en_US
- [H4] Help center, "Workload compare mode": https://help.asana.com/s/article/workload-compare-mode
- [H5] Help center, "Resource planning": https://help.asana.com/s/article/resource-planning?language=en_US
- [P1] Product page, "Workload": https://asana.com/features/resource-management/workload.md
- [B1] Asana blog, "Introducing Workload" (June 3, 2019): https://asana.com/inside-asana/new-workload-resource-management
- [B2] Asana blog, "Now available: Workload with effort and capacity" (July 31, 2019): https://asana.com/inside-asana/workload-effort
- [D1] Developer docs, Allocations: https://developers.asana.com/reference/allocations

The blog posts are from 2019 and describe the launch; where they and the current help center differ, the help center is the current word.

## Two separate features

- **Workload** works on tasks: who is assigned which dated tasks, and how heavy they are. [H1]
- **Capacity plans** work on project allocations: a person is staffed on a whole project for a date range, with no tasks needed. [H3]
- "Capacity plans and workload are not connected at the moment. A colleague may be allocated to a project in a capacity plan, yet have no tasks assigned to them yet, or vice versa." [H3]
- The only bridge is Workload compare mode, which overlays capacity plan figures on a workload view (Enterprise tiers). [H4]

## Where Workload lives and plan tiers

- Project workload: a Workload tab added to a project. Portfolio workload: the Workload tab of a portfolio. Both on Advanced, Enterprise, Enterprise+ and legacy Business and Legacy Enterprise. [H1]
- Universal workload: created under Resourcing, covers the whole workspace. Enterprise, Enterprise+ and Legacy Enterprise only. [H1] [H2]
- Portfolio workload is "Work focused" (the work inside one portfolio); universal workload is "User focused" (a person's work across all projects, including subtasks). [H2]
- Capacity planning: Enterprise, Enterprise+ and Legacy Enterprise only. [H3]

## What it counts

- Workload can be viewed "based on task count or effort". [H1]
- Effort types offered in the workload effort menu: hours, points, or percent. [H1] The product page says "task count, hours, or points", or a custom field with another value. [P1]
- Effort is a number custom field on tasks. The 2019 launch: effort is "any numerical custom field in Asana", picked from the organization's field library or created and added to all projects in the portfolio. [B2]
- Compare mode lists further effort types: Percentage, Estimated time, Estimated cost, Actual time, Actual cost (these come from time tracking). [H4]
- The original 2019 launch counted tasks only; hours or points effort was "coming soon". [B1]

## Which tasks are included

- Universal workload: "Tasks and subtasks must be assigned, have a due date, and belong to a project to be accounted for in the capacity trendline." [H1]
- Portfolio workload: the user list is "anyone who has work assigned to them in the projects in the portfolio". [H1] Portfolio workload also surfaces unassigned tasks. [H5]
- Subtasks: universal workload includes them; the product page says subtasks do not show in Workload by default, and the portfolio filter can show or hide them. [H1] [H2] [P1]
- Filters (portfolio): hide specific projects, show or hide subtasks, completed or incomplete tasks, and tasks, milestones or approvals. [H1]
- Filters (universal): completion status; include tasks from a project, portfolio, team, the whole organization, or owned by a person; task type (tasks, milestones, approvals); subtasks on or off; people (by name, role, custom fields); hide projects (a task multi-homed elsewhere still shows); exclude from a project, team or portfolio (excluded even if multi-homed). [H1]
- A viewer only sees tasks they have permission to see. [H1]

## How multi-day tasks are spread

- Hours or points "are divided evenly over any days they are spread over. If a task takes more than one day to complete, effort will be split evenly over weekdays." [H1]
- Weekends: "Workload doesn't spread effort during weekends unless it needs to." A 10 hour task from Monday to Sunday is 2 hours per weekday; a 10 hour task from Saturday to Sunday is 5 hours per day. A task from Friday to Monday is 5 hours Friday and 5 hours Monday. [H1]
- Percent effort is a share of the person's time applied across every day of the task: "If you plan to work on a task for 50% of your time in a week, that task will take up 50% of your time throughout the entire week." [H1]
- Start dates are how a task spans several days: "Use start dates to account for tasks that take more than one day to complete." [H1] Best practice: use a date range if work is spread out, otherwise a single due date. [H2]

## How capacity is set

- "You also can set capacity for each team member to quickly see when someone has too much work." [H1]
- Capacity is a per-person maximum per week: "Define the maximum workload your team can handle each week." [P1] The 2019 launch: choose the effort field, pick "Set capacity", and enter "a weekly maximum" for each team member. [B2]
- Best practice: "Define maximum capacity for individuals within a portfolio or across the entire organization." [H2]
- The view zooms to Days, Weeks, Months, Quarters, Half-Years or Years. [H1] [P1]
- In capacity plans (the separate feature), capacity is measured as Percent allocation, Estimated hours, or a People or Project count; capacity can be the same for everyone or set per person, and for estimated hours it is a weekly capacity. [H3]

## What over capacity looks like

- Workload: the person's capacity bar turns red. [P1] The 2019 launch: when work exceeds capacity in a week, "a red line" appears. [B2] [B1 calls it the capacity trendline]
- Hover shows a person's task count on a day, a day column's total across people, and a person's total task count or effort over time. [H1]
- Remedy is manual: drag a task to another date or another person; reassigning locks the schedule, then it can be dragged to reschedule. Tasks can be created directly in a workload cell. [H1]
- Capacity plans: when a person is over capacity in a period, "the capacity is displayed in red". [H3]
- Compare mode shows planned capacity as a dotted line and remaining capacity per day (example "1.6h" remaining), with a per-cell breakdown of estimated time, planned time, daily total and remaining capacity. [H4]
- Time off: a colleague's next out-of-office period shows as a shaded area. Tasks can still be assigned then; a conflict is shown as a small warning sign with an explanation. Users set out of office in their profile settings. [H1]

## API

- No public endpoint for Workload views or for per-person workload capacity was found. [D1]
- The Allocations API covers capacity plan allocations: start_date, end_date, assignee (user or placeholder), parent (a project), and effort with type `hours` or `percent` and a value. Enterprise and above. [D1] [H3]

## Where the sources are silent

- A default capacity value, or whether any capacity exists before someone sets it.
- Whether capacity can be set against plain task count, or only against an effort field (the 2019 flow sets it on the effort field). [B2]
- Any capacity period other than a week, and how a weekly maximum is shown in the day, month or year zoom.
- Whether time off lowers a person's capacity; the docs only describe the shaded area and a conflict warning.
- How a task with only a due date and no start date is placed beyond counting on that date, and how task count (rather than effort) treats a multi-day task.
- Whether the weekend rule follows workspace or personal working days.
- Any alert, notification or block when someone goes over capacity; only the visual red indicator is documented.
