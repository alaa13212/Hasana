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
    /// <summary>The query for whether a text, or a Rule in a project template, names the person with the address and id of its parameters.</summary>
    private const string TEXT_QUERY =
        $$"""
        SELECT EXISTS (SELECT 1 FROM ({{WrittenTexts.QUERY}}) texts WHERE body ~* ({0} || '(?!\d)'))
            OR EXISTS (SELECT 1 FROM project_template_parts WHERE jsonb_path_exists(content, '$.**.personId ? (@ == $person)', jsonb_build_object('person', {1}))) AS "Value"
        """;

    /// <summary>Whether anything but an invite refers to the person with <paramref name="personId" />: a row of theirs, the history of a task, a Rule or a text that mentions them, deleted ones too.</summary>
    public static async Task<bool> IsReferredToAsync(this HasanaDbContext db, long personId, CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<bool>(db.RowQuery(), personId).SingleAsync(cancellationToken)
        || await db.TaskActivities.IgnoreQueryFilters().AnyAsync(entry => entry.AssigneeId == personId || (ActivityKindExtensions.GIVING_KINDS.Contains(entry.Kind) && entry.TargetId == personId), cancellationToken)
        || await db.Rules.IgnoreQueryFilters().AnyAsync(rule => rule.Namings.Any(naming => naming.Thing == RuleThing.Person && naming.ThingId == personId), cancellationToken)
        || await db.Database.SqlQueryRaw<bool>(TEXT_QUERY, new MentionLink(MentionKind.Person, personId).ToAddress(), personId).SingleAsync(cancellationToken);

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
