namespace Hasana.Domain.Tasks;

/// <summary>The dates of a task waiting in Intake that accepting it chooses between.</summary>
public readonly record struct AcceptDates(DateOnly? Requested, DateOnly? Due, bool IsRepeatCopy)
{
    /// <summary>The Due date an accept sets when it names none: the Requested date, but a Repeat copy keeps the Due date its pattern gave it.</summary>
    public DateOnly? DueDateWhenNoneNamed => IsRepeatCopy ? Due ?? Requested : Requested ?? Due;

    /// <summary>Whether an accept that names no Due date leaves the task without one.</summary>
    public bool IsDueDateNeeded => DueDateWhenNoneNamed is null;
}
