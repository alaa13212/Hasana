namespace Hasana.Server.Client.Browser;

/// <summary>The words of a link and the address it opens; an empty address for words that are no link.</summary>
public sealed record LinkText(string Words, string Address);
