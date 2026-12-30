namespace Hasana.Application.SignIn;

/// <summary>A provider sign-in that went through.</summary>
/// <param name="AgentReturnAddress">Where the browser goes next when the sign-in approved an agent; null when it started a session.</param>
/// <param name="ReturnPath">The path of the page asked for before a sign-in that started a session; null when none was.</param>
public sealed record FinishedProviderSignIn(string? AgentReturnAddress, string? ReturnPath = null)
{
    /// <summary>The sign-in <paramref name="ticket" /> began, which started a session.</summary>
    public static FinishedProviderSignIn WithSession(ProviderSignInTicket ticket) => new(null, ticket.ReturnPath);

    /// <summary>A sign-in that approved an agent, whose program waits at <paramref name="returnAddress" />.</summary>
    public static FinishedProviderSignIn ForAgent(string returnAddress) => new(returnAddress);
}
