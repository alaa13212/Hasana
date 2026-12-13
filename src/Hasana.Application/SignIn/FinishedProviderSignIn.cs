namespace Hasana.Application.SignIn;

/// <summary>A provider sign-in that went through.</summary>
/// <param name="AgentReturnAddress">Where the browser goes next when the sign-in approved an agent; null when it started a session.</param>
public sealed record FinishedProviderSignIn(string? AgentReturnAddress);
