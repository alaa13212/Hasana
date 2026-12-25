using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>A project with all it holds.</summary>
/// <param name="Owner">The person who makes the project, owns it and adds its tasks where a task names nobody else.</param>
/// <param name="Day">The day it was made.</param>
internal sealed record DemoProject(string Key, string Name, string Team, string Owner, int Day)
{
    public ProjectKind Kind { get; init; } = ProjectKind.Delivery;
    public string Description { get; init; } = string.Empty;
    public ItemVisibility Visibility { get; init; }
    public IReadOnlyList<string> Members { get; init; } = [];
    public int? Start { get; init; }
    public int? Finish { get; init; }

    /// <summary>The day the project was completed or put away; null while it goes on.</summary>
    public int? Closed { get; init; }

    public bool IsArchived { get; init; }
    public StatusCadence Cadence { get; init; }
    public IReadOnlyList<string> Sections { get; init; } = [];
    public IReadOnlyList<DemoField> Fields { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>What each person does in the project, by their key.</summary>
    public IReadOnlyDictionary<string, string> Roles { get; init; } = new Dictionary<string, string>();

    public IReadOnlyList<string> PinnedBy { get; init; } = [];
    public IReadOnlyList<DemoRule> Rules { get; init; } = [];
    public IReadOnlyList<DemoForm> Forms { get; init; } = [];
    public IReadOnlyList<DemoStatusUpdate> Updates { get; init; } = [];
    public IReadOnlyList<DemoRecordedDecision> Decisions { get; init; } = [];
    public IReadOnlyList<DemoTask> Tasks { get; init; } = [];
    public IReadOnlyList<DemoTaskBatch> Batches { get; init; } = [];

    /// <summary>The names of the project's tasks saved as Task templates.</summary>
    public IReadOnlyList<string> Templates { get; init; } = [];
}

internal sealed record DemoField(string Name, CustomFieldKind Kind, IReadOnlyList<string>? Options = null);

internal sealed record DemoRule(string Name, DemoRuleStart When, IReadOnlyList<DemoRuleAction> Do);

/// <summary>What starts a Rule; a day counts from the Due date.</summary>
internal sealed record DemoRuleStart(RuleTriggerKind Kind, RuleTriggerChoice Choice = RuleTriggerChoice.Any)
{
    public string? Section { get; init; }
    public string? Tag { get; init; }
    public WorkStatus? Status { get; init; }
    public int? Days { get; init; }
}

internal sealed record DemoRuleAction(RuleActionKind Kind)
{
    public string? Section { get; init; }
    public string? Tag { get; init; }
    public WorkStatus? Status { get; init; }
    public string? Comment { get; init; }
    public string? Team { get; init; }
    public IReadOnlyList<string> Followers { get; init; } = [];
}

/// <summary>A Status update of a project or a Goal.</summary>
internal record DemoUpdate<TValue>(string By, int Day, TValue Value, string Title, string Progress = "", string Next = "") where TValue : struct, Enum
{
    public IReadOnlyList<DemoNote> Comments { get; init; } = [];
    public IReadOnlyList<string> Likes { get; init; } = [];
}

internal sealed record DemoStatusUpdate(string By, int Day, StatusUpdateValue Value, string Title, string Progress = "", string Next = "") : DemoUpdate<StatusUpdateValue>(By, Day, Value, Title, Progress, Next);

internal sealed record DemoRecordedDecision(string By, int Day, string What, string Why, IReadOnlyList<string> Deciders)
{
    public IReadOnlyList<string> Tasks { get; init; } = [];
}
