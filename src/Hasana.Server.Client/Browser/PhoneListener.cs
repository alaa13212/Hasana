using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/page.js</c> calls with whether the screen is as narrow as a phone's.</summary>
internal sealed class PhoneListener(Func<bool, Task> changed)
{
    [JSInvokable]
    public Task ChangedAsync(bool isPhone) => changed(isPhone);
}
