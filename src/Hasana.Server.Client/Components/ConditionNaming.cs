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

    /// <summary>What stands for a Custom field or option that is gone; null to go on calling it by its last name.</summary>
    public string? Gone { get; init; }
}
