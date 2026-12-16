namespace Hasana.Server.Client.Extensions;

/// <summary>What names a section in element ids and drop lists.</summary>
public static class SectionKeys
{
    /// <summary>What names the group of items in no section.</summary>
    private const string NO_SECTION = "none";

    /// <summary>The name of the section <paramref name="sectionId" />, or of the group in no section.</summary>
    public static string Of(long? sectionId) => sectionId?.ToString() ?? NO_SECTION;
}
