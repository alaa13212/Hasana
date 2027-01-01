using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>A value of a field that the filter menu offers, and what picking it makes of a condition on the field.</summary>
/// <param name="Key">What tells the value from the others of its field.</param>
/// <param name="Text">The words that name the value.</param>
public sealed record FilterValueOption(string Key, string Text)
{
    /// <summary>Whether a condition asks for the value.</summary>
    public required Func<FilterCondition, bool> IsIn { get; init; }

    /// <summary>Has a condition ask for the value.</summary>
    public required Action<FilterCondition> PutIn { get; init; }

    /// <summary>Has a condition ask for the value no more; null where only another value takes its place.</summary>
    public Action<FilterCondition>? TakeOut { get; init; }

    /// <summary>Further words that find the value; null for none.</summary>
    public string? OtherWords { get; init; }

    /// <summary>The line of the menu for the value, picked or not.</summary>
    public FilterMenuOption ToMenuOption(bool isOn) => new(Key, Text) { Mark = TakeOut is null ? FilterOptionMark.Radio : FilterOptionMark.Check, IsOn = isOn };

    /// <summary>Has <paramref name="condition" /> ask for the value, or no more when it does and the value can be taken out.</summary>
    public void Turn(FilterCondition condition)
    {
        if (TakeOut is { } takeOut && IsIn(condition))
            takeOut(condition);
        else
            PutIn(condition);
    }
}
