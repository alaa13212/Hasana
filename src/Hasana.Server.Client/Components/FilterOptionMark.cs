namespace Hasana.Server.Client.Components;

/// <summary>What stands before a line of the filter menu to show whether it is picked.</summary>
public enum FilterOptionMark
{
    None,

    /// <summary>A checkbox, where several may be picked.</summary>
    Check,

    /// <summary>A radio button, where one may be picked.</summary>
    Radio,
}
