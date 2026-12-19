namespace Hasana.Infrastructure.Import;

/// <summary>Thrown when a load is no longer running, so nothing more of it may be added.</summary>
internal sealed class ImportEndedException : Exception;
