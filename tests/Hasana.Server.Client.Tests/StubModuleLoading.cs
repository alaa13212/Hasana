using Bunit;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

/// <summary>The loading of every module a page imports, which waits until the test makes it fail.</summary>
internal sealed class StubModuleLoading() : JSRuntimeInvocationHandlerBase<IJSObjectReference>(invocation => invocation.Identifier == "import", isCatchAllHandler: false)
{
    public void Fail() => SetExceptionBase(new JSException("The module did not load."));
}
