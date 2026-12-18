# How Asana's recurring tasks behave

Research for issue #174 (child of map #170). Facts only, gathered 2026-12-18. Each claim cites its source. "Silent" marks questions no primary source answers.

## Sources

- **[H] Asana Help Center**, "Scheduling tasks using start dates, due dates, and times", section "Recurring tasks", last updated November 18, 2026: <https://help.asana.com/s/article/scheduling-tasks-using-start-dates-due-dates-and-times?language=en_US> (the page renders with JavaScript; plain HTTP fetches return only the shell).
- **[OAS] Asana's official OpenAPI spec**, `defs/asana_oas.yaml` in <https://github.com/Asana/openapi> (the spec behind <https://developers.asana.com/reference>), checked at commit `074afa4` dated 2026-12-17.
- **[F-*] Asana Community Forum** threads, cited one by one below. Lower trust than [H] and [OAS]; staff and role titles are given as the forum shows them.

## Recurrence rules offered

- Set from the task's Due date field: click Due date, select "Set to repeat", pick the days. Options are **weekly, monthly, yearly, periodical, or customized** [H].
- [H] gives these recipes: weekdays = Weekly with M T W T F checked; quarterly = Monthly every 3 months; twice a year = Monthly every 6 months. So Weekly takes a set of weekdays and Monthly takes an interval [H].
- Monthly can also repeat on a chosen weekday of the month (for example "the second Tuesday"). Asana's Community Manager announced this in July 2023 [F-weekday].
- "Periodically" counts from the completion date [H]. A forum user reports it is capped at 30 days after completion [F-completion]. [H] does not mention a cap.
- A daily option: [H] does not list "daily" among the five options. Silent on whether Custom covers it. The forum feature request below names "daily" as a pattern its author wants through the API [F-api-2026], which is no confirmation either way.
- Recurrence requires a due date: "removing the entire due date from the task will stop the task from recurring" [H]. Repeating with no due date is not offered. A forum thread asking for it was pointed to rules instead [F-nodue].
- Silent: an end date or a fixed number of occurrences, hourly recurrence, recurrence on start dates or due times, and time zones.

## When the next copy appears

- **On completion only, one copy at a time.** "it will only appear on your calendar the next time the task is due, not every single time the recurring task is due in the future. Once you mark a recurring task completed, it will duplicate itself for the next time the recurring task is set to be due" [H].
- So the completed task stays completed, and a **new task** (a duplicate) holds the next occurrence [H]. A forum ambassador repeated this when asked whether it is "a new task technically or just keep the same task open" [F-weekday].
- Nothing is generated on a schedule while the current task stays open. Silent on what happens when the task is marked incomplete again, or completed twice.

## How the next due date is computed

- Fixed patterns (weekly, monthly, yearly, custom): "The interval you've set for your task's recurrence will determine the new due date" [H]. A forum user reports that the next date counts from the **previous due date, not the completion date**, so a late completion does not shift the schedule [F-completion].
- Periodic: "Due dates for periodically recurring tasks are determined by the date the task was last completed" [H].
- Silent: how start dates and due times move on the copy, and what happens to a month-end date in shorter months. A forum thread shows an API-created monthly rule landing on the last day of the month until the `date` key was used [F-api-monthly].

## What is copied

- "All fields (except task comments) are copied over when a recurring task copies itself, including subtasks" [H].
- So the copy gets fields and subtasks; comments are not copied [H]. [H] does not list assignee, followers, project memberships, tags, attachments, dependencies or custom fields one by one. Silent on each of those beyond "all fields".
- Subtasks on the copy keep the dates of the old subtasks (forum user, 2017) [F-subtasks]. That claim is old and not from staff.
- **Warning in [H]:** "If you set a parent task to repeat, do not set any of its subtasks to repeat as well. Doing so will result in the recurring subtask duplicating exponentially."
- Subtasks can be set to repeat; [H] implies this through that warning. A forum user describes repeating subtasks under a non-repeating parent [F-subtasks].

## Stopping a recurrence

- Click "remove repeat", or remove the whole due date [H].

## What the Asana API exposes

- **Official docs: nothing.** The OpenAPI spec mentions no `recurrence` field, parameter or schema, and no "repeat" outside unrelated search paging text [OAS]. The task schema has no recurrence property.
- The documented "Duplicate a task" endpoint (`POST /tasks/{task_gid}/duplicate`) copies a chosen list of fields: `assignee, attachments, dates, dependencies, followers, notes, parent, projects, subtasks, tags` [OAS]. Recurrence is not one of them. Silent on whether a duplicate keeps recurrence.
- **Historic staff position:** a Developer Relations lead (2017): "task repeat is not available via the API". The then API Product Lead (2019): "we do not have any plans to expose information about task recurrence in the API" [F-api-rule].
- **Undocumented field found later:** in October 2024 a user showed that `POST /tasks` accepts a `recurrence` object. A Forum Leader confirmed it works, and that `opt_fields=recurrence` reads it back, calling it "undocumented" [F-api-due]. Shape seen in the forum:

  ```json
  "recurrence": { "type": "weekly", "data": { "days_of_week": [1], "frequency": 2 } }
  "recurrence": { "type": "monthly", "data": { "date": 1, "frequency": 1 } }
  ```

  The weekly example is said to mean "every 2 weeks on Monday" [F-api-due]. For monthly, `days_of_month: [5]` produced copies on the month's last day, and `date` worked in a brief test; the poster wrote "Recurrence still isn't documented so can't confirm 100%" [F-api-monthly].
- As of March 2026 it is still undocumented: a Forum Leader called it a "for some unknown reason recurrence handling is not documented" issue and said he would ask Asana to document it [F-api-2026]. The Asana MCP server's `update_task` tool does not pass the field through (user report, same thread).
- No source lists the full set of `type` values or `data` keys (for example for yearly, periodic or custom rules). Silent.
- No documented field tells whether a task is one copy in a recurring series, or links copies together [F-identify] [OAS].

## Forum threads cited

- [F-weekday] "Set tasks to repeat on a certain day of the month", Community Manager announcement, 2023-07-05: <https://forum.asana.com/t/set-tasks-to-repeat-on-a-certain-day-of-the-month/463946>
- [F-completion] "Recurring tasks to recur from completion date rather than due date", 2022: <https://forum.asana.com/t/recurring-tasks-to-recur-from-completion-date-rather-than-due-date/222068>
- [F-nodue] "Setting tasks to repeat with no due date", 2023: <https://forum.asana.com/t/setting-tasks-to-repeat-with-no-due-date-and-using-periodically-for-repeat-tasks/492888>
- [F-subtasks] "Duplicate subtasks after completing parent task", 2017: <https://forum.asana.com/t/duplicate-subtasks-after-completing-parent-task/2367>
- [F-api-rule] "How do I get the repeat rule of a task from the API", 2017 to 2024: <https://forum.asana.com/t/how-do-i-get-the-repeat-rule-of-a-task-from-the-api/5524>
- [F-api-due] "Recurring due dates via API?", 2021 to 2024: <https://forum.asana.com/t/recurring-due-dates-via-api/122145>
- [F-api-monthly] "recurent tasks via API - monthly", 2025: <https://forum.asana.com/t/recurent-tasks-via-api-monthly/1046032>
- [F-api-2026] "Add Recurring Task Support to the Asana API", 2026-03: <https://forum.asana.com/t/add-recurring-task-support-to-the-asana-api/1130930>
- [F-identify] "identifying recurring/repeating tasks", 2021 to 2024: <https://forum.asana.com/t/identifying-recurring-repeating-tasks/118120>
