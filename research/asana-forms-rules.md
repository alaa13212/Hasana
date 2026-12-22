# How Asana's forms and rules behave

Research for ticket 352. Read on 22 December 2026. Asana renamed rules to "automations" in October 2026 ([release notes][rel]); this file says "rule".

How sure each source is:

- **Help Center, developer docs, OpenAPI spec**: official. Used for every claim unless marked.
- **(staff post)**: written by Asana staff on Asana's forum.
- **(form page code)**: read in the script that Asana's public form page serves to every visitor ([example form][formpage], [script][formjs]). It is Asana's own code, but not documentation. A name in it shows that Asana's code knows the thing. It does not prove that the thing is switched on for customers. The script address will change with Asana's next build.
- **(user post)**: a forum member, not Asana. Weak, and only used where nothing better exists.

## 1. Forms

### What a form is

- A form belongs to a project. Each submission makes a new task in that project ([forms]).
- At most 20 forms in a project. More than one form needs the Advanced plan or higher ([forms]).
- A new form starts with two questions, name and email. Both can be deleted. Without the email question the submitter gets no confirmation email ([forms]).

### Question kinds

The Help Center has no full list. It names these across pages:

- single-select, multi-select, attachment (one or many files), headings, name, email ([forms])
- date, as a single day or a range ([mapping])
- text, numbers, dates, drop-down lists, uploads ([forms feature page][formsfeat])

The form page code has exactly these field types (form page code): `short_form_text`, `long_form_text`, `number`, `dropdown`, `multi_select`, `date` (with an "is range" flag), `attachment` (with an "allow many" flag), `reference`, `submitter_name`, `submitter_email`, and `heading`, which takes no answer. There is no people type and no yes/no type.

### Required and branching

- Required is a switch per question ([forms], [mapping]).
- In the form page code the stored default is "not required", and headings carry no answer (form page code).
- Branching hangs follow-up questions on an answer to a single-select or multi-select question. Up to five levels deep. Advanced plan or higher ([forms]).
- Branching belongs to an answer option. There are no combined conditions such as "A and B" in the documentation ([forms]).

### Mapping answers to task fields

- A question can be connected to a custom field of the project. A new custom field can be made from the form builder ([mapping]).
- The field must be open to guests with at least "User" access. A field limited to organization members is not offered ([mapping]).
- A date question fills the due date. A range fills start and due date ([mapping]).
- One setting chooses which field makes the task title ([forms]). In code this is a list of questions, plus a separate switch to generate the title (form page code).
- Attachments land on the task ([forms]).
- "Copy all answers to the task description" is a setting ([forms]). Its stored default is on (form page code).

### Default assignee and section

- A form can set a default assignee for every submission. Advanced plan or higher ([forms]).
- A form can choose a section. Without a choice, tasks go to the first section of the project. If the chosen section is deleted, the form falls back to the first section ([forms]).
- If a rule also moves form submissions, the rule wins over the form's section ([forms]).

### Who may submit

- Three access levels per form: Anyone can access, Organization only, Deactivated. Forms are "private to your organization by default" ([sharing]).
- Anyone with the link: no sign-in ([access]).
- Organization only: the person must prove identity first. With company sign-in (Google or SAML), a person with no Asana account can use it and is not billed. With password sign-in they must log in or sign up ([access]).
- A super admin can force all forms, new and old, to organization only. Enterprise+ and Legacy Enterprise only ([access]).
- Forms can be embedded in websites. A public page needs "Anyone can access". Enterprise super admins can turn embedding off ([sharing]).
- Adding and editing forms needs Editor or Project admin on the project ([project access][projaccess]).
- **Asana's pages disagree** on submitting from inside the project: the forms page says commenters and viewers can submit ([forms]), the project access table says they cannot ([project access][projaccess]).

### What the submitter sees afterwards

- A confirmation message on the page. The text can be changed on Advanced or higher. A button for another submission is optional ([forms], [sharing]).
- Default text: "Your submission has been received" (form page code).
- A confirmation email with a copy of the answers, only if the form has an email question and it was filled in ([sharing]).
- "Add form submitter as collaborator" is a switch and works for people in the organization ([forms]). Someone without an Asana account is not added ([request tracking][reqtrack]).
- Two-way email: with Organization only access, two separate switches let the submitter reply by email and let the team send chosen comments by email. Only comments sent with the "Send response to submitter" box go out. When on, the submitter email is a verified address and the email question cannot be edited ([request tracking][reqtrack]).
- A closed form shows "This form isn't accepting submissions" (form page code).

### Spam protection

