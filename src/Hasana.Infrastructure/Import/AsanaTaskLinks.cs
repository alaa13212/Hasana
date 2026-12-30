using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana tasks in imported text, as <see cref="AsanaText" /> stores them, with Markdown's special characters escaped.</summary>
internal static partial class AsanaTaskLinks
{
    private static readonly AsanaLinks LINKS = new(MentionKind.Task, Links());

    /// <summary>The Asana ids of the tasks <paramref name="text" /> links to, each once, in the order first linked.</summary>
    public static IReadOnlyList<string> GidsIn(string text) => LINKS.GidsIn(text);

    /// <summary><paramref name="text" /> with each link to an Asana task among <paramref name="taskIds" />, by Asana id, written as a Mention of its Hasana task.</summary>
    public static string ToMentions(string text, IReadOnlyDictionary<string, long> taskIds) => LINKS.ToMentions(text, taskIds);

    /// <summary>A link to an Asana task.</summary>
    [GeneratedRegex(AsanaLinks.LINK_START + @"https?://app\.asana\.com/(?:0/\d+/(?<gid>\d+)(?:/[0-9a-z]+)*|1/\d+/(?:[a-z]+/\d+/)*task/(?<gid>\d+)(?:/[a-z]+/\d+)*)" + AsanaLinks.QUERY + "(?![0-9A-Za-z])" + AsanaLinks.LINK_END,
        RegexOptions.CultureInvariant)]
    private static partial Regex Links();
}
