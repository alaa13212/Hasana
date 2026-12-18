namespace Hasana.Application.Filtering;

/// <summary>How a task's Due date stands against its Requested date.</summary>
public enum DueVersusRequested
{
    DueAfterRequested,

    DueOnOrBeforeRequested,

    NoRequestedDate,
}
