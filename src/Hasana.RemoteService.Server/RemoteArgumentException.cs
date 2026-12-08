namespace Hasana.RemoteService.Server;

/// <summary>An argument whose JSON does not read as its parameter's type.</summary>
internal sealed class RemoteArgumentException(Exception innerException) : Exception("Invalid remote argument.", innerException);
