using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>The connection of a process that answers no requests.</summary>
internal sealed class NoVisitorConnection : IVisitorConnection
{
    private const string NO_REQUEST = "A visitor's connection exists only inside an HTTP request.";

    public string Address => throw new InvalidOperationException(NO_REQUEST);

    public bool TryRead() => throw new InvalidOperationException(NO_REQUEST);

    public bool TryUpload() => throw new InvalidOperationException(NO_REQUEST);
}
