using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana projects in imported text.</summary>
internal static partial class AsanaProjectLinks
{
    public static readonly AsanaLinks LINKS = new(MentionKind.Project, Links());

    /// <summary>A link to an Asana project or one of its views.</summary>
    [GeneratedRegex(AsanaLinks.LINK_START + @"https?://app\.asana\.com/(?:0/(?<gid>\d+)(?:/\k<gid>)?|1/\d+/(?:[a-z]+/\d+/)*project/(?<gid>\d+))"
                    + @"(?:/(?:overview|list|board|timeline|gantt|calendar|dashboard|progress|workflow|workload|messages|files|note)(?:/\d+)?)?/?" + AsanaLinks.QUERY + "(?![0-9A-Za-z/])" + AsanaLinks.LINK_END,
        RegexOptions.CultureInvariant)]
    private static partial Regex Links();
}
