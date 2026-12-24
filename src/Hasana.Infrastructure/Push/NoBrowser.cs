using Hasana.Application.Push;

namespace Hasana.Infrastructure.Push;

/// <summary>The browser outside any browser request, such as in a background job: none.</summary>
internal sealed class NoBrowser : ICurrentBrowser
{
    public Guid? Key => null;

    public string UserAgent => string.Empty;

    public Guid KeepKey() => throw new InvalidOperationException("Cannot keep a browser's key outside a browser request.");
}
