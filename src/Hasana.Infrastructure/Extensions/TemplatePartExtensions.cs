using System.Text.Json;
using Hasana.Domain.Comments;
using Hasana.Domain.ProjectTemplates;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads and writes what the Forms and Rules in project templates hold.</summary>
internal static class TemplatePartExtensions
{
    /// <summary>What <paramref name="part" /> holds: the content of a Form, or what a Rule does.</summary>
    public static T Read<T>(this ProjectTemplatePart part) => JsonSerializer.Deserialize<T>(part.Content, RemoteJson.OPTIONS)!;

    /// <summary>What a part holds that <see cref="Read{T}" /> reads as <paramref name="content" />.</summary>
    public static string ToPartContent<T>(this T content) where T : class => JsonSerializer.Serialize(content, RemoteJson.OPTIONS);

    /// <summary>The Forms of project templates that send to the team with <paramref name="teamId" />.</summary>
    public static IQueryable<ProjectTemplatePart> TemplateFormsSendingTo(this HasanaDbContext db, long teamId) => db.ProjectTemplateParts
        .FromSql($"SELECT * FROM project_template_parts WHERE jsonb_path_exists(content, '$.target.teamId ? (@ == $team)', jsonb_build_object('team', {teamId}))")
        .Where(part => part.Kind == ProjectTemplatePartKind.Form);

    /// <summary>
    ///     The Rules of project templates that hold the id of <paramref name="named" />, a person or a team, where one may be named: in their trigger or actions, among the values of a condition,
    ///     or in a comment that mentions one.
    /// </summary>
    public static IQueryable<ProjectTemplatePart> TemplateRulesThatMayName(this HasanaDbContext db, MentionLink named)
    {
        string idPath = $"$.**.{MentionLink.AddressNameOf(named.Kind)}Id ? (@ == $id)";
        return db.ProjectTemplateParts
            .FromSql($"""
                SELECT * FROM project_template_parts
                WHERE jsonb_path_exists(content, {idPath}::jsonpath, jsonb_build_object('id', {named.Id}))
                    OR jsonb_path_exists(content, '$.**.actions[*].followerIds[*] ? (@ == $id)', jsonb_build_object('id', {named.Id}))
                    OR jsonb_path_exists(content, '$.**.conditions.**.values[*] ? (@ == $id)', jsonb_build_object('id', {named.Id}::text))
                    OR jsonb_path_exists(content, '$.**.actions[*].expected[*].approver ? (@.id == $id)', jsonb_build_object('id', {named.Id}))
                    OR strpos(lower(content ->> 'actions'), {named.ToAddress()}) > 0
                    OR strpos(lower(content ->> 'branches'), {named.ToAddress()}) > 0
                """)
            .Where(part => part.Kind == ProjectTemplatePartKind.Rule);
    }
}