- The Help Center does not describe any captcha, rate limit or spam filter for forms. It documents only a "Report abuse" link that goes to Asana's security team ([forms]).
- In August 2021 staff said a captcha was not possible ([staff post][captcha]). That answer looks out of date.
- Today the form page loads Google reCAPTCHA Enterprise and sends its token with the submission when the form's `recaptcha_enabled` flag is on. If the captcha cannot load, the page still submits, without a token. There is also a "Too many requests" page (form page code). Which forms have the flag, and what the server does with the score, is not public.

## 2. Rules

### Triggers

The Help Center gives examples, not a full list: task complete, due date set, added to project, overdue, task moved, custom field changed, attachment added, member added ([triggers]). Other official pages add: collaborator added, task name, description and text field changed, scheduled ([release notes][rel], [staff post][textfields]), form submission ([rules feature page][rulesfeat]) and web request received ([incoming web requests][iwr]).

The fullest list is the set of trigger names in Asana's code (form page code):

- **Task arrives or moves**: added to project, added via a form, section set, subtask added, parent added
- **Task changes**: assigned, completed, completion changed, type changed, custom status set, approval status set, name, description, due date, start date changed
- **People and content**: collaborator added, comment added, attachment added, liked
- **Dependencies**: dependency added, blocking task completed, all preceding tasks completed
- **Custom fields**: date, number, text, single-select, multi-select, people, reference (changed, set or cleared)
- **Time**: relative to due date, start date or a custom date; scheduled
- **Project and portfolio**: item added or removed, status added, owner or due date changed, archived, budget alert
- **Other**: manual button, web request, another app

How they work:

- Up to 20 triggers in one rule; the same trigger may be used more than once ([rules]). Code has both an "any" and an "all" combination (form page code).
- Overdue fires at the moment a task becomes overdue, only for incomplete tasks, and never for tasks that were already overdue when the rule was made ([triggers]).
- Day and week settings ignore the time of day and run between 00:00 and 01:00. Minute and hour settings respect due times ([triggers]).
- "Due date approaching" and "overdue" cannot be used on subtasks ([rules]).
- A rule reaches only the first level of subtasks ([rules]). Running on subtasks is a setting ([rules]).
- A task in several projects: Asana checks every project the task is in for rules to run ([permissions]).

### Conditions

- Conditions sit in paths. All conditions in a path must be true. More paths can be added, each with its own actions. An else path runs when no other path matches ([conditions]).
- Text conditions: contains, does not contain, starts with, ends with, equals, not equals, is empty, is not empty. A text field can also be compared with another text field ([staff post][textfields]).
- Condition names in code cover: section, completion, approval status, type, status, assignee or owner, creator, due and start date, each custom field kind, has attachment, has comment, in project, made by a form, made by email, preceding tasks done, related tasks (form page code).
- Conditions and branching need Starter or higher (not Legacy Premium) ([conditions]).

### Actions

- The Help Center gives examples: move task, change a field, set assignee, create task, create record, add comment ([actions]). Round-robin assignment came in September 2026 ([release notes][rel]).
- Action names in code (form page code):
  - **Task**: assign, assign in turn, unassign, complete, uncomplete, set title, description, type, custom status, set or clear dates, make approval
  - **Place**: move to section, add to project, move to project, remove from project
  - **Create**: task, subtasks from a template, dependency, record, turn a task into a project
  - **People**: add or remove collaborators, add or remove members, add comment
  - **Custom fields**: set or clear each kind; add to multi-select and people
  - **Project and portfolio**: set owner, complete, archive, add to or remove from portfolio, draft a status, status reminder
  - **Outside**: another app, web request, custom script, AI
- Up to 20 actions in a rule. The same action cannot be added twice ([rules]).
- Actions can use values of the triggering task: task, creator, assignee, the person who triggered the rule, dates, custom fields, project, section ([variables]).
- Dates can be set as days, weeks, months or work days before or after the trigger date, start, due, creation or a custom date ([dates]).
- The trigger and the action can each point at a different project or portfolio, and at the project itself or the tasks inside it. An action can hit all tasks that match filters. A rule that matches more than 150 tasks does not run ([scope]).

### Who may make them

- Anyone who can edit the project's workflow: Editors and Project admins, not commenters or viewers ([project access][projaccess]). They can edit, pause and delete each other's rules, and the maker cannot stop them ([permissions]).
- Enterprise plans can limit this to project admins ([permissions]). Enterprise+ can limit who creates rules by role ([release notes][rel]).
- Guests cannot make or own rules, but can trigger them. Anyone can trigger a rule, even in a project they cannot see ([permissions]).
- A rule with an outside app in it can be edited only by its owner ([permissions]).

