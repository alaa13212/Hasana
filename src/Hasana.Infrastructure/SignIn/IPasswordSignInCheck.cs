using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Whether Hasana passwords sign people in to this install.</summary>
internal interface IPasswordSignInCheck
{
    /// <summary>Refuses with <see cref="Refusal.PasswordSignInOff" /> while a workspace admin has turned password sign-in off.</summary>
    Task RequireOnAsync(CancellationToken cancellationToken);
}
