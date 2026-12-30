using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Templates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class TemplateDescriptionHistory(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : ITemplateDescriptionHistory
{
    public async Task<TemplateDescriptionChange?> RecordAsync(TemplateDescriptionEdit edit, CancellationToken cancellationToken)
    {
        (long? projectTemplateId, long? templateTaskId) = (edit.ProjectTemplateId, edit.TemplateTaskId);
        TemplateDescriptionChange? latest = await db.TemplateDescriptionChanges.Where(change => change.ProjectTemplateId == projectTemplateId && change.TemplateTaskId == templateTaskId)
            .OrderByDescending(change => change.At).ThenByDescending(change => change.Id).FirstOrDefaultAsync(cancellationToken);
        Maker maker = actor.RequireMaker();
        DescriptionEditBy made = new(maker, clock.GetUtcNow(), edit.Before, edit.Item.Description, edit.Item.DescriptionVersion);
        switch (DescriptionFolds.Apply(latest, made))
        {
            case DescriptionFold.Extended:
                return latest;
            case DescriptionFold.Cancelled:
                db.TemplateDescriptionChanges.Remove(latest!);
                return null;
        }

        TemplateDescriptionChange added = new()
        {
            ProjectTemplateId = projectTemplateId,
            TemplateTaskId = templateTaskId,
            ActorId = maker.PersonId,
            ActorKind = maker.Kind,
            At = made.At,
            Before = made.Before,
            After = made.After,
            Version = made.Version,
        };
        db.TemplateDescriptionChanges.Add(added);
        return added;
    }
}
