namespace Hasana.Application.SignIn;

/// <summary>What the person does next with the password a reset link or an invite set.</summary>
public enum SavedPassword
{
    /// <summary>The person goes on with the session they have here.</summary>
    ForSessionHere,

    /// <summary>The person signs in through the sign-in provider, their password starting no session now.</summary>
    ForProvider,

    /// <summary>The person has no session here and signs in with the password and their authenticator code.</summary>
    ForSignInWithCode,
}
