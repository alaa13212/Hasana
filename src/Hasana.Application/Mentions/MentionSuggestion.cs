using System.Text.Json.Serialization;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Mentions;

/// <summary>An item a person can mention.</summary>
public sealed record MentionSuggestion
{
    /// <summary>What a Mention of the item points at.</summary>
    public required MentionLink Link { get; init; }

    public required string Name { get; init; }

    /// <summary>What tells the item from others of its name: a person's teams, or the project of a task when the reader may read it.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>Whether the item is a closed task.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the item is a person who cannot read the task written on until a Mention makes them follow it.</summary>
    public bool IsLetIn { get; init; }

    /// <summary>The Markdown link that mentions the item.</summary>
    [JsonIgnore]
    public string Markdown => $"[{Link.TextFor(Name).EscapeMarkdownLinkText()}]({Link.ToAddress()})";

    /// <summary>The team, project or portfolio of <paramref name="link" />, called <paramref name="name" />.</summary>
    public static MentionSuggestion Of(MentionLink link, string name) => new() { Link = link, Name = name };

    public static MentionSuggestion OfPerson(MentionablePerson person) =>
        new() { Link = new MentionLink(MentionKind.Person, person.Id), Name = person.Name, Places = person.Teams, IsLetIn = person.IsLetIn };

    public static MentionSuggestion OfTask(MentionableTask task) =>
        new() { Link = new MentionLink(MentionKind.Task, task.Id), Name = task.Name, Places = task.ProjectName is null ? [] : [task.ProjectName], IsClosed = task.IsClosed };
}

/// <summary>A person to suggest, with the names of their teams and whether a Mention lets them read the task written on.</summary>
public readonly record struct MentionablePerson(long Id, string Name, IReadOnlyList<string> Teams, bool IsLetIn);

/// <summary>A task to suggest, with the project it shows on, which is null when the reader may read none.</summary>
public readonly record struct MentionableTask(long Id, string Name, string? ProjectName, bool IsClosed);
