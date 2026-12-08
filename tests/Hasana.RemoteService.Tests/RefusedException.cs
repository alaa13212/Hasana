namespace Hasana.RemoteService.Tests;

public sealed class RefusedException(string reason) : Exception(reason);
