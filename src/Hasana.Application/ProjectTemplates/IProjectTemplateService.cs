using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.RemoteService;

namespace Hasana.Application.ProjectTemplates;

/// <summary>
///     Project templates: whoever works on a team's projects makes, changes and deletes its templates. Everyone reads and uses a Public one, and only
///     whoever may change it a Private one, a workspace admin among everyone else. No project made from one keeps a tie to it, and nothing of a template is
///     recorded in any activity.
/// </summary>
[RemoteService]
public interface IProjectTemplateService
{
    /// <summary>Every project template the caller may use, ordered by name.</summary>
    Task<IReadOnlyList<ProjectTemplateSummary>> GetTemplatesAsync(CancellationToken cancellationToken);

    /// <summary>The project templates of the team with <paramref name="teamId" /> that the caller may use, ordered by name.</summary>
    Task<IReadOnlyList<ProjectTemplateSummary>> GetTeamTemplatesAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>A project template with everything it holds; refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<ProjectTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a project template that holds only the settings a new project of its kind starts with, and answers its id; refuses with <see cref="Refusal.UnknownTeam" />, with <see cref="Refusal.TeamRetired" /> and with
    ///     <see cref="Refusal.ProjectTemplateChangeNotAllowed" /> unless the caller works on the team's projects.
    /// </summary>
    Task<long> CreateTemplateAsync(NewProjectTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a project template of a project's setup, without its tasks, dates, Key resources, attached files or history, and answers its id. Its review rules come along when the template's
    ///     team is the project's or below it, or the caller may set them there. Refuses as
    ///     <see cref="CreateTemplateAsync" /> does, with <see cref="Refusal.UnknownProject" /> for a project the caller may not read and with <see cref="Refusal.TooManyTemplateFields" />; a Dropdown keeps all its options.
    /// </summary>
    Task<long> SaveProjectAsTemplateAsync(ProjectAsTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces what a project template holds but its description, and changes no project; refuses as <see cref="DeleteTemplateAsync" /> does, with <see cref="Refusal.ProjectTemplateSavedMeanwhile" />
    ///     when the template is at another version than the form names, with <see cref="Refusal.TooManyTemplateFields" /> or <see cref="Refusal.TooManyFieldOptions" /> when it adds past a limit, and with <see cref="Refusal.UnknownPerson" /> and <see cref="Refusal.UnknownPortfolio" /> for a
    ///     deactivated person or an unreadable portfolio it adds; one the caller read in the template and that has gone from it since is left out instead.
    /// </summary>
    Task ChangeTemplateAsync(ProjectTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces the description of a project template, whatever it says now, and leaves the version that <see cref="ChangeTemplateAsync" /> names; refuses as
    ///     <see cref="DeleteTemplateAsync" /> does.
    /// </summary>
    Task<SavedDescription> DescribeTemplateAsync(ProjectTemplateDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>The review rules of a project template, and whether the caller may change them; refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<ProjectReviewRules> GetReviewRulesAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces the review rules of a project template; refuses as <see cref="DeleteTemplateAsync" /> does, with <see cref="Refusal.ReviewRulesNotAllowed" /> unless the caller leads the owning
    ///     team or a team above it, with <see cref="Refusal.UnknownPerson" /> for a required reviewer nobody is, and with a <see cref="PeopleRefusedException" /> naming those it adds who may not review the
    ///     team's work.
    /// </summary>
    Task SetReviewRulesAsync(TemplateReviewRulesForm form, CancellationToken cancellationToken);

    /// <summary>The people who may review the work of the template's team, by name, for whoever may change its review rules; nobody for others. Refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<IReadOnlyList<PersonSummary>> GetReviewerCandidatesAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a project template with its Task templates, leaving the projects made from it as they are; refuses with <see cref="Refusal.UnknownProjectTemplate" /> and with
    ///     <see cref="Refusal.ProjectTemplateChangeNotAllowed" /> unless the caller is a person who works on the owning team's projects.
    /// </summary>
    Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a project from a project template, tells its owner and members, and answers what was left out. Refuses with <see cref="Refusal.UnknownTemplateRole" />
    ///     for a role that is not of the template, with <see cref="Refusal.InvalidTemplateRoleFill" /> for whoever cannot fill one, with
    ///     <see cref="Refusal.UnknownProjectTemplate" />, with <see cref="Refusal.TooManyCustomFields" /> and as making a project, naming its Project owner and setting its dates do.
    /// </summary>
    Task<ProjectFromTemplate> CreateProjectAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The people who may be the Project owner of a new project of the team with <paramref name="teamId" />, by name; refuses with <see cref="Refusal.UnknownTeam" /> and with
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the team's projects.
    /// </summary>
    Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long teamId, CancellationToken cancellationToken);
}
