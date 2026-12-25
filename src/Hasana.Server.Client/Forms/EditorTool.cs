using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Forms;

/// <summary>Something the bar of an editor and its / menu do to the text.</summary>
public sealed record EditorTool
{
    /// <summary>What the editor's script calls the format the tool gives; null for a tool that gives none.</summary>
    public string? Format { get; init; }

    public required string Name { get; init; }

    /// <summary>The tool's name in English, which finds it in every language.</summary>
    public required string EnglishName { get; init; }

    public required IconName Icon { get; init; }

    public required Func<Task> Run { get; init; }

    /// <summary>Whether the tool asks Hasana for something, and so is off without a connection.</summary>
    public bool IsOnlineOnly { get; init; }

    /// <summary>Those of <paramref name="tools" /> whose name holds <paramref name="words" />, first those it starts.</summary>
    public static IReadOnlyList<EditorTool> Matching(IEnumerable<EditorTool> tools, string words) =>
        [.. tools.Where(tool => tool.Name.HoldsWords(words) || tool.EnglishName.HoldsWords(words)).OrderByDescending(tool => tool.Name.StartsWithWords(words) || tool.EnglishName.StartsWithWords(words))];
}