### Whom a rule acts as

- Every rule has one owner, normally its maker ([permission change FAQ][permfaq]).
- **Since autumn 2026 a rule runs with the owner's access at the moment it runs** ([release notes][rel], [scope], [staff post][permpost]). The staff post of 30 September 2026 says bundle rules, AI Studio rules and My Tasks rules are not part of the change.
- The permissions page still says the older thing: a rule keeps its access after the owner loses it ([permissions]). Treat the newer pages as current.
- If the owner lacks access, the rule may fail, do only part of its work, or pause ([permission change FAQ][permfaq]).
- Any person who can edit the workflow can press "Become owner"; the old owner is told by email and inbox ([permissions]).
- When the owner is removed from the organization, ownership passes to a project admin, then the project owner or an editor (the page's wording is muddled), but not for rules with outside apps ([permissions]). A paused license does not stop the owner's rules ([paused license][paused]).
- Copying a project makes the copier the owner of the copied rules. They are switched off if that person lacks the needed access ([permissions]).

### Scheduled triggers

- Daily, weekly, monthly or custom repeat ([release notes][rel]). First version, January 2026: only create a task or draft a status ([staff post][sched1]).
- Since May 2026 a scheduled rule can act on tasks that already exist. It needs a "scope" that says which tasks, for example incomplete, in a section, or not changed for some days. It works in My Tasks. Portfolios were not covered then ([staff post][sched2]).
- Limits: it can look through 1,000 tasks and act on 150 ([staff post][sched2]).

### Loop prevention

- One rule may set off another. A per-rule setting decides whether a rule can be triggered by other rules ([rules]). It was launched on by default for new rules and off for rules that existed then ([staff post][chain], 2021).
- No official page describes what stops an endless loop. No depth or count is given.
- A forum leader calls two mirrored rules "definitely safe" but does not say why ([user post][loop]).
- A nearby safety net exists only for AI rules: each has a credit limit over 60 minutes. Extra runs wait in a queue, and expire after 24 hours if nobody acts ([AI rate limits][airate]). Code also has a "system rate limited" history entry and a "was throttled" mark on runs (form page code), with no public explanation.

### Limits

| What | Limit | Source |
| --- | --- | --- |
| Rules in a project | 50, any plan | [rules] |
| Triggers in a rule | 20 | [rules] |
| Actions in a rule | 20 | [rules] |
| Subtask depth | first level only | [rules] |
| Tasks one run may act on | 150 | [scope] |
| Tasks a scheduled rule may scan | 1,000 | [staff post][sched2] |
| Web request trigger | 5 jobs at once; 256 KB, 100 keys, 10 levels | [iwr] |

### Run history and errors

- Each rule has an Activity tab, newest first: status (worked or failed), task, start time, actions, AI credits. Opening a run shows who triggered it, start and end, and each step ([history]).
- Rule actions also appear in the task's activity ([rules feature page][rulesfeat]).
- A broken rule, such as one whose section was deleted, emails its owner the first time it fails to fire. No more emails until it was fixed, ran once, and broke again. Everyone who can read the rule sees its broken state ([rules]).
- Bad values can fail with no alert, for example a start date after the due date, or text into a number field ([variables]).
- Editing a rule never applies to past events ([rules]).

## 3. What the API exposes

Checked in the [OpenAPI spec][spec] and the [docs index][llms].

**Forms: nothing to read.**

- No endpoint lists, reads, makes or submits a project form. "Modal forms" in the docs are screens of third-party apps, not project forms ([docs index][llms]).
- Copying a project can carry its forms along: `include` accepts `forms` ([duplicate a project][dup]). That copies inside Asana. It does not reveal the form.
- The audit log reports a few form settings changing ([audit log events][audit]). It does not report the form's content.
- What an import can read is the result: the tasks, their field values, attachments and, if copying was on, the answers in the description. The spec has no field that marks a task as made by a form.

**Rules: nothing to read, one thing to run.**

- The only rule endpoint is `POST /rule_triggers/{id}/run`. It starts a rule that already has a "web request received" trigger, and needs a task in that project ([trigger a rule][trig], [incoming web requests][iwr]).
- The spec says it outright, in the AI usage section: "The Rules API is not yet public" and "no public Automations API" ([spec]).
- AI Studio runs can be listed, with rule id, name, owner, the user it ran as, and its project or portfolio. This needs a service account and an AI Studio license, and shows only AI rules ([AI Studio runs][airuns]).
- The audit log records `rule_owner_changed` and `rule_permissions_source_changed`, and can name the rule that caused an event ([audit log events][audit], [spec]).
- Copying a project by API always copies its rules, keeps each one's on or off state, and makes the caller the owner ([duplicate a project][dup]).

**For the import:** form and rule definitions cannot be brought over through the API. People have to rebuild them. The import can bring only the tasks they produced.

**Exports.** The organization export is described as "the complete data of an organization" in JSON, for Enterprise+ service accounts only ([organization exports][orgexp]). The page does not say whether forms or rules are inside. Nobody should rely on it without looking in a real file.

## 4. Where the sources are silent

- Full official list of question kinds, triggers, conditions and actions. The lists above come from code names.
- Highest number of questions in a form.
- Which forms get a captcha, how submissions are limited, and what happens to suspected spam.
- What happens to an answer in a branch that was closed again before sending.
- Whether a question connected to a required custom field must itself be required.
- Who is shown as the creator of a task from an anonymous submission, in the app or in the API.
- How a rule loop is stopped, and any depth limit.
- If several paths match, whether all run or only the first.
- Whose name appears in the task's activity for a rule's change: the owner or the person who triggered it.
- The time zone of scheduled and date rules.
- How long run history is kept, and whether a failed run is tried again.
- Whether a rule stops at the first failed action or goes on with the rest.
- Whether organization exports contain forms or rules.

[forms]: https://help.asana.com/s/article/forms?language=en_US
[mapping]: https://help.asana.com/s/article/field-mapping-in-forms?language=en_US
[sharing]: https://help.asana.com/s/article/sharing-a-form?language=en_US
[access]: https://help.asana.com/s/article/forms-access-permissions?language=en_US
[reqtrack]: https://help.asana.com/s/article/request-tracking?language=en_US
[projaccess]: https://help.asana.com/s/article/individual-project-access?language=en_US
[formsfeat]: https://asana.com/features/workflow-automation/forms
[rulesfeat]: https://asana.com/features/workflow-automation/rules
[formpage]: https://form.asana.com/?hash=c439d6062b165442b3d40383ab2f95cac08176b5b8ced11cf47817743a704728&id=1137609721785458
[formjs]: https://form.asana.com/js/ot3d_Q3w584HLacI8WEByQ==.js
[captcha]: https://forum.asana.com/t/need-to-add-recaptcha-or-similar-function-to-form-links/133750
[rules]: https://help.asana.com/s/article/rules?language=en_US
[triggers]: https://help.asana.com/s/article/rule-triggers?language=en_US
[actions]: https://help.asana.com/s/article/rule-actions?language=en_US
[conditions]: https://help.asana.com/s/article/conditions-and-branching-in-rules?language=en_US
[history]: https://help.asana.com/s/article/rule-history?language=en_US
[permissions]: https://help.asana.com/s/article/rule-permissions?language=en_US
[variables]: https://help.asana.com/s/article/variables-in-rules?language=en_US
[scope]: https://help.asana.com/s/article/automation-scope?language=en_US
[dates]: https://help.asana.com/s/article/setting-dates-in-rules?language=en_US
[permfaq]: https://help.asana.com/s/article/automation-permission-update-faq?language=en_US
[paused]: https://help.asana.com/s/article/pause-a-member-s-license?language=en_US
[airate]: https://help.asana.com/s/article/ai-studio-rate-limiting?language=en_US
[rel]: https://help.asana.com/s/article/release-notes?language=en_US
[permpost]: https://forum.asana.com/t/automation-rules-now-use-their-owner-s-current-permissions/1157103
[textfields]: https://forum.asana.com/t/introducing-text-field-triggers-and-conditions/1127080
[sched1]: https://forum.asana.com/t/introducing-scheduled-triggers-automate-your-workflows-with-time-based-rules/1113456
[sched2]: https://forum.asana.com/t/scheduled-triggers-v2-now-run-scheduled-rules-on-the-tasks-already-in-your-project/1141375
[chain]: https://forum.asana.com/t/new-automation-rule-chaining/133517
[loop]: https://forum.asana.com/t/is-it-safe-to-create-two-rules-that-might-loop-each-other/447527
[iwr]: https://developers.asana.com/docs/incoming-web-requests
[trig]: https://developers.asana.com/reference/triggerrule
[dup]: https://developers.asana.com/reference/duplicateproject
[audit]: https://developers.asana.com/docs/audit-log-events
[airuns]: https://developers.asana.com/reference/getaistudioruns
[orgexp]: https://developers.asana.com/reference/organization-exports
[spec]: https://raw.githubusercontent.com/Asana/openapi/master/defs/asana_oas.yaml
[llms]: https://developers.asana.com/llms.txt
