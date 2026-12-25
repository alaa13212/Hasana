namespace Hasana.Infrastructure.SignIn;

/// <summary>Decides whose password signs them in while password sign-in is on.</summary>
internal interface IPasswordSignIns
{
    /// <summary>
    ///     Whether the person's password starts a session at <paramref name="sessionVersion" /> and keeps one going: anyone's while teams are managed
    ///     in Hasana, else only an active workspace admin's while the provider fails. The provider is asked once, and who the person is and whether
    ///     password sign-in is on are read again after its answer.
    /// </summary>
    Task<bool> AreOpenToAsync(long personId, int sessionVersion, CancellationToken cancellationToken);
}
