namespace Hasana.Server.Client.Components;

/// <summary>One link in <see cref="Breadcrumbs" />; <paramref name="IsTyped" /> when a person typed its text.</summary>
public sealed record Crumb(string Href, string Text, bool IsTyped);
