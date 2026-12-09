namespace Hasana.Application.SignIn;

/// <summary>A workspace admin's choice to turn password sign-in on or off.</summary>
public sealed record PasswordSignInSwitch
{
    public bool IsOn { get; set; }
}
