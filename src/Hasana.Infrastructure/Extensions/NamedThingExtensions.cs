using Hasana.Application.Filtering;
using Hasana.Domain;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reaches the people, teams, projects, portfolios, sections, tags, tasks and Forms a search names.</summary>
internal static class NamedThingExtensions
{
    /// <summary>
    ///     The things of <paramref name="type" /> there are, those <paramref name="bounds" /> leave out gone: deactivated people, projects, portfolios, sections, tags and tasks the scope may not read,
    ///     Forms <see cref="Form.IsNamedTo" /> hides from it, and, when the bounds name a project, the sections and tags outside it, and the tasks outside it unless they may be anywhere. An empty list for a type that is not named.
    /// </summary>
    public static IQueryable<NamedThing> NamedThings(this HasanaDbContext db, FilterValueType type, ThingBounds bounds)
    {
        IQueryable<Project> projects = bounds.Scope is { } scope ? db.Projects.Where(scope.Projects) : db.Projects;
        long? inProject = bounds.ProjectId;
        bool isTaskAnywhere = bounds.IsTaskAnywhere;
        IQueryable<long> readable = projects.Where(project => inProject == null || project.Id == inProject).Select(project => project.Id);
        return type switch
        {
            FilterValueType.Person => db.People.Where(person => person.DeactivatedAt == null).Select(person => new NamedThing { Id = person.Id, Name = person.Name, Detail = person.Email, SearchText = person.SearchText }),
            FilterValueType.Team => db.Teams.Select(team => new NamedThing { Id = team.Id, Name = team.Name, Detail = null, SearchText = team.SearchText }),
            FilterValueType.Project => projects.Select(project => new NamedThing { Id = project.Id, Name = project.Name, Detail = null, SearchText = project.SearchText }),
            FilterValueType.Portfolio => (bounds.Scope is { } holder ? db.Portfolios.Where(holder.Portfolios) : db.Portfolios).Select(portfolio => new NamedThing { Id = portfolio.Id, Name = portfolio.Name, Detail = null, SearchText = portfolio.SearchText }),
            FilterValueType.Section => db.Sections.Where(section => readable.Contains(section.ProjectId)).Select(section => new NamedThing { Id = section.Id, Name = section.Name, Detail = section.Project.Name, SearchText = string.Empty }),
            FilterValueType.Tag => db.Tags.Where(tag => tag.Listings.Any(listing => readable.Contains(listing.ProjectId))).Select(tag => new NamedThing { Id = tag.Id, Name = tag.Name, Detail = null, SearchText = string.Empty }),
            FilterValueType.Task => (bounds.Scope is { } reader ? db.Tasks.Where(reader.Tasks) : db.Tasks).Where(task => inProject == null || isTaskAnywhere || task.ProjectId == inProject)
                .Select(task => new NamedThing { Id = task.Id, Name = task.Name, Detail = null, SearchText = task.NameSearchText }),
            FilterValueType.Form => (bounds.Scope is { } named ? db.Forms.Where(Form.IsNamedTo(named)) : db.Forms)
                .Select(form => new NamedThing { Id = form.Id, Name = form.Name, Detail = form.Project.Team.Name, SearchText = form.SearchText }),
            _ => Enumerable.Empty<NamedThing>().AsQueryable(),
        };
    }
}

/// <summary>A person, team, project, portfolio, section, tag, task or Form: its id and name, a detail and the text a search matches it by.</summary>
internal sealed class NamedThing : INamed
{
    public long Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>What tells the thing from others of its name: a person's email, a section's project, the team that owns a Form's project; null for none.</summary>
    public string? Detail { get; init; }

    public string SearchText { get; init; } = string.Empty;
}

/// <summary>What <see cref="NamedThingExtensions.NamedThings" /> leaves out: what <c>Scope</c> may not read, when there is one, and what lies outside <c>ProjectId</c>, when there is one.</summary>
internal readonly record struct ThingBounds(ReadScope? Scope, long? ProjectId)
{
    /// <summary>Whether tasks outside <c>ProjectId</c> stay in, as for a person's own filter: a Related task may be in any project.</summary>
    public bool IsTaskAnywhere { get; init; }
}
