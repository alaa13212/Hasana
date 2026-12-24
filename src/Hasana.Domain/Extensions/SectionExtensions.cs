using Hasana.Domain.Positions;

namespace Hasana.Domain.Extensions;

public static class SectionExtensions
{
    /// <summary>Renames <paramref name="section" /> to <paramref name="name" /> trimmed; false when that is its name already.</summary>
    public static bool Rename<T>(this T section, string name) where T : class, ISection
    {
        string trimmed = name.Trim();
        if (trimmed == section.Name)
            return false;

        section.Name = trimmed;
        return true;
    }
}
