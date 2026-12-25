using System.Security.Cryptography;
using Hasana.Application.Capacity;
using Hasana.Application.Invites;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.Teams;
using Hasana.Demo.Data;
using Hasana.Domain.Capacity;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Demo.Seeding;

/// <summary>Writes the organisation, its people and its teams.</summary>
internal sealed class DemoOrganisationWriter(DemoScript script)
{
    private const int PASSWORD_BYTES = 32;

    private readonly DemoData _data = script.Data;
    private readonly DemoThread _thread = new(script, DateTimeOffset.MinValue);

    public void Write()
    {
        DemoPerson admin = PersonOf(_data.Admin);
        _thread.On(_data.Day, new DemoDeed(null, "set the organisation up", async services =>
        {
            await services.GetRequiredService<ISetupService>().SetUpAsync(new SetupForm
            {
                OrganisationName = _data.Organisation,
                TimeZone = _data.TimeZone,
                AdminName = admin.Name,
                AdminEmail = admin.Email,
                AdminLanguage = Language.Find(admin.Language),
                Password = NewPassword(),
            }, default);
            await KeepPersonAsync(services, admin);
        }));
        Do("change the organisation settings", async services =>
        {
            IOrganisationSettingsService settings = services.GetRequiredService<IOrganisationSettingsService>();
            OrganisationSettingsForm form = (await settings.GetAsync(default)).ToForm();
            form.DueDateReasonPresets = _data.DateReasons;
            form.CanOpenFormsToAnyone = true;
            await settings.ChangeAsync(form, default);
        });
        foreach (DemoPerson person in _data.People.Where(person => person != admin))
            WriteInvite(person);

        foreach (DemoTeam team in _data.Teams)
            WriteTeam(team);

        foreach (DemoPerson person in _data.People.Where(person => person.WeeklyTasks is not null))
        {
            Do($"set the Weekly capacity of {person.Name}", services => services.GetRequiredService<IWeeklyCapacityService>()
                .SetOverrideAsync(new MemberWeeklyCapacityForm { PersonId = script.IdOf(DemoKind.PERSON, person.Key), Kind = WeeklyCapacityMeasureKind.TaskCount, Value = person.WeeklyTasks }, default));
        }
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(PASSWORD_BYTES));

    private void WriteInvite(DemoPerson person)
    {
        string token = string.Empty;
        Do($"invite {person.Name}", async services =>
            token = (await services.GetRequiredService<IInviteService>().InviteAsync(new InviteForm { Name = person.Name, Email = person.Email }, default)).Token);
        _thread.On(_data.Day, new DemoDeed(null, $"accept the invite of {person.Name}", async services =>
        {
            await services.GetRequiredService<IInviteService>().AcceptAsync(new AcceptInviteForm { Token = token, Password = NewPassword(), Language = Language.Find(person.Language) }, default);
            await KeepPersonAsync(services, person);
        }));
    }

    private void WriteTeam(DemoTeam team)
    {
        Do($"make the team {team.Name}", async services =>
        {
            ITeamService teams = services.GetRequiredService<ITeamService>();
            long id = await teams.CreateTeamAsync(new NewTeamForm { Name = team.Name, ParentId = team.Parent is null ? null : script.IdOf(DemoKind.TEAM, team.Parent) }, default);
            script.Keep((DemoKind.TEAM, team.Key), id);
            foreach (DemoMember member in team.Members)
                await teams.SetMemberAsync(new MembershipForm { TeamId = id, PersonId = script.IdOf(DemoKind.PERSON, member.Person), Role = member.Role }, default);
        });
        _thread.On(_data.Day, new DemoDeed(script.LeadOf(team), $"set the policies of {team.Name}", async services =>
        {
            ITeamService teams = services.GetRequiredService<ITeamService>();
            long id = script.IdOf(DemoKind.TEAM, team.Key);
            TeamPoliciesForm policies = (await teams.GetPoliciesAsync(id, default)).ToForm();
            (policies.IsClaimingAllowed, policies.IsLeadOnly) = (team.CanClaim, team.IsLeadOnly);
            await teams.ChangePoliciesAsync(policies, default);
            foreach (string type in team.ReviewTypes)
                await teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = id, Kind = ReviewKind.WorkReview, Name = type }, default);
        }));
    }

    private void Do(string what, Func<IServiceProvider, Task> act) => _thread.On(_data.Day, new DemoDeed(_data.Admin, what, act));

    private DemoPerson PersonOf(string key) => _data.People.FirstOrDefault(person => person.Key == key) ?? throw new InvalidOperationException($"The demo data has no person \"{key}\".");

    private async Task KeepPersonAsync(IServiceProvider services, DemoPerson person)
    {
        string email = person.Email.ToLowerInvariant();
        long id = await services.GetRequiredService<HasanaDbContext>().People.Where(item => item.Email == email).Select(item => item.Id).SingleAsync();
        script.Keep((DemoKind.PERSON, person.Key), id);
    }
}
