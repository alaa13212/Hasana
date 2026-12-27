namespace Hasana.Server.Client.Components;

/// <summary>A change <paramref name="Make" /> makes to what is kept under <paramref name="Key" />, which something else sends as <paramref name="Sending" />.</summary>
public sealed record KeptChange<T>(object Key, Func<T, T> Make, Task Sending) where T : class;
