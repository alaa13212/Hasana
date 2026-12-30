using System.Collections.Specialized;
using System.Web;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;

namespace Hasana.Server.Client.Selecting;

/// <summary>What of an address a Selection belongs to.</summary>
public static class SelectionAddress
{
    /// <summary>What may change in the address of a page while its Selection stays: the open task or item of the Inbox, the sort order, the Done group, what the tasks are grouped by, the Tags and fields shown and the name of the layout.</summary>
    private static readonly HashSet<string?> PASSED_OVER = [ProjectLink.TASK_QUERY, ProjectLink.VIEW_QUERY, SortAddress.QUERY, ProjectLink.GROUP_QUERY, ProjectLink.GROUP_BY_QUERY, ProjectLink.FIELDS_QUERY, InboxLink.ITEM_QUERY, InboxLink.WITH_QUERY, InboxLink.GROUP_QUERY];

    /// <summary>The page of <paramref name="address" /> and what it shows, equal for two addresses that share a Selection.</summary>
    public static string PlaceOf(string address)
    {
        Uri uri = new(address);
        NameValueCollection query = HttpUtility.ParseQueryString(uri.Query);
        IEnumerable<string> shown = query.AllKeys.Where(key => !PASSED_OVER.Contains(key) && !string.IsNullOrEmpty(query[key])).Order().Select(key => $"{key}={query[key]}");
        return $"{uri.AbsolutePath}?{string.Join('&', shown)}";
    }
}
