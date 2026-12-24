using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary>What <c>js/editing.js</c> calls when a person starts or stops writing in the plain text box.</summary>
internal sealed class EditorListener(Func<PlainTextReason?, Task> explain)
{
    [JSInvokable]
    public Task PlainAsync(string? reason) => explain(reason is null ? null : Enum.Parse<PlainTextReason>(reason, ignoreCase: true));
}
