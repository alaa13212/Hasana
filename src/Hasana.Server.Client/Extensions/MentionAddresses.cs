using System.Collections.Specialized;
using System.Globalization;
using System.Web;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Viewing;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Tells which item the address of a page of Hasana shows.</summary>
public static class MentionAddresses
{
    /// <summary>
    ///     The task open on the page at <paramref name="address" />, or else the project, team or portfolio whose page it is; null for an address
    ///     outside <paramref name="navigation" />'s site, a page about something else and an open file.
    /// </summary>
    public static MentionLink? ItemAt(this NavigationManager navigation, string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? page) || !page.AbsoluteUri.StartsWith(navigation.BaseUri, StringComparison.OrdinalIgnoreCase))
            return null;

        NameValueCollection query = HttpUtility.ParseQueryString(page.Query);
        if (query[ViewerAddress.FILE_QUERY] is not null)
            return null;

        if (IdIn(query[ProjectLink.TASK_QUERY]) is { } taskId)
            return new MentionLink(MentionKind.Task, taskId);

        string path = page.AbsoluteUri[navigation.BaseUri.Length..].Split('?', '#')[0].TrimEnd('/');
        if (path.Split('/') is not [var root, var last] || IdIn(last) is not { } id)
            return null;

        return $"/{root}" switch
        {
            ProjectLink.ROOT => new MentionLink(MentionKind.Project, id),
            TeamLink.ROOT => new MentionLink(MentionKind.Team, id),
            PortfolioLink.ROOT => new MentionLink(MentionKind.Portfolio, id),
            _ => null,
        };
    }

    private static long? IdIn(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : null;
}
