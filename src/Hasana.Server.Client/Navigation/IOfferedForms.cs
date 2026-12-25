namespace Hasana.Server.Client.Navigation;

/// <summary>Whether the navigation leads to the page of every team's Offered forms.</summary>
public interface IOfferedForms
{
    /// <summary>How long a read may take before what was read before is kept.</summary>
    static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    /// <summary>Runs after <see cref="HasAny" /> changed.</summary>
    event EventHandler? Changed;

    /// <summary>Whether any team offered an open Form when this was read last.</summary>
    bool HasAny { get; }

    /// <summary>Reads again whether any team offers an open Form; keeps what was read before when that fails or takes too long.</summary>
    Task LoadAsync();
}
