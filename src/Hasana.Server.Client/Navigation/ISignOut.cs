namespace Hasana.Server.Client.Navigation;

/// <summary>Ends the session of the person signed in on this browser.</summary>
public interface ISignOut
{
    /// <summary>Raised when signing out would lose texts Hasana does not have yet, so that the person is asked first.</summary>
    event EventHandler? Asked;

    /// <summary>Signs the person out as <see cref="LeaveAsync" /> does, or has them asked first when that loses texts.</summary>
    Task SignOutAsync();

    /// <summary>Signs the person out, removes everything stored on this device, stops push to this browser and opens the sign-in page.</summary>
    Task LeaveAsync();
}
