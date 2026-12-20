using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana tasks in imported text, as <see cref="AsanaText" /> stores them, with Markdown's special characters escaped.</summary>
internal static partial class AsanaTaskLinks
{
    /// <summary>What an imported text holds when it may hold a link to an Asana task: the start of every such link after its scheme.</summary>
    public const string LINK_MARK = "app.asana.com/";

    private const string GID_GROUP = "gid";

    /// <summary>The Asana ids of the tasks <paramref name="text" /> links to, each once, in the order first linked.</summary>
    public static IReadOnlyList<string> GidsIn(string text) => Links().Matches(text).Select(link => link.Groups[GID_GROUP].Value).Distinct().ToList();

    /// <summary><paramref name="text" /> with each link to an Asana task among <paramref name="taskIds" />, by Asana id, written as a Mention of its Hasana task.</summary>
    public static string ToMentions(string text, IReadOnlyDictionary<string, long> taskIds) =>
        Links().Replace(text, link => taskIds.TryGetValue(link.Groups[GID_GROUP].Value, out long taskId)
            ? $"[]({new MentionLink(MentionKind.Task, taskId).ToAddress()})"
            : link.Value);

    /// <summary>A link to an Asana task, its query taking each escaped <c>_</c>, <c>*</c>, <c>#</c>, <c>~</c> or <c>|</c> whole.</summary>
    [GeneratedRegex(@"https?://app\.asana\.com/(?:0/\d+/(?<gid>\d+)(?:/[0-9a-z]+)*|1/\d+/(?:[a-z]+/\d+/)*task/(?<gid>\d+)(?:/[a-z]+/\d+)*)(?:\?(?:[^\s()\\]|\\[_*#~|])*)?(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant)]
    private static partial Regex Links();
}
