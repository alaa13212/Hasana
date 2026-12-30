using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

[RemoteService]
public interface IProjectService
{
    /// <summary>Every project the person may read, ordered by name.</summary>
    Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(CancellationToken cancellationToken);

    /// <summary>Every project the person may read that is not archived, ordered by name: what the side navigation, the team page and project pickers offer.</summary>
    Task<IReadOnlyList<ProjectSummary>> GetActiveProjectsAsync(CancellationToken cancellationToken);

    /// <summary>The projects of <see cref="GetActiveProjectsAsync" /> whose team takes work and has the caller work on its projects, which lets them add tasks there.</summary>
    Task<IReadOnlyList<ProjectSummary>> GetWorkedProjectsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Creates a project owned by a team, with the caller as its Project owner, and answers its id. Whoever works on the team's projects may; anyone else is
    ///     refused with <see cref="Refusal.ProjectChangeNotAllowed" />, and a person it is shared with who is not active with
    ///     <see cref="Refusal.UnknownPerson" />.
    /// </summary>
    Task<long> CreateProjectAsync(NewProjectForm form, CancellationToken cancellationToken);

    /// <summary>Renames a project, recording it in its Project activity, under the same rule as <see cref="CreateProjectAsync" />; a name it already has changes nothing.</summary>
    Task RenameAsync(ProjectNameForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Hands a project to another team, clearing a Project owner who does not work on that team's projects. The caller needs the right of <see cref="CreateProjectAsync" /> in both; refuses with
    ///     <see cref="Refusal.UnknownTeam" /> and <see cref="Refusal.TeamRetired" />, and with an <see cref="UnconfirmedStandingLossException" /> while <see cref="ProjectTeamForm.Losses" /> misses
    ///     someone who can no longer read the project and so loses their Project role or required review.
    /// </summary>
    Task SetTeamAsync(ProjectTeamForm form, CancellationToken cancellationToken);

    /// <summary>Who would lose their Project role or required review if the project went to the team, ordered by name, under the same rule as <see cref="SetTeamAsync" />.</summary>
    Task<IReadOnlyList<StandingLoss>> GetTeamChangeLossesAsync(long projectId, long teamId, CancellationToken cancellationToken);

    /// <summary>A project's List view; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectDetail> GetProjectAsync(ProjectQuery query, CancellationToken cancellationToken);

    /// <summary>What the project's settings page shows; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectSettings> GetProjectSettingsAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Adds a section after the project's last one and answers its id, under the same rule as <see cref="CreateProjectAsync" />.</summary>
    Task<long> AddSectionAsync(NewSectionForm form, CancellationToken cancellationToken);

    /// <summary>Renames a section, under the same rule as <see cref="CreateProjectAsync" />; refuses with <see cref="Refusal.UnknownSection" />.</summary>
    Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken);

    /// <summary>Moves a section among the project's sections, under the same rule as <see cref="RenameSectionAsync" />.</summary>
    Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken);

    /// <summary>Removes a section, moving its tasks to no section, after those already there and in the same order, under the same rule as <see cref="RenameSectionAsync" />.</summary>
    Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts a removed section back in its place with its tasks in their order, apart from those moved to another section or out of the project since, under the same rule as
    ///     <see cref="RenameSectionAsync" />; one that is there already stays as it is. Refuses with <see cref="Refusal.UndoExpired" /> a while after it was removed.
    /// </summary>
    Task RestoreSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken);

    /// <summary>The people added to a project, ordered by name; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<ProjectMemberSummary>> GetMembersAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Adds a person to a project, who may then read it and is told; adding someone already added changes nothing. Under the same rule as <see cref="CreateProjectAsync" />.</summary>
    Task AddMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken);

    /// <summary>Removes a person from a project, under the same rule as <see cref="CreateProjectAsync" />.</summary>
    Task RemoveMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Names the Project owner, who is told, or nobody, under the same rule as <see cref="CreateProjectAsync" />; refuses with
    ///     <see cref="Refusal.ProjectOwnerNotInTeam" /> for a person who does not work on the owning team's projects.
    /// </summary>
    Task SetOwnerAsync(ProjectOwnerForm form, CancellationToken cancellationToken);

    /// <summary>The people who may be named Project owner, ordered by name, under the same rule as <see cref="CreateProjectAsync" />.</summary>
    Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a project public or private, under the same rule as <see cref="CreateProjectAsync" />. Refuses as <see cref="SetTeamAsync" /> does
    ///     while <see cref="ProjectVisibilityForm.Losses" /> misses someone who loses something.
    /// </summary>
    Task SetVisibilityAsync(ProjectVisibilityForm form, CancellationToken cancellationToken);

    /// <summary>Sets how the project's tasks move when a task they wait on moves later, under the same rule as <see cref="CreateProjectAsync" />.</summary>
    Task SetShiftModeAsync(ShiftModeForm form, CancellationToken cancellationToken);

    /// <summary>The rules the project puts on the Work reviews of its tasks; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectReviewRules> GetReviewRulesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces the project's review rules; refuses with <see cref="Refusal.ReviewRulesNotAllowed" /> unless the caller leads the owning
    ///     team or one above it, with <see cref="Refusal.UnknownPerson" /> for a required reviewer nobody is, and with a <see cref="PeopleRefusedException" /> naming those it adds who may not review in
    ///     the project.
    /// </summary>
    Task SetReviewRulesAsync(ReviewRulesForm form, CancellationToken cancellationToken);

    /// <summary>The people who may review in the project, by name, for whoever may change its review rules; nobody for others. Refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<PersonSummary>> GetReviewerCandidatesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Completes a Delivery project, even with open tasks, or reopens it, recording either in its Project activity; asking for what it already is changes nothing.
    ///     Under the same rule as <see cref="CreateProjectAsync" />; completing a Backlog refuses with <see cref="Refusal.StatusUpdateNeedsDeliveryProject" />, and
    ///     completing a Delivery project with <see cref="Refusal.ProjectCompletionNeedsCompleteUpdate" /> unless its latest Status update is a Complete one.
    /// </summary>
    Task SetCompletedAsync(ProjectCompletionForm form, CancellationToken cancellationToken);

    /// <summary>Archives a project or brings it back, recording either in its Project activity, under the same rule as <see cref="CreateProjectAsync" />; asking for what it already is changes nothing.</summary>
    Task SetArchivedAsync(ProjectArchiveForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets, moves or clears a Delivery project's start date and Target finish, recording each move in its Project activity, under the same rule as
    ///     <see cref="CreateProjectAsync" />; refuses a Backlog with <see cref="Refusal.ProjectDatesNeedDeliveryProject" /> and a start date after the Target finish
    ///     with <see cref="Refusal.ProjectStartAfterTargetFinish" />. A Target finish already passed tells the Project owner and the owning team's lead, all but the caller.
    /// </summary>
    Task SetDatesAsync(ProjectDatesForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Expands or folds the subtasks of a task on the project's Timeline for every reader, under the same rule as <see cref="CreateProjectAsync" />; asking for
    ///     what it already is changes nothing. Refuses a task the project does not list itself with <see cref="Refusal.UnknownTask" />.
    /// </summary>
    Task ExpandSubtasksAsync(ExpandSubtasksForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Folds or unfolds a section of a project's List for the caller alone, on every device, as any reader of the project may; asking for what it already is
    ///     changes nothing. Refuses with <see cref="Refusal.UnknownProject" /> and <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task FoldSectionAsync(FoldSectionForm form, CancellationToken cancellationToken);
}
