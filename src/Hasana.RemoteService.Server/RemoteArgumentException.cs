namespace Hasana.RemoteService.Server;

/// <summary>Arguments that are not the ones the method takes: too few, too many, or JSON that does not read as a parameter's type.</summary>
internal sealed class RemoteArgumentException(Exception innerException) : Exception("Invalid remote argument.", innerException);
