using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Extensions;

public static class ExceptionExtensions
{
    /// <summary>Whether the exception says that a call to Hasana failed or was refused.</summary>
    public static bool IsUnansweredCall(this Exception exception) => exception is HttpRequestException or RemoteServiceException or RefusedException;
}
