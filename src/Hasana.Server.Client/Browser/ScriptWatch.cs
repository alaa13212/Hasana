using Hasana.Server.Client.Extensions;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>The listeners a script added for <paramref name="listener" />, if it could, which disposing removes.</summary>
internal sealed class ScriptWatch(IJSObjectReference? added, IDisposable listener) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (added is not null)
                await added.RemoveAsync();
        }
        finally
        {
            listener.Dispose();
        }
    }
}
