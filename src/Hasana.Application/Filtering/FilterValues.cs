namespace Hasana.Application.Filtering;

/// <summary>The values a condition takes that are not ids or typed words.</summary>
public static class FilterValues
{
    /// <summary>The person reading, or their teams where a team is asked.</summary>
    public const string ME = "me";

    /// <summary>A flag that is set.</summary>
    public const string YES = "yes";

    /// <summary>A flag that is not set.</summary>
    public const string NO = "no";
}
