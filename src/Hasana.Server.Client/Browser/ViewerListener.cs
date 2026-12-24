using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/viewer.js</c> calls.</summary>
internal sealed class ViewerListener(ViewerActions actions)
{
    [JSInvokable]
    public Task OpenAsync(long attachmentId) => actions.Open(attachmentId);

    [JSInvokable]
    public Task MoveAsync(int step) => actions.Move(step);

    [JSInvokable]
    public Task FailAsync(long attachmentId) => actions.Fail(attachmentId);

    [JSInvokable]
    public Task LeaveAsync() => actions.Leave();

    [JSInvokable]
    public Task CloseAsync() => actions.Close();
}
