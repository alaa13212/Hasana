namespace Hasana.Server.Client.Navigation;

/// <summary>How wide the person has the panes that can be widened.</summary>
public interface IPaneWidth
{
    /// <summary>Whether they stand wide, from one task to the next.</summary>
    bool IsExpanded { get; set; }
}
