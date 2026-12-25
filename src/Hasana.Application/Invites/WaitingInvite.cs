namespace Hasana.Application.Invites;

/// <summary>An invite not yet accepted.</summary>
/// <param name="IsExpired">Whether it went unused past <paramref name="ExpiresAt" />; it can still be resent.</param>
/// <param name="IsLinkStopped">Whether its link does not work while the person who last sent it is no active workspace admin; it can still be resent.</param>
public sealed record WaitingInvite(long Id, string Name, string Email, DateTimeOffset ExpiresAt, bool IsExpired, bool IsLinkStopped);
