using Bunit;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

/// <summary>The loading of the module at <paramref name="address" />, or of every module a page imports when that is null, which waits until the test makes it fail.</summary>
internal sealed class StubModuleLoading(string? address = null)
    : JSRuntimeInvocationHandlerBase<IJSObjectReference>(invocation => invocation.Identifier == "import" && (address is null || address.Equals(invocation.Arguments[0])), isCatchAllHandler: false)
{
    public void Fail() => SetExceptionBase(new JSException("The module did not load."));
}
