namespace Hasana.Server.Client.Extensions;

/// <summary>The words of an option that starts with a name a person typed: the key of the words, whose <c>{0}</c> is <paramref name="Name" />.</summary>
public readonly record struct OptionWords(string Key, string Name);
