namespace Hasana.Server.Client.Navigation;

/// <summary>Ends the session of the person signed in on this browser.</summary>
public interface ISignOut
{
    /// <summary>Signs the person out, stops push to this browser and opens the sign-in page.</summary>
    Task SignOutAsync();
}
