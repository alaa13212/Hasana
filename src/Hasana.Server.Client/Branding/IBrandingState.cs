using Hasana.Application.Branding;

namespace Hasana.Server.Client.Branding;

/// <summary>The organisation branding the open page shows.</summary>
public interface IBrandingState
{
    /// <summary>Runs after <see cref="Current" /> changed.</summary>
    event EventHandler? Changed;

    /// <summary>The branding read last; empty until it is read, and on an install not set up.</summary>
    OrganisationBranding Current { get; }

    /// <summary>Reads the branding unless it was already read.</summary>
    Task LoadAsync();

    /// <summary>Reads the branding again and gives the page its colours and icons.</summary>
    Task ReloadAsync();
}
