namespace Hasana.Domain.SignIn;

/// <summary>How a person signed in to start a session.</summary>
public enum SignInMethod
{
    /// <summary>With a password account: its password, a link that sets one, or the setup page.</summary>
    Password,

    /// <summary>Through the sign-in provider.</summary>
    Provider,

    /// <summary>With an admin sign-in link.</summary>
    AdminSignInLink,
}
