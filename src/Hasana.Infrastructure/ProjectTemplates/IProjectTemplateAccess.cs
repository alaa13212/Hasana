using Hasana.Application.Refusals;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Reads and changes project templates with the caller's rights.</summary>
internal interface IProjectTemplateAccess
{
    /// <summary>The one of <paramref name="templates" /> with <paramref name="templateId" />; refuses with <see cref="Refusal.UnknownProjectTemplate" /> unless the caller may use it.</summary>
    Task<ProjectTemplate> RequireReadAsync(IQueryable<ProjectTemplate> templates, long templateId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, with its team, sections, Custom fields and their options, Tags and roles, not tracked: what the Forms, Rules and Task templates in it name.</summary>
    Task<ProjectTemplate> ReadSetupAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, refusing too with <see cref="Refusal.ProjectTemplateChangeNotAllowed" /> unless the caller works on the owning team's projects.</summary>
    Task<ProjectTemplate> RequireChangeAsync(IQueryable<ProjectTemplate> templates, long templateId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change what the templates of the team with <paramref name="teamId" /> hold beside their settings, which no agent may.</summary>
    Task<bool> CanChangePartsAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Runs <paramref name="decide" /> while holding the row of the template with <paramref name="templateId" />, deleted or not, then saves; it checks no rights.</summary>
    Task HoldAsync(long templateId, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="change" /> on the template with <paramref name="templateId" /> while holding its row, then saves; refuses as <see cref="RequireChangeAsync" />
    ///     does.
    /// </summary>
    Task ChangeAsync(long templateId, Func<ProjectTemplate, Task> change, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeAsync" /> for a change to a Form, a Rule or a Task template in it, which refuses an agent too and leaves the version of the template.</summary>
    Task ChangePartsAsync(long templateId, Func<ProjectTemplate, Task> change, CancellationToken cancellationToken);
}
