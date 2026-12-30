using Hasana.Domain.Organisations;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Organisations;

/// <summary>The organisation's change list, as services add to it.</summary>
internal interface IChangeList
{
    /// <summary>Adds <paramref name="change" /> to the context, unsaved, as made now by <paramref name="admin" />.</summary>
    void Add(Person admin, OrganisationSettingChange change);
}
