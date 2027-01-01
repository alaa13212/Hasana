using System.ComponentModel;
using Hasana.Application.Attachments;
using Hasana.Application.Workload;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that only read, each as the agent's person may read.</summary>
public interface IAgentReadTools
{
    [AgentTool("get_task", "Get a task", Access = AgentAccess.ReadOnly)]
    [Description("A task with its description and comments as Markdown, its subtasks by section, 50 of each at a time: comments has the newest 50, the newest first, and subtasks the first 50 in order, under every section of the task, each section with its own total; both have the total and a nextCursor when there are more, to send as commentsCursor or subtasksCursor for the next page. It also has its tags, custom fields, attachments, review deliverables, each with the heading that tells it from the others when it has no name, the Author's note to the reviewers of the current round and the verdicts of every round, and Decision requests as their last round stands (a verdict's comment and a request's context and answer are Markdown; canAnswer says that one waits for the person you act for; isRejectOffered and isDeclineOffered are false where the team left that answer out; give_verdict takes a deliverable's round and revision, answer_decision a request's version and the id of an option), its expectedDeliverables, what it is expected to hand over at the least, its due date and start date, its dependencies both ways with their type (blockingTasks are the tasks it waits on, blockedTasks those waiting on it), its Repeat, and its related tasks (open first, with how many of those you may read are completed). The task, its subtasks and its comments have likes: how many people like each, and their names. The task and its subtasks have appreciations: who gave one once it was done, thanking the assignee it had then, if any, each with the celebration they chose. A task you may not read is 'Private task' with whether it is still open. " +
                 "Each expected deliverable has its state (Missing, InReview, SentBack, Delivered or NotNeeded), note, the approver named on it, if any, approverNow, who would approve it now, null when an approver is named but cannot be worked out (asking its approval takes naming somebody else then, and also when it is the person you act for), and what the person you act for may do with it; missing names those needed and not delivered, those in review and sent back among them. " +
                 "Mentions are links such as [Huda](hasana:person/12), named as you may read them now; a private item reads as 'Private task' and the like. " +
                 AgentToolText.INLINE_FILES)]
    Task<AgentTask> GetTaskAsync([Description("The task's id.")] long taskId, CancellationToken cancellationToken,
        [Description("The nextCursor of comments, for older ones; none for the newest 50.")] string? commentsCursor = null,
        [Description("The nextCursor of subtasks, for the ones that follow; none for the first 50.")] string? subtasksCursor = null);

    [AgentTool("get_expected_options", "Get the options for expected deliverables", Access = AgentAccess.ReadOnly)]
    [Description("What the person you act for picks from for the expected deliverables of a task: the kinds, approvers and approverTeams that change_expected_deliverables takes, none where they may not change the list, and the reviewers and reviewerTeams that request_approval takes, none where they may not change the task. A reviewer who is the approver of an expected deliverable may be allowed for that one only.")]
    Task<AgentExpectedOptions> GetExpectedOptionsAsync([Description("The task's id.")] long taskId, CancellationToken cancellationToken);

    [AgentTool("get_project", "Get a project", Access = AgentAccess.ReadOnly)]
    [Description("A project with its team, visibility, sections in order, Project owner, a Delivery project's dates (start, Target finish, the first Target finish and whether it is late) and Overview text as Markdown; Mentions are links such as [Huda](hasana:person/12), named as you may read them now. " +
                 AgentToolText.INLINE_FILES +
                 "It has the latest Status update in full, with its frozen progress and its likes (how many, and the names), and the earlier ones by title; one with isImported came from Asana and has no progress, and no author when that was a Former Asana user. " +
                 "status says how the project is going now: null before the first Status update and while the project is open though latestStatusUpdate says Complete, for which statusGap says why: SinceReopening once it was reopened, NotCurrent when it never was, such as an imported one. " +
                 "A Backlog posts none and has backlogHealth instead: its open tasks, the oldest one's age in days, and how many it completed in the last windowDays days, subtasks not counted. " +
                 "portfolios names the portfolios listing the project that you may read, and goals the goals it is connected to that you may read, each with its status and how far it is; get_goal reads one.")]
    Task<AgentProject> GetProjectAsync([Description("The project's id.")] long projectId, CancellationToken cancellationToken,
        [Description("The id of an earlier Status update to read in full, as requestedStatusUpdate.")] long? statusUpdateId = null);

