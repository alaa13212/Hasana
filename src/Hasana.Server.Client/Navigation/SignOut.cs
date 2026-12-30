using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Navigation;

internal sealed class SignOut(ISignInService signIn, IBrowserPush push, IDeviceStore device, IUnsentTexts unsent, ISigningOut signingOut, NavigationManager navigation) : ISignOut
{
    public event EventHandler? Asked;

    public async Task SignOutAsync()
    {
        await unsent.SendAsync();
        if (unsent.Items.Count > 0)
            Asked?.Invoke(this, EventArgs.Empty);
        else
            await signingOut.Guards.AskBeforeAsync(LeaveUnlessUnsentAsync);
    }

    public async Task LeaveAsync()
    {
        signingOut.Begin();
        try
        {
            await signIn.SignOutAsync(CancellationToken.None);
        }
        catch
        {
            signingOut.GiveUp();
            throw;
        }

        await device.ClearAsync();
        await push.EndAsync();
        navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);
    }

    /// <summary>Signs the person out, or has them asked first when what the page held is now stored on this device alone.</summary>
    private Task LeaveUnlessUnsentAsync()
    {
        if (unsent.Items.Count == 0)
            return LeaveAsync();

        Asked?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
}
