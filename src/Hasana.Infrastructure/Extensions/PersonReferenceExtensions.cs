using Hasana.Application.Rules;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Invites;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds what refers to a person.</summary>
internal static class PersonReferenceExtensions
{
    /// <summary>The query for whether a text, or one from before a change of it, names the item with the address of its parameter.</summary>
    private const string TEXT_QUERY = $$"""SELECT EXISTS (SELECT 1 FROM ({{WrittenTexts.QUERY_WITH_HISTORY}}) texts WHERE body ~* ({0} || '(?!\d)')) AS "Value" """;

    /// <summary>
    ///     Whether anything but an invite refers to the person with <paramref name="personId" />: a row of theirs, the history of a task, a Rule of a project, an Intake, a person or a project
    ///     template, or a text that mentions them now or did before a change its history keeps, deleted ones too.
    /// </summary>
    public static async Task<bool> IsReferredToAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken)
    {
        MentionLink person = new(MentionKind.Person, personId);
        return await db.Database.SqlQueryRaw<bool>(db.RowQuery(), personId).SingleAsync(cancellationToken)
               || await db.TaskActivities.IgnoreQueryFilters()
                   .AnyAsync(entry => entry.AssigneeId == personId || (ActivityKindExtensions.PERSON_KINDS.Contains(entry.Kind) && entry.TargetId == personId), cancellationToken)
               || await db.Rules.IgnoreQueryFilters().AnyAsync(rule => rule.Namings.Any(naming => naming.Thing == RuleThing.Person && naming.ThingId == personId), cancellationToken)
               || (await db.TemplateRulesThatMayName(person).AsNoTracking().ToListAsync(cancellationToken)).Exists(part => part.Read<RuleForm>().NamedPersonIds().Contains(personId))
               || await db.Database.SqlQueryRaw<bool>(TEXT_QUERY, person.ToAddress()).SingleAsync(cancellationToken);
    }

    /// <summary>The query for whether a row has the person with the id of its parameter in a foreign key, but for the invites they got.</summary>
    private static string RowQuery(this HasanaDbContext db)
    {
        ISqlGenerationHelper sql = db.GetService<ISqlGenerationHelper>();
        IEnumerable<string> rows = db.Model.FindEntityType(typeof(Person))!.GetReferencingForeignKeys()
            .Where(key => key.DeclaringEntityType.ClrType != typeof(Invite) || key.Properties[0].Name != nameof(Invite.PersonId))
            .Select(key => (Table: StoreObjectIdentifier.Create(key.DeclaringEntityType, StoreObjectType.Table), Property: key.Properties[0]))
            .Where(key => key.Table is not null)
            .Select(key => $"EXISTS (SELECT 1 FROM {sql.DelimitIdentifier(key.Table!.Value.Name, key.Table.Value.Schema)} WHERE {sql.DelimitIdentifier(key.Property.GetColumnName(key.Table.Value)!)} = {{0}})")
            .Distinct();
        return $"SELECT {string.Join(" OR ", rows)} AS \"Value\"";
    }
}
