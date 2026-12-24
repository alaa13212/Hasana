using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Navigation;

internal sealed class SignOut(ISignInService signIn, IBrowserPush push, NavigationManager navigation) : ISignOut
{
    public async Task SignOutAsync()
    {
        await signIn.SignOutAsync(CancellationToken.None);
        await push.EndAsync();
        navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);
    }
}
