using Hasana.Application.TaskTemplates;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Reads what the caller may use of what Task templates name.</summary>
internal interface ITemplateOffers
{
    /// <summary>
    ///     What the caller may read and use of what <paramref name="ids" /> name, in the same queries however many there are, and of <paramref name="own" />, the project template a Task template
    ///     belongs to, read with its setup and standing for the project that will be made from it; null for none.
    /// </summary>
    Task<TemplateOffer> ReadAsync(TemplatePartIds ids, ProjectTemplate? own, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="people" /> who are active, and no Guests, in the team named with them.</summary>
    Task<IReadOnlySet<TemplateAssignee>> ReadAssignableAsync(IReadOnlyList<TemplateAssignee> people, CancellationToken cancellationToken);
}
