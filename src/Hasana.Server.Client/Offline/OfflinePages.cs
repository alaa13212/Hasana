using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Offline;

/// <summary>Tells which pages can be read without a connection: Home with the Private notes, My Tasks, the Inbox and a project.</summary>
public static class OfflinePages
{
    private static readonly string[] CONNECTED_VIEWS = ["view=calendar", "view=report", "view=decisions", "view=timeline"];
    private static readonly HashSet<string> PATHS = [Home.ROUTE, MyTasksPage.ROUTE, InboxPage.ROUTE];

    /// <summary>Whether the page at <paramref name="address" />, such as <c>/projects/7?task=12</c>, can be read without a connection.</summary>
    public static bool IsReadable(string address)
    {
        string[] parts = address.Split('#')[0].Split('?', 2);
        string path = parts[0].Length > 1 ? parts[0].TrimEnd('/') : parts[0];
        return (PATHS.Contains(path) || IsProject(path)) && !(parts is [_, { } query] && query.Split('&').Any(part => CONNECTED_VIEWS.Contains(part, StringComparer.OrdinalIgnoreCase)));
    }

    private static bool IsProject(string path) => path.Split('/') is ["", "projects", { } id] && long.TryParse(id, out _);
}
