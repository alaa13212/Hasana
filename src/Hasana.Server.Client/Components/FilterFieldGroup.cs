namespace Hasana.Server.Client.Components;

/// <summary>A heading the filter menu lists fields under, in the order they stand.</summary>
public enum FilterFieldGroup
{
    /// <summary>The fields asked for most.</summary>
    Common,

    /// <summary>The Custom fields.</summary>
    Custom,

    People,

    Dates,

    Reviews,

    /// <summary>What a task says and is tied to.</summary>
    Details,
}
