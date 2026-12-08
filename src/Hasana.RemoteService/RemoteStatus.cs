namespace Hasana.RemoteService;

public enum RemoteStatus
{
    /// <summary>The call returned; the envelope's result holds its value.</summary>
    Ok,

    /// <summary>The call refused with a domain exception a converter knows; the envelope's error holds it.</summary>
    Error,

    /// <summary>The call failed unexpectedly; only a correlation id for the server log reaches the caller.</summary>
    Fault
}
