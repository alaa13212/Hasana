namespace Hasana.RemoteService;

/// <summary>
///     Marks an interface as part of the HTTP API. The generator writes a client proxy for it in the declaring
///     assembly and, in any assembly that references Hasana.RemoteService.Server, an endpoint per method that
///     calls the registered implementation. Callers inject the interface and never know which side they are on.
/// </summary>
[AttributeUsage(AttributeTargets.Interface, Inherited = false)]
public sealed class RemoteServiceAttribute : Attribute;
