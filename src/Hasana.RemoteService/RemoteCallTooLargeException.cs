namespace Hasana.RemoteService;

/// <summary>A call whose arguments are larger than its method takes. A converter may claim it to give the caller a domain exception.</summary>
public sealed class RemoteCallTooLargeException() : Exception("The remote call is too large.");
