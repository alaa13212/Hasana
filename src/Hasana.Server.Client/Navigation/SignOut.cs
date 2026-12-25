using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Offline;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Navigation;

internal sealed class SignOut(ISignInService signIn, IBrowserPush push, IDeviceStore device, IUnsentTexts unsent, NavigationManager navigation) : ISignOut
{
    public event EventHandler? Asked;

    public async Task SignOutAsync()
    {
        await unsent.SendAsync();
        if (unsent.Items.Count > 0)
            Asked?.Invoke(this, EventArgs.Empty);
        else
            await LeaveAsync();
    }

    public async Task LeaveAsync()
    {
        await signIn.SignOutAsync(CancellationToken.None);
        await device.ClearAsync();
        await push.EndAsync();
        navigation.GoToSignIn();
    }
}
