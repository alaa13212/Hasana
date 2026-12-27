using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana projects in imported text.</summary>
internal static partial class AsanaProjectLinks
{
    public static readonly AsanaLinks LINKS = new(MentionKind.Project, Links());

    /// <summary>A link to an Asana project or one of its views, its query taking each escaped <c>_</c>, <c>*</c>, <c>#</c>, <c>~</c> or <c>|</c> whole and ending before the punctuation after it.</summary>
    [GeneratedRegex(@"https?://app\.asana\.com/(?:0/(?<gid>\d+)(?:/\k<gid>)?|1/\d+/(?:[a-z]+/\d+/)*project/(?<gid>\d+))"
                    + @"(?:/(?:overview|list|board|timeline|gantt|calendar|dashboard|progress|workflow|workload|messages|files|note)(?:/\d+)?)?/?(?:\?(?:[^\s()\\]|\\[_*#~|])*(?<![.,;:!?'""]))?(?![0-9A-Za-z/])",
        RegexOptions.CultureInvariant)]
    private static partial Regex Links();
}
