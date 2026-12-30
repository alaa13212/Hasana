using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Tests;

/// <summary>The words of a notice that leaves Hasana without the name of the private work it is about.</summary>
public sealed class PrivateWordingTests
{
    private const string SECRET = "Secret";

    /// <summary>The kinds about no work that can be private, and those of Access requests, which have words of their own for a private item.</summary>
    private static readonly NoticeKind[] NEVER_HIDDEN =
    [
        NoticeKind.AgentConnected, NoticeKind.LeftTeam, NoticeKind.CrawlFinished, NoticeKind.CrawlFailed, NoticeKind.ImportFinished, NoticeKind.ImportFailed, NoticeKind.ImportLinksFailed,
        NoticeKind.MappingAwaitsSignOff, NoticeKind.TurnstileRefused, NoticeKind.SlackRefused, NoticeKind.SlackLinkRefused, NoticeKind.DailyCheckBroken, NoticeKind.AccessRequested, NoticeKind.AccessGranted, NoticeKind.AccessDeclined, NoticeKind.Appreciated,
    ];

    public static readonly TheoryData<NoticeKind> KINDS = new(Enum.GetValues<NoticeKind>().Except(NEVER_HIDDEN));

    [Theory]
    [MemberData(nameof(KINDS))]
    public void Every_kind_that_can_be_about_private_work_has_words_without_its_name(NoticeKind kind)
    {
        foreach (string code in new[] { "en", "ar" })
        {
            foreach (NoticeWording wording in WordingsOf(kind))
            {
                string words = new NoticeWriter().Write(wording, Language.Find(code)!);
                Assert.NotEmpty(words);
                Assert.DoesNotContain(SECRET, words, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>A private notice of <paramref name="kind" /> about a task and about another item, in every form the kind has.</summary>
    private static IEnumerable<NoticeWording> WordingsOf(NoticeKind kind)
    {
        NoticeWording aboutTask = new(kind, ActorKind.Person, "Sara", SECRET, "Art", MentionedIn: null, File: SECRET, Project: SECRET, Rule: SECRET, IsPrivate: true);
        return kind switch
        {
            NoticeKind.GoalClosed => new[] { GoalStatus.Achieved, GoalStatus.PartlyAchieved, GoalStatus.Missed, GoalStatus.Dropped }.Select(result => aboutTask with { GoalResult = result }),
            NoticeKind.MentionedYou or NoticeKind.MentionedYourTeam => Enum.GetValues<MentionPlace>().Select(place => aboutTask with { MentionedIn = place }),
            NoticeKind.TaskGivenAway or NoticeKind.RequestAssigned =>
                [aboutTask, aboutTask with { Team = null, GivenTo = "Omar" }, aboutTask with { GivenTo = "Omar" }, aboutTask with { GivenTo = "Sara", IsGivenToActor = true }],
            _ => [aboutTask, aboutTask with { Task = null }],
        };
    }
}
