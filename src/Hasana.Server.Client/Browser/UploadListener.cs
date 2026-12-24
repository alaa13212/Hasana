using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/files.js</c> calls with how many percent of a file were sent.</summary>
internal sealed class UploadListener(Action<int> sent)
{
    [JSInvokable]
    public void SentAsync(int percent) => sent(percent);
}
