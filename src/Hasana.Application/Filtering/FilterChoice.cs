using System.Linq.Expressions;
using Hasana.Application.Portfolios;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Teams;

namespace Hasana.Application.Filtering;

/// <summary>A team, project, section or Form a condition can name, a team a Rule can name, or a team or section a Form can send to.</summary>
public sealed record FilterChoice(long Id, string Name) : INamed
{
    /// <summary>The choice of a team, as the database reads it.</summary>
    public static readonly Expression<Func<Team, FilterChoice>> FROM_TEAM = team => new FilterChoice(team.Id, team.Name) { IsRetired = team.RetiredAt != null };

    /// <summary>The choice of a project, as the database reads it.</summary>
    public static readonly Expression<Func<Project, FilterChoice>> FROM_PROJECT = project => new FilterChoice(project.Id, project.Name) { IsArchived = project.IsArchived };

    /// <summary>Whether it is a team that is retired, which is named where it was picked and offered nowhere.</summary>
    public bool IsRetired { get; init; }

    /// <summary>Whether it is a project that is archived, which is named where it was picked and offered nowhere.</summary>
    public bool IsArchived { get; init; }

    /// <summary>The choice of an item, as the database reads it.</summary>
    public static Expression<Func<TItem, FilterChoice>> FromItem<TItem>() where TItem : class, INamed => item => new FilterChoice(item.Id, item.Name);

    /// <summary>The choice of <paramref name="item" />, called <paramref name="name" />.</summary>
    public static FilterChoice Of(INamed item, string name) => new(item.Id, name);

    /// <summary>The choice of <paramref name="item" />.</summary>
    public static FilterChoice From(INamed item) => new(item.Id, item.Name);

    /// <summary>The Forms of <paramref name="template" />, read with them, by the ids its Rules and views name them by.</summary>
    public static IReadOnlyList<FilterChoice> FormsOf(ProjectTemplate template) =>
        template.Parts.Where(part => part.Kind == ProjectTemplatePartKind.Form).OrderBy(part => part.Position).Select(part => new FilterChoice(part.FormId, part.Name)).ToList();

    /// <summary>The choice of <paramref name="team" />.</summary>
    public static FilterChoice OfTeam(TeamSummary team) => new(team.Id, team.Name) { IsRetired = team.IsRetired };

    /// <summary>The choice of the owning team of <paramref name="project" />.</summary>
    public static FilterChoice OfOwningTeam(PortfolioProjectRow project) => new(project.TeamId, project.TeamName);
}
