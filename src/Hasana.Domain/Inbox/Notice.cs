using Hasana.Domain.Agents;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Inbox;

/// <summary>Something that happened which tells people about it, produced once however many people and channels it reaches.</summary>
public sealed record Notice
{
    public required NoticeKind Kind { get; init; }

    /// <summary>The id of the person whose change produced the notice, for a departure the one who left, for an infected file whoever uploaded it, for an ended crawl or a mapping that awaits sign-off whoever started it, or for a row sent back the signer; null when no person did, as for a date that passed or an Expected deliverable missing again over malware.</summary>
    public required long? ActorId { get; init; }

    public ActorKind ActorKind { get; init; }

    /// <summary>The id of the Rule whose change produced the notice, or that skips an action or stopped; null for none.</summary>
    public long? RuleId { get; init; }

    /// <summary>The task the notice is about; null for a notice about none.</summary>
    public long? TaskId { get; init; }

    /// <summary>The id of the task's Requester when the notice was produced; null for none.</summary>
    public long? RequesterId { get; init; }

    /// <summary>The id of the task's assignee when the notice was produced; null for none.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The new connection the notice is about, which may not be saved yet; null for any other kind.</summary>
    public AgentConnection? AgentConnection { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The comment the notice tells of, or that mentions the recipients or their team, which may not be saved yet; null for a mention anywhere else and for any other kind.</summary>
    public Comment? Comment { get; init; }

    /// <summary>The comment on a Status update the notice is about, which may not be saved yet; null when it is about none.</summary>
    public StatusUpdateComment? StatusUpdateComment { get; init; }

    /// <summary>The verdict the notice tells of or that mentions the recipients or their team, which may not be saved yet; null for any other kind.</summary>
    public ReviewVerdict? Verdict { get; init; }

    /// <summary>The id of the team mentioned, whose Intake the task landed in or was returned to, whose triage target passed, asked to review or decide, whose Intake a task left for a person, that a task was sent to instead of its assignee, whose Form assigned a task to nobody or took its last Outside request for the day, or that was left; null for any other kind.</summary>
    public long? TeamId { get; init; }

    /// <summary>The id of the person the task was given to; null for a task sent to a team, and for any other kind.</summary>
    public long? GivenToId { get; init; }

    /// <summary>How the task's Due date moved; no move for any other kind.</summary>
    public DateMove DueDateMove { get; init; }

    /// <summary>The name of the file found to hold malware; null for any other kind.</summary>
    public string? FileName { get; init; }

    /// <summary>What the Expected deliverable marked Not needed goes by; null for any other kind.</summary>
    public ExpectedDeliverableName? Expected { get; init; }

    /// <summary>What the Expected deliverables that were missing when the task was completed, or are again after malware was found in their file, go by; empty for none and for any other kind.</summary>
    public IReadOnlyList<ExpectedDeliverableName> MissingExpected { get; init; } = [];

    /// <summary>How many items Asana did not share with a finished crawl or Hasana did not download; null when there are none and for any other kind.</summary>
    public int? RefusedItems { get; init; }

    /// <summary>How many rows of the Asana project mapping await the recipient; null for any other kind.</summary>
    public int? MappingRows { get; init; }

    /// <summary>The id of the Asana project whose row was sent back; null for any other kind.</summary>
    public long? AsanaProjectId { get; init; }

    /// <summary>The id of the project the recipient was named owner or added a member of or given access to, whose description mentions the recipients, whose Status update is due or late, which passed its Target finish, or whose Form or Rule the notice is about; null for any other kind.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The id of the Form that took its last Outside request for the day, or that the Outside request the notice tells of came through; null for any other.</summary>
    public long? FormId { get; init; }

    /// <summary>The id of the portfolio the recipient was added a member of or given access to; null for any other kind.</summary>
    public long? PortfolioId { get; init; }

    /// <summary>The id of the goal the recipient was named owner of, added a member of or given access to, whose description or Status update mentions the recipients, that was closed or reopened, or that owes a Status update or whose Goal period is ending; null for any other kind.</summary>
    public long? GoalId { get; init; }

    /// <summary>The result the goal was closed with; null for any other kind.</summary>
    public GoalStatus? GoalResult { get; init; }

    /// <summary>The name of the goal that was deleted; null for any other kind.</summary>
    public string? GoalName { get; init; }

    /// <summary>The Daily check that cannot run; null for any other kind.</summary>
    public DailyCheck? DailyCheck { get; init; }

    /// <summary>The id of the Access request the notice is about; null for any other kind.</summary>
    public long? AccessRequestId { get; init; }

    /// <summary>The id of the attachment that is the Wizard round the notice is about; null for any other kind.</summary>
    public long? WizardRoundId { get; init; }

    /// <summary>The id of the project template whose description, or the description of a task of whose Task template, was replaced; null for any other kind.</summary>
    public long? ProjectTemplateId { get; init; }

    /// <summary>The id of the Task template the description of a task of which was replaced; null for any other kind.</summary>
    public long? TaskTemplateId { get; init; }

    /// <summary>The change that replaced the recipients' words, which may not be saved yet; null for any other kind.</summary>
    public ReplacedDescription? ReplacedDescription { get; init; }

    /// <summary>The Review rounds the notice is about, which may not be saved yet; empty for any other kind.</summary>
    public IReadOnlyList<ReviewRound> ReviewRounds { get; init; } = [];

    /// <summary>The Decision rounds the notice is about, which may not be saved yet; empty for any other kind.</summary>
    public IReadOnlyList<DecisionRound> DecisionRounds { get; init; } = [];

    /// <summary>Whether the words of the decider mention the recipients or their team, rather than the context of the Decision request; false for any other kind.</summary>
    public bool IsMentionedInAnswer { get; init; }

    /// <summary>Whether the notice reminds of the Due date of a task or the date of a review or decision, and then stays beside every other one about its task but the earlier reminders it replaces; false for a passed Triage target and a Milestone that time made late.</summary>
    public bool IsReminder { get; init; }

    /// <summary>Whether Notice channels send it from the Reminder hour on: Hasana made it as a day started, or a Rule did as a day it waited for came.</summary>
    public bool ShouldWaitForReminderHour { get; init; }

    /// <summary>Whether an item of the notice may stand in an Inbox group; one that names missing Expected deliverables stands alone.</summary>
    public bool CanGroup => NoticeFacts.Of(Kind).CanGroup && MissingExpected.Count == 0;

    /// <summary>How much the notice asks of the person with <paramref name="personId" />.</summary>
    public NoticeWeight WeightFor(long personId) => NoticeFacts.WeightOf(Kind, InboxItem.QueueOf(Kind, StakeOf(personId)));

    /// <summary>What the person with <paramref name="personId" /> is to the task the notice is about.</summary>
    public NoticeStake StakeOf(long personId) =>
        (RequesterId == personId ? NoticeStake.Requester : NoticeStake.None) | (AssigneeId == personId ? NoticeStake.Assignee : NoticeStake.None);
}
