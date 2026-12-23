using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class RoundAskTests
{
    private const long AUTHOR = 1;
    private const long SARA = 2;
    private const long OMAR = 3;
    private const long HUDA = 4;
    private const long TEAM = 10;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly DUE = new(2026, 12, 3);

    private static readonly WorkingCalendar CALENDAR = new(
        new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "UTC"),
        new FakeTimeProvider(NOW));

    [Fact]
    public void Requesting_asks_every_reviewer_by_the_round_s_date_and_an_answer_ends_only_the_ask_of_whoever_gave_it()
    {
        Scene scene = Scene.OfReview(TermsOf(SARA, OMAR));

        Assert.Equal([(SARA, NOW, DUE, null), (OMAR, NOW, DUE, null)], scene.Asks.Select(ask => (ask.PersonId!.Value, ask.AskedAt, ask.DueDate, ask.Ending)));

        scene.At(At(5)).Answer(SARA, Verdict.Approve);

        Assert.Equal([(SARA, AskEnding.Answered, At(5)), (OMAR, null, null)], scene.Asks.Select(ask => (ask.PersonId!.Value, ask.Ending, ask.EndedAt)));
    }

    [Fact]
    public void An_answer_that_decides_the_round_settles_the_others_and_leaves_them_late_only_when_the_date_had_passed()
    {
        Scene inTime = Scene.OfReview(TermsOf(SARA, OMAR) with { Rule = ApprovalRule.AnyOne });
        inTime.At(At(5)).Answer(SARA, Verdict.Approve);
        Scene late = Scene.OfReview(TermsOf(SARA, OMAR) with { Rule = ApprovalRule.AnyOne });
        late.At(At(5 * 24)).Answer(SARA, Verdict.Approve);

        Assert.Equal([(AskEnding.Answered, 0), (AskEnding.Settled, 0)], inTime.Endings());
        Assert.Equal([(AskEnding.Answered, 1), (AskEnding.Settled, 1)], late.Endings());
    }

    [Fact]
    public void Routing_leaves_the_team_late_by_the_old_date_and_starts_the_person_s_time_and_date_over()
    {
        Scene scene = Scene.OfReview(TermsOf() with { TeamId = TEAM });
        DateTimeOffset routedAt = At(6 * 24);

        scene.At(routedAt).Apply(reviewed =>
        {
            ReviewTransition transition = reviewed.RouteWork(scene.Deliverable, new ReviewRouting(SARA, "Design", routedAt));
            scene.Deliverable.CurrentRound.SetDue(new ReviewDue(new DateOnly(2026, 12, 9), 2));
            return transition;
        });

        RoundAsk team = Assert.Single(scene.Asks, ask => ask.TeamId == TEAM);
        RoundAsk person = Assert.Single(scene.Asks, ask => ask.PersonId == SARA);
        Assert.Equal((AskEnding.Routed, DUE, 2), (team.Ending, team.DueDate, team.DaysLateAt(routedAt, CALENDAR)));
        Assert.Equal((routedAt, new DateOnly(2026, 12, 9), 0), (person.AskedAt, person.DueDate, person.DaysLateAt(routedAt, CALENDAR)));
    }

    [Fact]
    public void Handing_over_after_the_date_makes_the_lateness_that_of_whoever_it_reached()
    {
        Scene scene = Scene.OfReview(TermsOf(SARA));
        DateTimeOffset handedAt = At(6 * 24);

        scene.At(handedAt).Apply(reviewed => reviewed.HandWork(scene.Deliverable, new ReviewHandOff(SARA, OMAR, handedAt)));
        scene.At(handedAt.AddHours(1)).Answer(OMAR, Verdict.Approve);

        Assert.Equal([(SARA, AskEnding.HandedOver, 0), (OMAR, AskEnding.Answered, 2)],
            scene.Asks.Select(ask => (ask.PersonId!.Value, ask.Ending!.Value, ask.DaysLateAt(At(200), CALENDAR))));
        Assert.Equal((handedAt, DUE), (scene.Asks[1].AskedAt, scene.Asks[1].DueDate));
    }

    [Fact]
    public void Declining_leaves_the_lateness_to_the_others_and_to_the_decliner_only_when_nobody_else_is_waited_on()
    {
        Scene shared = Scene.OfReview(TermsOf(SARA, OMAR));
        shared.At(At(6 * 24)).Apply(reviewed => reviewed.DeclineWork(shared.Deliverable, new ReviewDeclining(SARA, string.Empty, At(6 * 24))));
        Scene alone = Scene.OfReview(TermsOf(SARA));
        alone.At(At(6 * 24)).Apply(reviewed => reviewed.DeclineWork(alone.Deliverable, new ReviewDeclining(SARA, string.Empty, At(6 * 24))));

        Assert.Equal((AskEnding.Declined, 0), (shared.Asks[0].Ending, shared.Asks[0].DaysLateAt(At(6 * 24), CALENDAR)));
        Assert.Equal(2, shared.Asks[1].DaysLateAt(At(6 * 24), CALENDAR));
        Assert.Equal((AskEnding.Declined, 2), (alone.Asks[0].Ending, alone.Asks[0].DaysLateAt(At(6 * 24), CALENDAR)));
    }

    [Fact]
    public void Undoing_a_status_set_by_hand_opens_the_same_ask_again()
    {
        Scene scene = Scene.OfReview(TermsOf(SARA));
        scene.Deliverable.CurrentRound.Id = 7;

        scene.At(At(3)).Apply(reviewed => reviewed.SetStatusByHand(WorkStatus.Done, At(3)));
        Assert.Equal((AskEnding.Cancelled, At(3)), (scene.Asks[0].Ending, scene.Asks[0].EndedAt));

        scene.Review.UndoEnd([scene.Deliverable]);
        scene.Task.Status = WorkStatus.InReview;
        scene.Task.ClosedAt = null;
        scene.State.NoteAwaitedOn(scene.Task, At(4));

        RoundAsk ask = Assert.Single(scene.Asks);
        Assert.Equal((NOW, null, null), (ask.AskedAt, ask.Ending, ask.EndedAt));
    }

    [Fact]
    public void Reviewers_changed_while_it_waits_have_their_asks_taken_back_and_started()
    {
        Scene scene = Scene.OfReview(TermsOf(SARA, OMAR));

        scene.At(At(3)).Apply(reviewed => reviewed.ChangeWork(() => scene.Review.Change(scene.Deliverable, TermsOf(OMAR, HUDA)), At(3)));

        Assert.Equal([(SARA, NOW, AskEnding.TakenBack), (OMAR, NOW, null), (HUDA, At(3), null)],
            scene.Asks.Select(ask => (ask.PersonId!.Value, ask.AskedAt, ask.Ending)));
    }

    [Fact]
    public void A_new_round_asks_again_from_its_own_moment_and_date()
    {
        Scene scene = Scene.OfReview(TermsOf(SARA));
        scene.At(At(3)).Answer(SARA, Verdict.RequestChanges);
        DateOnly next = new(2026, 12, 8);

        scene.At(At(30)).Apply(reviewed => reviewed.Resubmit(new Resubmission(scene.Deliverable, TermsOf(SARA),
            new RoundStart(AUTHOR, At(30), ShouldKeepApprovals: false, Due: new ReviewDue(next, 2)))));

        RoundAsk first = Assert.Single(scene.Deliverable.Rounds[0].Asks);
        RoundAsk second = Assert.Single(scene.Deliverable.Rounds[1].Asks);
        Assert.Equal((AskEnding.Answered, At(3)), (first.Ending, first.EndedAt));
        Assert.Equal((At(30), next, null), (second.AskedAt, second.DueDate, second.Ending));
    }

    [Fact]
    public void An_ask_is_late_the_day_after_its_date_and_by_one_working_day_at_least()
    {
        RoundAsk ask = new() { AskedAt = NOW, DueDate = DUE };

        Assert.Equal(0, ask.DaysLateAt(new DateTimeOffset(2026, 12, 3, 23, 59, 0, TimeSpan.Zero), CALENDAR));
        Assert.Equal(1, ask.DaysLateAt(new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero), CALENDAR));
        Assert.Equal(2, ask.DaysLateAt(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), CALENDAR));
    }

    private static DateTimeOffset At(int hours) => NOW.AddHours(hours);

    private static DeliverableTerms TermsOf(params long[] reviewerIds) => new(string.Empty, false, reviewerIds, [], ApprovalRule.All, null);

    /// <summary>A task with one deliverable in review since <see cref="NOW" />, due on <see cref="DUE" />.</summary>
    private sealed class Scene
    {
        private DateTimeOffset _now = NOW;

        public required TaskItem Task { get; init; }

        public required WorkReview Review { get; init; }

        public TaskReviewState State => new(Review, [], true);

        public Deliverable Deliverable => Review.Deliverables[0];

        public List<RoundAsk> Asks => Deliverable.CurrentRound.Asks;

        public static Scene OfReview(DeliverableTerms terms)
        {
            Scene scene = new() { Task = new TaskItem { Id = 1, Status = WorkStatus.InReview }, Review = new WorkReview { TaskId = 1 } };
            Deliverable deliverable = new();
            deliverable.Apply(terms);
            scene.Review.Add(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false, Due: new ReviewDue(DUE, 2)));
            scene.State.NoteAwaitedOn(scene.Task, NOW);
            return scene;
        }

        /// <summary>The scene as time stands at <paramref name="now" />.</summary>
        public Scene At(DateTimeOffset now)
        {
            _now = now;
            return this;
        }

        public void Answer(long personId, Verdict verdict) =>
            Apply(reviewed => reviewed.GiveVerdict(Deliverable, new ReviewVerdict { ReviewerId = personId, Kind = verdict, At = _now }));

        public void Apply(Func<ReviewedTask, ReviewTransition> change) => change(new ReviewedTask(Task, State)).Reviews.NoteAwaitedOn(Task, _now);

        public IEnumerable<(AskEnding? Ending, int DaysLate)> Endings() => Asks.Select(ask => (ask.Ending, ask.DaysLateAt(NOW.AddDays(20), CALENDAR)));
    }
}