    [AgentTool("search", "Search", Access = AgentAccess.ReadOnly)]
    [Description("Finds tasks, projects, teams, people, Recorded decisions, goals and open Forms: each decision with its project and state (Withdrawn ones after the Standing ones that match as well), each goal, found by name and description, with its team (none for an Organisation goal), period, status and whether it is closed (get_goal reads one), and each Form, found by name, with its team. An operator, a filter or a scope finds tasks or projects only. The query is the words with typed operators such as assignee:me, assignee:none (none also stands for having no tag, team, section and so on), due:next-14d, due:last-7d or due:2027-01-01..2027-01-31 for a span of days, either end of which may be left out, is:late, is:outside for the requests people without an account sent through a Public form, or form: with the id of a form, for the tasks it made or was filled in on, refused with UnknownForm when there is none you may see (find:projects lists projects only, narrowed by kind:, team:, owner:, status:, start:, finish: and is:late), or the query string of a Hasana search link (q, filter, scope). " +
                 "Without a kind it shows the first few of each, with how many there are in all; with one it lists every match of that kind, 50 at a time, with a cursor for the next page. " +
                 "It does not read likes: a task it finds has likes null whether or not anyone likes it, so read them with list_tasks or get_task. The same goes for appreciations.")]
    Task<AgentSearchResults> SearchAsync(AgentSearchRequest search, CancellationToken cancellationToken);

    [AgentTool("list_tasks", "List tasks", Access = AgentAccess.ReadOnly)]
    [Description("Lists tasks by a search query as search takes it, or what the project's List shows: its top-level tasks by section in order, with the section, assignee, due date, start date and likes (how many, and the names) and appreciations (who gave one, and the celebration) of each, alone or for one of its sections. 50 at a time, with a cursor for the next page.")]
    Task<AgentPage<AgentTaskRow>> ListTasksAsync(AgentTaskListRequest list, CancellationToken cancellationToken);

    [AgentTool("list_my_tasks", "List my tasks", Access = AgentAccess.ReadOnly)]
    [Description("The tasks of the person you act for: those that are their move, those waiting on others and those they completed this week, as the part of each row. Each row also has its likes (how many, and the names), its appreciations (who gave one, and the celebration) and its section, the person's own My Tasks section it sits in or Recently assigned; no tool moves a task between sections of My Tasks. " +
                 "An optional query of typed operators narrows them. 50 at a time, with a cursor for the next page.")]
    Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest mine, CancellationToken cancellationToken);

    [AgentTool("get_attachment_link", "Get a link to an attachment", Access = AgentAccess.ReadOnly)]
    [Description("A link that downloads the file of an attachment on a task you may read, on its comments and review rounds too, by the attachment's id. The link works for 60 minutes, until expiresAt, without signing in, for whoever holds it, so give it to nobody else. " +
                 "A file that waits for a malware scan or was blocked by one gets none and is refused as AttachmentBlocked. An attachment that is itself a link has its address in get_task. Finished answers to a Wizard round are in get_wizard_round.")]
    Task<AttachmentLink> GetAttachmentLinkAsync([Description("The attachment's id.")] long attachmentId, CancellationToken cancellationToken);

    [AgentTool("get_workload", "Get a team's or a portfolio's Workload", Access = AgentAccess.ReadOnly)]
    [Description("A Workload, opened on a scope of kind Team or Portfolio with its id. A team's groups the team and the teams below under it, for members of the team or a team above and workspace admins; " +
                 "a portfolio's groups, under each team they are assigned in, everyone holding an open task with a Due date in the projects you may read in the portfolio or in portfolios nested in it at any depth, for whoever may read the portfolio. " +
                 "In task count or, with kind NumberField and a fieldName, in the sum of the Number custom fields of that name, or with kind DurationField in the hours of the Duration ones (a task takes its value from the first of its projects that has the field, spread evenly over the working days it spans). " +
                 "For each member their Weekly capacity in that measure (none for a field name without one), the load of each week (inView: in projects of the Workload's view; other; private; unvalued: how many tasks have no value for the field) and those tasks with their dates, value and a project you may read that lists them. " +
                 "A task you may not read has its dates and no id, name or project. A team's groups also list the dated tasks waiting in its Intake.")]
    Task<WorkloadDetail> GetWorkloadAsync(WorkloadQuery query, CancellationToken cancellationToken);
}
