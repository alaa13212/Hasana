using System.Text.Json;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>A task and what happened to it. Only the name must be given; days left out follow from the others.</summary>
internal sealed record DemoTask(string Name)
{
    /// <summary>The name others use for the task; its own name when left out.</summary>
    public string? Key { get; init; }

    public string? Section { get; init; }

    /// <summary>The person who adds it and is its Requester; the project's owner when left out.</summary>
    public string? By { get; init; }

    /// <summary>The assignee; null while nobody has it.</summary>
    public string? To { get; init; }

    /// <summary>The team it is assigned to; a task with a team and no assignee waits in that team's Intake.</summary>
    public string? Team { get; init; }

    public int? Created { get; init; }

    /// <summary>The day the team's lead or Dispatcher assigned it, when its maker could not.</summary>
    public int? Triaged { get; init; }

    /// <summary>The day its assignee began; null for one not begun, unless it is done.</summary>
    public int? Started { get; init; }

    public int? Due { get; init; }

    /// <summary>Its Start date.</summary>
    public int? From { get; init; }

    public int? Requested { get; init; }
    public int? Done { get; init; }
    public string? Description { get; init; }
    public bool IsMilestone { get; init; }
    public RepeatPatternForm? Repeat { get; init; }

    /// <summary>The values of its custom fields by the fields' names.</summary>
    public IReadOnlyDictionary<string, JsonElement> Fields { get; init; } = new Dictionary<string, JsonElement>();

    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<DemoNote> Comments { get; init; } = [];
    public IReadOnlyList<DemoTask> Subtasks { get; init; } = [];
    public IReadOnlyList<string> BlockedBy { get; init; } = [];
    public IReadOnlyList<string> Related { get; init; } = [];

    /// <summary>The other projects it is also in.</summary>
    public IReadOnlyList<string> AlsoIn { get; init; } = [];

    public IReadOnlyList<DemoDateMove> Moves { get; init; } = [];
    public DemoReview? Review { get; init; }
    public DemoDecision? Decision { get; init; }

    /// <summary>What the team's Dispatcher or lead asked the Requester while it was in the Intake.</summary>
    public DemoNote? Asked { get; init; }

    /// <summary>Why the team turned it down.</summary>
    public DemoNote? Declined { get; init; }

    /// <summary>The key of the Form it was sent through; null for one added by hand.</summary>
    public string? Form { get; init; }

    /// <summary>The answers given on the Form by the questions' labels.</summary>
    public IReadOnlyDictionary<string, JsonElement> Answers { get; init; } = new Dictionary<string, JsonElement>();

    public IReadOnlyList<string> Likes { get; init; } = [];
    public DemoPraise? Praise { get; init; }

    /// <summary>The words on a picture its assignee attached; null for none.</summary>
    public IReadOnlyList<string> Pictures { get; init; } = [];

    /// <summary>Links attached to it, by name.</summary>
    public IReadOnlyDictionary<string, string> Links { get; init; } = new Dictionary<string, string>();
}

/// <summary>A change of the Due date made on <paramref name="Day" />.</summary>
internal sealed record DemoDateMove(int Day, int To, string Reason);

/// <summary>An appreciation from the lead <paramref name="By" />.</summary>
internal sealed record DemoPraise(string By, int Day, Celebration Kind);

/// <summary>A review the assignee asked for on <paramref name="Day" />.</summary>
internal sealed record DemoReview(int Day, string Name, IReadOnlyList<string> Reviewers)
{
    public string Link { get; init; } = string.Empty;
    public ApprovalRule Rule { get; init; }
    public IReadOnlyList<DemoVerdict> Verdicts { get; init; } = [];
}

/// <summary>A reviewer's answer, and when the assignee sent the work in again after it.</summary>
internal sealed record DemoVerdict(string By, int Day, Verdict Verdict, string Comment = "", int? Resubmitted = null);

/// <summary>A Decision request made by the assignee.</summary>
/// <param name="Options">The options and what each costs.</param>
/// <param name="Picked">The option chosen; null while the decision waits.</param>
internal sealed record DemoDecision(int Day, string Decider, string Question, IReadOnlyDictionary<string, string> Options, string? Picked = null, int? Answered = null, string Answer = "");
