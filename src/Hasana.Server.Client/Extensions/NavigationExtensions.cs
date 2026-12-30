using System.Web;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Navigation;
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

    /// <summary>The path of the page someone asked for before the page open in <paramref name="navigation" /> held them up, as its query gives it; the Home page's when it gives none inside Hasana.</summary>
    public static string AskedPath(this NavigationManager navigation) =>
        ReturnPath.Read(HttpUtility.ParseQueryString(new Uri(navigation.Uri).Query)[ReturnPath.PARAMETER]) ?? Home.ROUTE;

    /// <summary>The address of the page at <paramref name="route" />, which holds someone up until they signed in or added an authenticator code, with what <see cref="AskedPath" /> reads there: the page open now, or the one asked for before it.</summary>
    public static string HoldUpAddress(this NavigationManager navigation, string route)
    {
        bool isHeldUpAlready = navigation.IsOn(SignInPage.ROUTE) || (navigation.IsOn(AuthenticatorCodePage.ROUTE) && new Uri(navigation.Uri).HasQuery(ReturnPath.PARAMETER));
        string? asked = isHeldUpAlready ? navigation.AskedPath() : ReturnPath.Read(PATH_SEPARATOR + navigation.ToBaseRelativePath(navigation.Uri));
        return asked is null or Home.ROUTE ? route : $"{route}?{ReturnPath.PARAMETER}={Uri.EscapeDataString(asked)}";
    }

    /// <summary>Whether the page open in <paramref name="navigation" /> is the one at <paramref name="route" />.</summary>
    public static bool IsOn(this NavigationManager navigation, string route) => navigation.PagePath() == PathIn(route.TrimStart(PATH_SEPARATOR));

    /// <summary>Opens the sign-in page with a full reload, to come back to the page open now afterwards.</summary>
    public static void GoToSignIn(this NavigationManager navigation) => navigation.NavigateTo(navigation.HoldUpAddress(SignInPage.ROUTE), forceLoad: true);

    /// <summary>Opens the Authenticator code page with a full reload, to come back to the page open now afterwards; does nothing when it is open.</summary>
    public static void GoToAuthenticatorCode(this NavigationManager navigation)
    {
        if (!navigation.IsOn(AuthenticatorCodePage.ROUTE))
            navigation.NavigateTo(navigation.HoldUpAddress(AuthenticatorCodePage.ROUTE), forceLoad: true);
    }

    /// <summary>Removes the copies on this device, whose person's session has ended, and opens the sign-in page with a full reload; does nothing while <paramref name="signingOut" /> says the person ended it.</summary>
    public static async Task LeaveEndedSessionAsync(this NavigationManager navigation, IDeviceCopies copies, ISigningOut signingOut)
    {
        if (signingOut.IsUnderWay)
            return;

        await copies.ClearAsync();
        navigation.GoToSignIn();
    }

    /// <summary>The path in <paramref name="relativeAddress" />, without a query, a fragment or a closing slash.</summary>
    private static string PathIn(string relativeAddress) => relativeAddress.Split('?', '#')[0].TrimEnd(PATH_SEPARATOR);
}
