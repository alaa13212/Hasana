using Hasana.Domain.Import;

namespace Hasana.Domain.Tests;

public sealed class ProjectMappingTests
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_different_team_clears_the_sign_off_and_the_note_and_the_same_team_keeps_them()
    {
        ProjectMapping row = new() { TeamId = 1 };
        row.SendBack(new MappingDecision(5, NOW), " Wrong team ");
        Assert.Equal(("Wrong team", MappingSignOff.SentBack), (row.Note, row.SignOff));

        row.ChangeTeam(1);
        Assert.Equal(MappingSignOff.SentBack, row.SignOff);

        row.ChangeTeam(2);
        Assert.Equal((MappingSignOff.Awaiting, null, null, null), (row.SignOff, row.Note, row.DecidedById, row.DecidedAt));
    }

    [Fact]
    public void Signing_off_after_a_send_back_drops_the_note()
    {
        ProjectMapping row = new() { TeamId = 1 };
        row.SendBack(new MappingDecision(5, NOW), "No");

        row.Approve(new MappingDecision(6, NOW));

        Assert.Equal((MappingSignOff.SignedOff, null, 6), (row.SignOff, row.Note, row.DecidedById));
    }

    [Theory]
    [InlineData("a@b.example", false, true, true, PersonArrival.AwaitsSignIn)]
    [InlineData("a@b.example", false, true, false, PersonArrival.AwaitsInvite)]
    [InlineData("a@b.example", true, true, true, PersonArrival.Deactivated)]
    [InlineData("a@b.example", false, false, true, PersonArrival.Deactivated)]
    [InlineData(null, false, true, true, PersonArrival.Deactivated)]
    [InlineData("a@b.example", null, true, true, PersonArrival.Deactivated)]
    [InlineData("a@b.example", false, null, true, PersonArrival.Deactivated)]
    public void Members_await_and_guests_leavers_users_without_email_and_users_of_unknown_membership_arrive_deactivated(string? email, bool? isGuest, bool? isActive, bool canSignIn, PersonArrival expected) =>
        Assert.Equal(expected, AsanaUser.ArrivalOf(new AsanaUserFacts(email, isGuest, isActive, canSignIn)));
}
