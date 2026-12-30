using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Components;

/// <summary>What the words of a condition are made with.</summary>
/// <param name="NameOf">What a thing of a type with an id is called.</param>
/// <param name="Calendar">The organisation's working calendar; null while it is read, which leaves dates whole.</param>
public readonly record struct ConditionNaming(Func<FilterValueType, long, string> NameOf, WorkingCalendar? Calendar)
{
    /// <summary>What stands for a name while the names are read.</summary>
    public const string NAME_NOT_READ_YET = "\u2026";

    /// <summary>What a Custom field or option that is gone is called, given its last name; null to go on calling it by that.</summary>
    public Func<string, string>? GoneTextOf { get; init; }

    /// <summary>What a thing of a type with an id is called that is gone, null for one that is there; null to tell of none.</summary>
    public Func<FilterValueType, long, string?>? GoneNameOf { get; init; }

    /// <summary>How whoever fills the Template role with an id is shown; null where no condition names one.</summary>
    public Func<long, ConditionValue>? RoleOf { get; init; }

    /// <summary>Whether a condition that a Rule cannot be saved with, missing what it compares with, is told by its field alone, not as one that any value meets.</summary>
    public bool IsUnansweredByField { get; init; }
}
