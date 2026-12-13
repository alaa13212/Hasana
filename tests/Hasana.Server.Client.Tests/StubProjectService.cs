using Hasana.Application.Sections;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IProjectService" /> whose projects the test sets and whose changes it records.</summary>
internal sealed class StubProjectService : IProjectService
{
    public const long LAUNCH = 1;
    public const long IDEAS = 2;
    public const long SETUP_TASK = 21;
    public const long REVIEW_TASK = 22;
    public const long SECTION = 31;
    public const long SHIPPED_TASK = 23;
    public const long DROPPED_TASK = 24;

    public IReadOnlyList<ProjectSummary> Projects { get; set; } =
    [
        new ProjectSummary(IDEAS, "أفكار", ProjectKind.Backlog, ProjectVisibility.Public, StubTeamService.ART, "Art"),
        new ProjectSummary(LAUNCH, "Launch", ProjectKind.Delivery, ProjectVisibility.Public, StubTeamService.CHARACTERS, "الشخصيات"),
    ];

    /// <summary>The Launch project's List view: one task in no section and a section with one task.</summary>
    public ProjectDetail Launch { get; set; } = new(LAUNCH, "Launch", ProjectKind.Delivery, ProjectVisibility.Public, StubTeamService.CHARACTERS, "الشخصيات", true, TaskFilter.All, 14, null,
    [
        new SectionView(null, null, [new TaskRow(SETUP_TASK, "Set up the rig", WorkStatus.InProgress, 2)]),
        new SectionView(SECTION, "Polish", [new TaskRow(REVIEW_TASK, "Review shots", WorkStatus.ToDo, 0)]),
    ]);

    /// <summary>The Launch project's view with a shipped (Done) and a dropped (Rejected) task, one in each group.</summary>
    public ProjectDetail LaunchWithClosedTasks => Launch with
    {
        Sections =
        [
            new SectionView(null, null, [new TaskRow(SETUP_TASK, "Set up the rig", WorkStatus.InProgress, 2), new TaskRow(SHIPPED_TASK, "Ship the rig", WorkStatus.Done, 0)]),
            new SectionView(SECTION, "Polish", [new TaskRow(REVIEW_TASK, "Review shots", WorkStatus.ToDo, 0), new TaskRow(DROPPED_TASK, "Drop the cape", WorkStatus.Rejected, 0)]),
        ],
    };

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public bool IsMissing { get; set; }

    public List<NewProjectForm> Created { get; } = new();

    public List<NewSectionForm> Sections { get; } = new();

    public List<ProjectQuery> Queries { get; } = new();

    public List<RenameSectionForm> Renames { get; } = new();

    public List<MoveSectionForm> Moves { get; } = new();

    public List<RemoveSectionForm> Removals { get; } = new();

    /// <summary>The people the project has as members.</summary>
    public List<ProjectMemberSummary> Members { get; } = new();

    public List<ProjectMemberForm> Added { get; } = new();

    public List<long> Removed { get; } = new();

    public List<ProjectVisibilityForm> VisibilityChanges { get; } = new();

    public ProjectReviewRules Rules { get; set; } = new(true, false, [], true);

    public List<ReviewRulesForm> RuleChanges { get; } = new();

    public Task<ProjectReviewRules> GetReviewRulesAsync(long projectId, CancellationToken cancellationToken) => Task.FromResult(Rules);

    public Task SetReviewRulesAsync(ReviewRulesForm form, CancellationToken cancellationToken)
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);

        RuleChanges.Add(new ReviewRulesForm
        {
            ProjectId = form.ProjectId,
            ShouldCompleteOnApproval = form.ShouldCompleteOnApproval,
            ShouldCountStaleApprovals = form.ShouldCountStaleApprovals,
            RequiredReviewerIds = form.RequiredReviewerIds.ToList(),
        });
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(CancellationToken cancellationToken) => Task.FromResult(Projects);

    public Task<long> CreateProjectAsync(NewProjectForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Created.Add(new NewProjectForm { Name = form.Name, Kind = form.Kind, Visibility = form.Visibility, TeamId = form.TeamId, MemberIds = form.MemberIds });
        return Task.FromResult(100L + Created.Count);
    }

    public Task<ProjectDetail> GetProjectAsync(ProjectQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(new ProjectQuery { ProjectId = query.ProjectId, Filter = query.Filter, WindowDays = query.WindowDays, Since = query.Since });
        if (IsMissing || query.ProjectId != LAUNCH)
            throw new RefusedException(Application.Refusals.Refusal.UnknownProject);

        ProjectDetail shown = query.Filter is { } filter ? Launch with { Filter = filter } : Launch;
        return Task.FromResult(shown with { WindowDays = query.WindowDays ?? shown.WindowDays, Since = query.Since });
    }

    public Task<long> AddSectionAsync(NewSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Sections.Add(new NewSectionForm { ProjectId = form.ProjectId, Name = form.Name });
        return Task.FromResult(200L + Sections.Count);
    }

    public Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Renames.Add(new RenameSectionForm { OwnerId = form.OwnerId, SectionId = form.SectionId, Name = form.Name });
        return Task.CompletedTask;
    }

    public Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add(form);
        return Task.CompletedTask;
    }

    public Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removals.Add(form);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ProjectMemberSummary>> GetMembersAsync(long projectId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProjectMemberSummary>>(Members.ToList());

    public Task AddMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Added.Add(new ProjectMemberForm { ProjectId = form.ProjectId, PersonId = form.PersonId });
        return Task.CompletedTask;
    }

    public Task RemoveMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removed.Add(form.PersonId!.Value);
        return Task.CompletedTask;
    }

    public Task SetVisibilityAsync(ProjectVisibilityForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        VisibilityChanges.Add(new ProjectVisibilityForm { ProjectId = form.ProjectId, Visibility = form.Visibility });
        return Task.CompletedTask;
    }

    public Task PinProjectAsync(long projectId, CancellationToken cancellationToken) => SetPinnedAsync(projectId, true);

    public Task UnpinProjectAsync(long projectId, CancellationToken cancellationToken) => SetPinnedAsync(projectId, false);

    private Task SetPinnedAsync(long projectId, bool isPinned)
    {
        RefuseIfSet();
        Projects = Projects.Select(project => project.Id == projectId ? project with { IsPinned = isPinned } : project).ToList();
        if (projectId == LAUNCH)
            Launch = Launch with { IsPinned = isPinned };

        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
