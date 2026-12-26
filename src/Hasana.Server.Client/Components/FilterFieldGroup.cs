namespace Hasana.Server.Client.Components;

/// <summary>A heading the filter menu lists fields under, in the order they stand.</summary>
public enum FilterFieldGroup
{
    /// <summary>The fields asked for most.</summary>
    Common,

    People,

    Dates,

    Reviews,

    /// <summary>What a task says and is tied to.</summary>
    Details,

    /// <summary>The Custom fields.</summary>
    Custom,
}
