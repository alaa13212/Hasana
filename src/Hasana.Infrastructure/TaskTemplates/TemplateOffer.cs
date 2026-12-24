using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>What the caller may read and use of the projects, custom fields, tags and people that a Task template names.</summary>
internal sealed class TemplateOffer
{
    /// <summary>The projects the caller may read, by id: those named, those of the fields and those that list a tag.</summary>
    public required IReadOnlyDictionary<long, Project> ReadableProjects { get; init; }

    /// <summary>The ids of the teams whose projects the caller works on.</summary>
    public required IReadOnlySet<long> WorkedTeamIds { get; init; }

    /// <summary>The custom fields named, with their options, by id.</summary>
    public required IReadOnlyDictionary<long, CustomField> Fields { get; init; }

    /// <summary>The ids of the projects that list each tag, by its id.</summary>
    public required ILookup<long, long> TagListings { get; init; }

    /// <summary>The ids of the people named who are not deactivated.</summary>
    public required IReadOnlySet<long> ActivePersonIds { get; init; }

    public bool IsReadable(long projectId) => ReadableProjects.ContainsKey(projectId);

    /// <summary>Whether the caller may add tasks to the project with <paramref name="projectId" />.</summary>
    public bool CanAddTo(long projectId) => ReadableProjects.TryGetValue(projectId, out Project? project) && WorkedTeamIds.Contains(project.TeamId);

    /// <summary>Whether one of <paramref name="projectIds" /> lists the field with <paramref name="fieldId" />.</summary>
    public bool IsFieldListed(long fieldId, IReadOnlySet<long> projectIds) => Fields.TryGetValue(fieldId, out CustomField? field) && !field.IsOffList && projectIds.Contains(field.ProjectId);

    /// <summary>Whether one of <paramref name="projectIds" /> lists the tag with <paramref name="tagId" />.</summary>
    public bool IsTagListed(long tagId, IReadOnlySet<long> projectIds) => TagListings[tagId].Any(projectIds.Contains);

    /// <summary>Whether the caller may read the field with <paramref name="fieldId" />, as its project.</summary>
    public bool IsFieldReadable(long fieldId) => Fields.TryGetValue(fieldId, out CustomField? field) && IsReadable(field.ProjectId);

    /// <summary>Whether the caller may read the tag with <paramref name="tagId" />: no project lists it, or one they may read does.</summary>
    public bool IsTagReadable(long tagId) => !TagListings[tagId].Any() || TagListings[tagId].Any(IsReadable);
}
