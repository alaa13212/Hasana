namespace Hasana.Application.Forms;

/// <summary>The internet connection the current request comes from; on the server only, never called over HTTP.</summary>
public interface IVisitorConnection
{
    /// <summary>The connection's address, the same for every address of one IPv6 connection.</summary>
    string Address { get; }

    /// <summary>Counts one more read of a Public form, or of what sending one needs, by the connection; false when it reads too much for now.</summary>
    bool TryRead();
}
