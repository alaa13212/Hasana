using Hasana.Application.Localisation;
using Hasana.Application.Rules;
using Hasana.Domain.Comments;
using Hasana.Domain.Names;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ProjectTemplates;

internal sealed class TemplateRuleNames(HasanaDbContext db, IPageLanguage pageLanguage) : ITemplateRuleNames
{
    public async Task HideProjectsAsync(IReadOnlyCollection<RuleForm> rules, CancellationToken cancellationToken)
    {
        Dictionary<RuleForm, HashSet<long>> named = rules.ToDictionary(rule => rule, rule => ProjectsIn(rule, cancellationToken));
        long[] projectIds = named.Values.SelectMany(ids => ids).Distinct().ToArray();
        if (projectIds.Length == 0)
            return;

        ILookup<long, string> projects = await ReadHiddenAsync(projectIds, cancellationToken);
        if (projects.Count == 0)
            return;

        ILookup<long, string> sections = await ReadSectionsAsync(rules, cancellationToken);
        string general = TemplateRuleStrings.AProject(pageLanguage);
        foreach ((RuleForm rule, HashSet<long> ids) in named)
        {
            IEnumerable<HiddenName> hidden = ids.SelectMany(id => projects[id].SelectMany(project => WordsFor(project, SectionsOf(rule, id).SelectMany(sectionId => sections[sectionId]))));
            rule.Name = hidden.OrderByDescending(item => item.Words.Length).Aggregate(rule.Name, (name, item) => item.ReplaceIn(name, general)).CutTo(DisplayName.MAX_LENGTH);
        }
    }

    /// <summary>The ids of the projects the conditions, actions and comments of <paramref name="rule" /> name.</summary>
    private static HashSet<long> ProjectsIn(RuleForm rule, CancellationToken cancellationToken) =>
    [
        .. rule.ProjectIds(),
        .. rule.AllActions.SelectMany(action => action.Comment.Mentions(cancellationToken)).Where(mention => mention.Kind == MentionKind.Project).Select(mention => mention.Id),
    ];

    private static IEnumerable<long> SectionsOf(RuleForm rule, long projectId) => rule.AllActions.Where(action => action.ProjectId == projectId).Select(action => action.SectionId).OfType<long>();

    /// <summary>The words that hold the name of <paramref name="project" />: with one of <paramref name="sections" />, within a sentence and alone.</summary>
    private static IEnumerable<HiddenName> WordsFor(string project, IEnumerable<string> sections) =>
    [
        .. sections.SelectMany(section => TemplateRuleStrings.SectionOfNamedProject(project, section).Select(words => new HiddenName(words, section))),
        .. TemplateRuleStrings.NamedProject(project).Select(words => new HiddenName(words, project)),
        new HiddenName(project, project),
    ];

    /// <summary>The names of those of the projects with <paramref name="ids" /> that are not Public, deleted and purged ones among them, by their ids.</summary>
    private async Task<ILookup<long, string>> ReadHiddenAsync(long[] ids, CancellationToken cancellationToken)
    {
        var projects = await db.Projects.IgnoreQueryFilters().Where(project => ids.Contains(project.Id) && project.Visibility != ItemVisibility.Public)
            .Select(project => new { project.Id, project.Name }).ToListAsync(cancellationToken);
        IQueryable<long> purged = db.RuleGoneProjects.Where(project => project.Visibility != ItemVisibility.Public).Select(project => project.ProjectId);
        var gone = await db.RuleGoneNames.Where(name => name.Thing == RuleThing.Project && ids.Contains(name.ThingId) && purged.Contains(name.ThingId))
            .Select(name => new { Id = name.ThingId, name.Name }).ToListAsync(cancellationToken);
        return projects.Concat(gone).ToLookup(project => project.Id, project => project.Name);
    }

    /// <summary>The names of the sections the actions of <paramref name="rules" /> name, removed ones among them, by their ids.</summary>
    private async Task<ILookup<long, string>> ReadSectionsAsync(IReadOnlyCollection<RuleForm> rules, CancellationToken cancellationToken)
    {
        long[] ids = rules.SelectMany(rule => rule.AllActions).Select(action => action.SectionId).OfType<long>().Distinct().ToArray();
        var sections = await db.Sections.Where(section => ids.Contains(section.Id)).Select(section => new { section.Id, section.Name }).ToListAsync(cancellationToken);
        var gone = await db.RuleGoneNames.Where(name => name.Thing == RuleThing.Section && ids.Contains(name.ThingId)).Select(name => new { Id = name.ThingId, name.Name }).ToListAsync(cancellationToken);
        return sections.Concat(gone).ToLookup(section => section.Id, section => section.Name);
    }
}
