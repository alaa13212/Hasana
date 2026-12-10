using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITeamService" /> whose teams, members and people the test sets and whose changes it records.</summary>
internal sealed class StubTeamService : ITeamService
{
    public const long ART = 1;
    public const long CHARACTERS = 2;
    public const long RIGGING = 3;
    public const long ENGINEERING = 4;

    /// <summary>What a workspace admin may do to any team.</summary>
    public static readonly TeamRights ADMIN_RIGHTS = new(null, TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.Move);

    public static readonly PersonSummary HUDA = new(10, "هدى الحربي", "huda@alnoor.example");
    public static readonly PersonSummary SAAD = new(11, "Saad Al-Qahtani", "saad@alnoor.example");
    public static readonly PersonSummary MONA = new(12, "منى السعود", "mona@alnoor.example");

    /// <summary>Art, with Characters and Rigging below it, and Engineering beside it, as a workspace admin sees them.</summary>
    public TeamList List { get; set; } = new(true, [
        new TeamSummary(ART, "Art", null, ADMIN_RIGHTS),
        new TeamSummary(CHARACTERS, "الشخصيات", ART, ADMIN_RIGHTS),
        new TeamSummary(ENGINEERING, "Engineering", null, ADMIN_RIGHTS),
        new TeamSummary(RIGGING, "Rigging", CHARACTERS, ADMIN_RIGHTS),
    ]);

    public Dictionary<long, List<TeamMember>> Members { get; } = new()
    {
        [CHARACTERS] = [new TeamMember(SAAD.Id, SAAD.Name, TeamRole.Lead), new TeamMember(MONA.Id, MONA.Name, TeamRole.Member)],
    };

    public IReadOnlyList<PersonSummary> People { get; set; } = [HUDA, SAAD, MONA];

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<NewTeamForm> Created { get; } = new();

    public List<(long TeamId, long? ParentId)> Moves { get; } = new();

    public List<(long TeamId, long? PersonId, TeamRole Role)> MemberChanges { get; } = new();

    public List<(long TeamId, long PersonId)> Removals { get; } = new();

    public int PeopleReads { get; private set; }

    /// <summary>Sets what the caller may do to every team, as a person other than a workspace admin.</summary>
    public void GiveRights(Func<long, TeamRights> rightsOf) =>
        List = new TeamList(false, List.Teams.Select(team => team with { Rights = rightsOf(team.Id) }).ToList());

    public Task<TeamList> GetTeamsAsync(CancellationToken cancellationToken) => Task.FromResult(List);

    public Task<IReadOnlyList<TeamMember>> GetMembersAsync(long teamId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TeamMember>>(Members.GetValueOrDefault(teamId) ?? []);

    public Task<IReadOnlyList<PersonSummary>> GetPeopleAsync(CancellationToken cancellationToken)
    {
        PeopleReads++;
        return Task.FromResult(People);
    }

    public Task<long> CreateTeamAsync(NewTeamForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Created.Add(new NewTeamForm { Name = form.Name, ParentId = form.ParentId });
        return Task.FromResult(100L + Created.Count);
    }

    public Task MoveTeamAsync(MoveTeamForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add((form.TeamId, form.ParentId));
        return Task.CompletedTask;
    }

    public Task SetMemberAsync(MembershipForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        MemberChanges.Add((form.TeamId, form.PersonId, form.Role));
        return Task.CompletedTask;
    }

    public Task RemoveMemberAsync(long teamId, long personId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Removals.Add((teamId, personId));
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
