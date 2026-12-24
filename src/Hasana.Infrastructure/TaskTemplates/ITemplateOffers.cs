using Hasana.Application.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Reads what the caller may use of what Task templates name.</summary>
internal interface ITemplateOffers
{
    /// <summary>What the caller may read and use of what <paramref name="ids" /> name, in the same queries however many there are.</summary>
    Task<TemplateOffer> ReadAsync(TemplatePartIds ids, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="people" /> who are active, and no Guests, in the team named with them.</summary>
    Task<IReadOnlySet<TemplateAssignee>> ReadAssignableAsync(IReadOnlyList<TemplateAssignee> people, CancellationToken cancellationToken);
}
