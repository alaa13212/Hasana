namespace Hasana.RemoteService;

/// <summary>A call that failed with no domain exception to show for it: a fault, a refusal by the host, or a broken response.</summary>
public sealed class RemoteServiceException(string message, int statusCode, string? correlationId = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    /// <summary>Finds the fault in the server log; the exception itself never leaves the server outside Development.</summary>
    public string? CorrelationId { get; } = correlationId;

    public int StatusCode { get; } = statusCode;
}
