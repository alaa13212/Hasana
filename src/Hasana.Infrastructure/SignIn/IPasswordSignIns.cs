namespace Hasana.Infrastructure.SignIn;

/// <summary>Decides whose password signs them in while password sign-in is on.</summary>
internal interface IPasswordSignIns
{
    /// <summary>
    ///     Whether the password of the person with <paramref name="personId" /> starts a session and keeps one going: anyone's does while
    ///     teams are managed in Hasana, and while the provider's groups are the Team source only an active workspace admin's, and only
    ///     while the provider fails. The provider is asked once, however often this is.
    /// </summary>
    Task<bool> AreOpenToAsync(long personId, CancellationToken cancellationToken);
}
