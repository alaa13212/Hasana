using System.Text.Json.Serialization;
using Hasana.Application.AccessRequests;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Inbox;

/// <summary>An Inbox item as its queue lists it, worded in the page's language, else the recipient's saved one, about the task <c>TaskId</c> or, when null, a new agent connection, an ended crawl or, with <c>TeamId</c> the team that was left, a departure, with <c>ProjectId</c> the project whose page shows the task to them, or null when no readable project page does, <c>PortfolioId</c> the portfolio it is about, if any, <c>AccessRequest</c> where the Access request it is about stands, if any, <c>Asked</c> the Decision request's question or the Deliverable's name, or else its kind or place when it is one of several, <c>Standing</c> where what it asks of the reader stands now, and <c>SnoozedUntil</c> when a snoozed item comes back.</summary>
public sealed record InboxItemView(long Id, NoticeKind Kind, ActorSummary Actor, long? TaskId, long? ProjectId, string Text, DateTimeOffset At, bool IsNew, DateTimeOffset? SnoozedUntil = null, long? TeamId = null, long? PortfolioId = null,
    AccessRequestView? AccessRequest = null, string? Asked = null, InboxItemStanding Standing = default)
{
    /// <summary>The id of the goal the item is about, if any.</summary>
    public long? GoalId { get; init; }

    /// <summary>The id of the project template the item is about, or whose Task template it is about; null for any other.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ProjectTemplateId { get; init; }

    /// <summary>The id of the Task template the item is about, if any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TaskTemplateId { get; init; }

    /// <summary>Whether it tells that words of the reader were replaced, which <see cref="IInboxService.GetReplacedTextAsync" /> shows.</summary>
    [JsonIgnore]
    public bool IsAboutReplacedText => NoticeFacts.Of(Kind).IsReplacedText;

    /// <summary>The id of the Rule that needs fixing, for a notice about one; null for any other.</summary>
    public long? AboutRuleId { get; init; }

    /// <summary>The id of the Daily check that could not run, for a notice about one; null for any other.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DailyCheckId { get; init; }

    /// <summary>The name of the task, project, Form, portfolio or goal, or of the channel of the Daily check, the item is about, as <c>Text</c> holds it; null where the text names none.</summary>
    public string? Subject { get; init; }

    /// <summary>The name of the project whose page shows the task the item is about; null for none the recipient reads and for an item about no task.</summary>
    public string? TaskProject { get; init; }

    /// <summary>The id of the project <see cref="TaskProject" /> names when <c>ProjectId</c> is another; null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TaskProjectId { get; init; }

    /// <summary>The Tags the reader sees on the task the item is about, by name; none for an item about no task.</summary>
    public IReadOnlyList<TagSummary> Tags { get; init; } = [];

    /// <summary>The start of the comment, answer or reason the item tells of, or the note the Review round it is about was asked with; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    /// <summary>How the task's Due date moved, for an item that tells of it; null for any other.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateMove? DueDateMove { get; init; }

    /// <summary>The Inbox group the item shows in; null when it has a row of its own.</summary>
    public InboxGroupView? Group { get; init; }

    /// <summary>Whether it is about an open Access request the reader may answer; known on the server only.</summary>
    [JsonIgnore]
    public bool IsAccessAnswerable { get; init; }

    /// <summary>Whether it still waits for the reader's own verdict, decision, Wizard round answers or answer to an Access request; known on the server only.</summary>
    [JsonIgnore]
    public bool IsWaitingForAnswer => Kind == NoticeKind.AccessRequested ? IsAccessAnswerable : NoticeFacts.Of(Kind).IsAskingForAnswer && !Standing.IsSettled;

    /// <summary>Whether what it asked is dealt with, by the reader or another; an Access request is once it is closed.</summary>
    [JsonIgnore]
    public bool IsDealtWith => Kind == NoticeKind.AccessRequested ? AccessRequest is not { State: AccessRequestState.Open } : Standing.IsSettled;

    /// <summary>The view once its reader has seen the item.</summary>
    public InboxItemView AsSeen() => this with { IsNew = false };

    /// <summary>The view of <paramref name="item" />, which needs its actor and Rule loaded, with what <paramref name="readout" /> read beside it; an item about a project links to that project.</summary>
    public static InboxItemView From(InboxItem item, InboxItemReadout readout) =>
        new(item.Id, item.Kind, item.ActorKind == ActorKind.Rule ? ActorSummary.OfRule(readout.IsRuleKnown ? item.Rule : null) : ActorSummary.Of(item.Actor, item.ActorKind), item.TaskId, item.ProjectId ?? readout.PageProjectId, readout.Text, item.CreatedAt, item.IsNew,
            item.SnoozedUntil, item.TeamId, item.PortfolioId, readout.AccessRequest, readout.Asked, readout.Standing)
        {
            Subject = readout.Subject,
            GoalId = item.GoalId,
            ProjectTemplateId = item.ProjectTemplateId,
            TaskTemplateId = item.TaskTemplateId,
            AboutRuleId = NoticeFacts.Of(item.Kind).Opens == InboxPlace.Rule ? item.RuleId : null,
            DailyCheckId = item.DailyCheckId,
            TaskProject = readout.PageProjectName,
            TaskProjectId = item.ProjectId is null || item.ProjectId == readout.PageProjectId ? null : readout.PageProjectId,
            Group = readout.Group,
            Note = readout.Note,
            DueDateMove = item.DueDateMove.IsMoved ? item.DueDateMove : null,
            Tags = readout.Tags,
            IsAccessAnswerable = readout.IsAccessAnswerable,
        };
}
