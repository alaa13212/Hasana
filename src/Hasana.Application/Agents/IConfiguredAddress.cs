namespace Hasana.Application.Agents;

/// <summary>The address whoever runs the install set for Hasana; on the server only, never called over HTTP.</summary>
public interface IConfiguredAddress
{
    /// <summary>The address without a trailing slash, such as https://hasana.alnoor.example; null when none is set.</summary>
    string? Root { get; }

    /// <summary>Whether an address is set and it is an https one.</summary>
    bool IsHttps { get; }
}
