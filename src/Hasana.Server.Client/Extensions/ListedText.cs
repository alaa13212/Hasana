namespace Hasana.Server.Client.Extensions;

/// <summary>Texts people typed, such as names, set into interface words as a list.</summary>
public sealed record ListedText(IEnumerable<string> Texts);
