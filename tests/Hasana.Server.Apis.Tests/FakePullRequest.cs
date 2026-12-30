using System.Globalization;
using System.Text.Json.Nodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>A pull request as GitHub holds it, changed by a test and answered in the GraphQL shape.</summary>
internal sealed class FakePullRequest(int number, string repository)
{
    private readonly List<Given> _reviews = new();
    private int _nextReview;

    public int Number => number;

    public string Url => $"https://github.com/Alnoor/{repository}/pull/{number.ToString(CultureInfo.InvariantCulture)}";

    public string Title { get; set; } = "Draw the new hero";

    /// <summary><c>OPEN</c>, <c>CLOSED</c> or <c>MERGED</c>.</summary>
    public string State { get; set; } = "OPEN";

    public bool IsDraft { get; set; }

    /// <summary>The login of who opened it; null for a deleted account.</summary>
    public string? OpenedBy { get; set; } = "mona-dev";

    public DateTimeOffset OpenedAt { get; set; } = HasanaServer.START;

    public string SourceBranch { get; set; } = "feature/new-hero";

    public int Additions { get; set; } = 128;

    /// <summary>Whether the repository has no such pull request any more.</summary>
    public bool IsMissing { get; set; }

    /// <summary>When it was merged or closed, answered once it is.</summary>
    public DateTimeOffset ClosedAt { get; set; } = HasanaServer.START;

    /// <summary><c>APPROVED</c>, <c>CHANGES_REQUESTED</c>, <c>REVIEW_REQUIRED</c> or null when no review is required.</summary>
    public string? Decision { get; set; }

    /// <summary>Whether GitHub answers <see cref="Decision" /> with an error, and so as null.</summary>
    public bool IsDecisionFailing { get; set; }

    /// <summary>A recorded reply about a pull request, answered as it is instead of what the test set.</summary>
    public JsonObject? Recorded { get; set; }

    /// <summary>When the next reviews are given.</summary>
    public DateTimeOffset ReviewedAt { get; set; } = HasanaServer.START;

    /// <summary>The logins review is requested of.</summary>
    public List<string> Requested { get; } = new();

    /// <summary>Gives the latest review of <paramref name="login" />, replacing the one before and ending its review request.</summary>
    public void Review(string login, string state) => Give(new Given(string.Empty, login, state, IsBot: false, ReviewedAt));

    /// <summary>Gives the latest review of an app account.</summary>
    public void BotReview(string login, string state) => Give(new Given(string.Empty, login, state, IsBot: true, ReviewedAt));

    /// <summary>Dismisses the latest review of <paramref name="login" />.</summary>
    public void Dismiss(string login)
    {
        int index = _reviews.FindIndex(review => review.Login == login);
        _reviews[index] = _reviews[index] with { State = "DISMISSED" };
    }

    public JsonObject ToJson() => Recorded?.DeepClone().AsObject() ?? new JsonObject
    {
        ["title"] = Title,
        ["state"] = State,
        ["isDraft"] = IsDraft,
        ["createdAt"] = Written(OpenedAt),
        ["additions"] = Additions,
        ["deletions"] = 34,
        ["changedFiles"] = 6,
        ["headRefName"] = SourceBranch,
        ["baseRefName"] = "main",
        ["author"] = OpenedBy is null ? null : new JsonObject { ["login"] = OpenedBy },
        ["mergedAt"] = State == "MERGED" ? Written(ClosedAt) : null,
        ["closedAt"] = State == "OPEN" ? null : Written(ClosedAt),
        ["reviewDecision"] = IsDecisionFailing ? null : Decision,
        ["latestOpinionatedReviews"] = new JsonObject
        {
            ["nodes"] = new JsonArray(_reviews.Select(JsonNode (review) => new JsonObject
            {
                ["id"] = review.Id,
                ["state"] = review.State,
                ["submittedAt"] = Written(review.At),
                ["author"] = new JsonObject { ["__typename"] = review.IsBot ? "Bot" : "User", ["login"] = review.Login },
            }).ToArray()),
        },
        ["reviewRequests"] = new JsonObject
        {
            ["nodes"] = new JsonArray(Requested.Select(JsonNode (login) => new JsonObject
            {
                ["requestedReviewer"] = new JsonObject { ["__typename"] = "User", ["login"] = login },
            }).ToArray()),
        },
    };

    private static string Written(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);

    private void Give(Given given)
    {
        _reviews.RemoveAll(review => review.Login == given.Login);
        Requested.Remove(given.Login);
        _nextReview++;
        _reviews.Add(given with { Id = $"PRR_{number}_{_nextReview}" });
    }

    private readonly record struct Given(string Id, string Login, string State, bool IsBot, DateTimeOffset At);
}
