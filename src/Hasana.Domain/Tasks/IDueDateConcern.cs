namespace Hasana.Domain.Tasks;

/// <summary>Who beside its maker a change of a Due date concerns.</summary>
public interface IDueDateConcern
{
    /// <summary>How the Due date moved.</summary>
    DateMove Due { get; }

    bool ShouldTellRequester { get; }

    bool DidPassRequested { get; }
}
