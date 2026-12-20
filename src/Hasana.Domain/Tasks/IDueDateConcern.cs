namespace Hasana.Domain.Tasks;

/// <summary>Who beside its maker a change of a Due date concerns.</summary>
public interface IDueDateConcern
{
    bool ShouldTellRequester { get; }

    bool DidPassRequested { get; }
}
