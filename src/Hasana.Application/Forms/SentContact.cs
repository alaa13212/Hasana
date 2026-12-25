namespace Hasana.Application.Forms;

/// <summary>The name and email someone without an account typed, each null or empty when they gave none.</summary>
public sealed record SentContact(string? Name, string? Email);
