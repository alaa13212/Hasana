using System.Text.Json;
using Hasana.Domain.Goals;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>A portfolio with its projects and the portfolios above it named by their keys.</summary>
internal sealed record DemoPortfolio(string Key, string Name, string Team, string By, int Day)
{
    public ItemVisibility Visibility { get; init; }
    public IReadOnlyList<string> Members { get; init; } = [];
    public IReadOnlyList<string> Projects { get; init; } = [];

    /// <summary>Portfolios it holds, which come earlier in the file.</summary>
    public IReadOnlyList<string> Portfolios { get; init; } = [];

    public IReadOnlyList<DemoPortfolioField> Fields { get; init; } = [];
}

/// <summary>A Portfolio field and its values by the keys of the projects.</summary>
internal sealed record DemoPortfolioField(string Name, CustomFieldKind Kind, IReadOnlyDictionary<string, JsonElement> Values, IReadOnlyList<string>? Options = null);

/// <summary>A Goal; one with no team is the organisation's.</summary>
/// <param name="Period">The kind and number of its period, counted from the one the reset falls in: "Quarter 0" is this quarter, "Quarter -1" the last.</param>
internal sealed record DemoGoal(string Key, string Name, string By, int Day, string Period)
{
    public string? Team { get; init; }
    public string Description { get; init; } = string.Empty;
    public ItemVisibility Visibility { get; init; }
    public IReadOnlyList<string> Members { get; init; } = [];
    public GoalMeasureKind Measure { get; init; }
    public string Unit { get; init; } = string.Empty;
    public decimal? Start { get; init; }
    public decimal? Target { get; init; }

    /// <summary>What was reached on each day.</summary>
    public IReadOnlyList<DemoGoalValue> Values { get; init; } = [];

    /// <summary>The Goals, which come earlier in the file, projects and portfolios it counts.</summary>
    public IReadOnlyList<DemoGoalItem> Items { get; init; } = [];

    public IReadOnlyList<DemoGoalUpdate> Updates { get; init; } = [];
}

internal sealed record DemoGoalValue(int Day, decimal Number);

internal sealed record DemoGoalItem(GoalItemKind Kind, string Key, int Weight = 1);

internal sealed record DemoGoalUpdate(string By, int Day, GoalStatus Value, string Title, string Progress = "", string Next = "") : DemoUpdate<GoalStatus>(By, Day, Value, Title, Progress, Next);
