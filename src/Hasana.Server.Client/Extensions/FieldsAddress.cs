using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a project's address writes what its tasks show, in its <see cref="ProjectLink.FIELDS_QUERY" /> value: the word for the Tags and the ids of the Custom fields.</summary>
public static class FieldsAddress
{
    /// <summary>The value that shows the Tags alone, as an address without one does.</summary>
    public const string TAGS_ALONE = "tags";

    private const string NOTHING = "none";
    private const char SEPARATOR = '.';

    /// <summary>Whether <paramref name="text" /> leaves the Tags out.</summary>
    public static bool HidesTags(string? text) => !string.IsNullOrEmpty(text) && !text.Split(SEPARATOR).Contains(TAGS_ALONE);

    /// <summary>The ids of the Custom fields <paramref name="text" /> names, in order; anything unknown is passed over.</summary>
    public static List<long> ReadIds(string? text) =>
        (text ?? string.Empty).Split(SEPARATOR).Select(part => long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : 0).Where(id => id > 0).Distinct().Order().ToList();

    /// <summary>The value for what <paramref name="settings" /> show; null for the Tags alone.</summary>
    public static string? Write(SavedViewSettings settings)
    {
        List<string> shown = settings.FieldIds.Distinct().Order().Select(id => id.ToInvariantString()).ToList();
        if (!settings.HasTagsHidden)
            return shown.Count == 0 ? null : string.Join(SEPARATOR, shown.Prepend(TAGS_ALONE));

        return shown.Count == 0 ? NOTHING : string.Join(SEPARATOR, shown);
    }
}
