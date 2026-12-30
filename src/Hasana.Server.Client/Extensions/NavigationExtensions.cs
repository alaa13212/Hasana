using System.Web;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for the address the browser shows.</summary>
public static class NavigationExtensions
{
    private const char PATH_SEPARATOR = '/';

    /// <summary>The path of the page open in <paramref name="navigation" /> below the base address, without a query, a fragment or a closing slash, such as <c>search</c>.</summary>
    public static string PagePath(this NavigationManager navigation) => PathIn(navigation.ToBaseRelativePath(navigation.Uri));

    /// <summary>The path of the page at <paramref name="address" />, as <see cref="PagePath" /> gives it; null for an address outside the site.</summary>
    public static string? PathOf(this NavigationManager navigation, Uri address) =>
        address.AbsoluteUri.StartsWith(navigation.BaseUri, StringComparison.Ordinal) ? PathIn(navigation.ToBaseRelativePath(address.AbsoluteUri)) : null;

    /// <summary>Whether <paramref name="address" /> gives the query <paramref name="name" /> a value.</summary>
    public static bool HasQuery(this Uri address, string name) => !string.IsNullOrEmpty(HttpUtility.ParseQueryString(address.Query)[name]);

    /// <summary>The address of the page open in <paramref name="navigation" /> on this site, its query included, such as <c>/search?words=plan</c>.</summary>
    public static string PathAndQuery(this NavigationManager navigation) => PATH_SEPARATOR + navigation.ToBaseRelativePath(navigation.Uri).Split('#')[0];

    /// <summary>The whole address that opens <paramref name="task" />, to paste elsewhere.</summary>
    public static string TaskAddressOf(this NavigationManager navigation, TaskDetail task) => navigation.ToAbsoluteUri(ProjectLink.TaskPathOf(task.ProjectId, task.Id)).ToString();

    /// <summary>Opens the sign-in page with a full reload.</summary>
    public static void GoToSignIn(this NavigationManager navigation) => navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);

    /// <summary>Removes the copies on this device, whose person's session has ended, and opens the sign-in page with a full reload.</summary>
    public static async Task LeaveEndedSessionAsync(this NavigationManager navigation, IDeviceCopies copies)
    {
        await copies.ClearAsync();
        navigation.GoToSignIn();
    }

    /// <summary>The path in <paramref name="relativeAddress" />, without a query, a fragment or a closing slash.</summary>
    private static string PathIn(string relativeAddress) => relativeAddress.Split('?', '#')[0].TrimEnd(PATH_SEPARATOR);
}
