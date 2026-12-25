namespace Hasana.Application.Agents;

/// <summary>The address whoever runs the install set for Hasana; on the server only, never called over HTTP.</summary>
public interface IConfiguredAddress
{
    /// <summary>The address without a trailing slash, such as https://hasana.alnoor.example; null when none is set.</summary>
    string? Root { get; }

    /// <summary>Every address set, <see cref="Root" /> first: emails may link to another one than people open; empty when none is set.</summary>
    IReadOnlyList<string> Roots { get; }

    /// <summary>Whether an address is set and it is an https one.</summary>
    bool IsHttps { get; }
}
