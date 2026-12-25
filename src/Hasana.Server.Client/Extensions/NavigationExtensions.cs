using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for the address the browser shows.</summary>
public static class NavigationExtensions
{
    private const char PATH_SEPARATOR = '/';

    /// <summary>The path of the page open in <paramref name="navigation" /> below the base address, without a query, a fragment or a closing slash, such as <c>search</c>.</summary>
    public static string PagePath(this NavigationManager navigation) => navigation.ToBaseRelativePath(navigation.Uri).Split('?', '#')[0].TrimEnd(PATH_SEPARATOR);

    /// <summary>Opens the sign-in page with a full reload.</summary>
    public static void GoToSignIn(this NavigationManager navigation) => navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);
}
