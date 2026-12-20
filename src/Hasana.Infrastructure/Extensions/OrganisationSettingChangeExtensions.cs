using Hasana.Domain.Organisations;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Extensions;

internal static class OrganisationSettingChangeExtensions
{
    /// <summary>Records each of <paramref name="changes" /> as made by the workspace admin <paramref name="admin" /> at <paramref name="at" />, ready for the change list.</summary>
    public static IReadOnlyList<OrganisationSettingChange> MadeBy(this IEnumerable<OrganisationSettingChange> changes, Person admin, DateTimeOffset at)
    {
        List<OrganisationSettingChange> made = changes.ToList();
        foreach (OrganisationSettingChange change in made)
        {
            change.ChangedById = admin.Id;
            change.ChangedByName = admin.Name;
            change.ChangedAt = at;
        }

        return made;
    }
}
