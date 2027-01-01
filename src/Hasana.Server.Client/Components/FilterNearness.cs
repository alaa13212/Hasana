namespace Hasana.Server.Client.Components;

/// <summary>How near the words typed a finding is, the nearest first.</summary>
public enum FilterNearness
{
    /// <summary>A value called just that.</summary>
    SameValue,

    /// <summary>A value of a field that the words name too.</summary>
    NamedValue,

    /// <summary>A field with a name that starts with the words.</summary>
    NamedField,

    /// <summary>A field with the words elsewhere in its name.</summary>
    LikeField,

    /// <summary>A value with the words in its name.</summary>
    LikeValue,
}
