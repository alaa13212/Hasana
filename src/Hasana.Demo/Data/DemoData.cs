using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Domain.Teams;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>
///     Everything a reset fills the demo with, as its JSON file writes it. A day is a number counted from the day of the reset: -10 is ten days
///     before it, 3 is three days after. People, teams, projects and tasks are named by the keys the file gives them.
/// </summary>
internal sealed record DemoData
{
    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public required string Organisation { get; init; }

    /// <summary>The workspace admin who sets the organisation up.</summary>
    public required string Admin { get; init; }

    public string TimeZone { get; init; } = "Asia/Riyadh";

    /// <summary>The day the organisation started in Hasana.</summary>
    public int Day { get; init; } = -400;

    public IReadOnlyList<string> DateReasons { get; init; } = [];
    public IReadOnlyList<DemoPerson> People { get; init; } = [];
    public IReadOnlyList<DemoTeam> Teams { get; init; } = [];
    public IReadOnlyList<DemoProject> Projects { get; init; } = [];
    public IReadOnlyList<DemoPortfolio> Portfolios { get; init; } = [];
    public IReadOnlyList<DemoGoal> Goals { get; init; } = [];

    public static async Task<DemoData> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using FileStream file = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<DemoData>(file, JSON, cancellationToken) ?? throw new InvalidOperationException($"{path} holds no demo data.");
    }
}

/// <summary>A person of the demo.</summary>
/// <param name="Language">The code of the language the person reads Hasana in.</param>
/// <param name="WeeklyTasks">The person's own Weekly capacity in tasks; null for the usual one.</param>
internal sealed record DemoPerson(string Key, string Name, string Email, string Title, string Language = "en", int? WeeklyTasks = null);

/// <summary>A team, under the team <paramref name="Parent" /> when that is not null.</summary>
internal sealed record DemoTeam(string Key, string Name, string? Parent = null)
{
    public IReadOnlyList<DemoMember> Members { get; init; } = [];
    public bool CanClaim { get; init; }
    public bool IsLeadOnly { get; init; }
    public IReadOnlyList<string> ReviewTypes { get; init; } = [];
}

internal sealed record DemoMember(string Person, TeamRole Role);

/// <summary>Something <paramref name="By" /> wrote on <paramref name="Day" />.</summary>
internal sealed record DemoNote(string By, int Day, string Text)
{
    public IReadOnlyList<string> Likes { get; init; } = [];
}
