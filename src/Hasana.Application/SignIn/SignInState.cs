namespace Hasana.Application.SignIn;

/// <param name="IsSetUp">Whether the Setup page has run; false only on a fresh install.</param>
/// <param name="Person">The person this browser's session belongs to, or null when it has none.</param>
public sealed record SignInState(bool IsSetUp, SignedInPerson? Person);
