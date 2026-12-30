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

    /// <summary>Whether the repository has no such pull request any more.</summary>
    public bool IsMissing { get; set; }

    /// <summary><c>APPROVED</c>, <c>CHANGES_REQUESTED</c>, <c>REVIEW_REQUIRED</c> or null when no review is required.</summary>
    public string? Decision { get; set; }

    /// <summary>Whether GitHub answers <see cref="Decision" /> with an error, and so as null.</summary>
    public bool IsDecisionFailing { get; set; }

    /// <summary>A recorded reply about a pull request, answered as it is instead of what the test set.</summary>
    public JsonObject? Recorded { get; set; }

    /// <summary>The logins review is requested of.</summary>
    public List<string> Requested { get; } = new();

    /// <summary>Gives the latest review of <paramref name="login" />, replacing the one before and ending its review request.</summary>
    public void Review(string login, string state) => Give(new Given(string.Empty, login, state, IsBot: false));

    /// <summary>Gives the latest review of an app account.</summary>
    public void BotReview(string login, string state) => Give(new Given(string.Empty, login, state, IsBot: true));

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
        ["reviewDecision"] = IsDecisionFailing ? null : Decision,
        ["latestOpinionatedReviews"] = new JsonObject
        {
            ["nodes"] = new JsonArray(_reviews.Select(JsonNode (review) => new JsonObject
            {
                ["id"] = review.Id,
                ["state"] = review.State,
                ["submittedAt"] = HasanaServer.START.ToString("O", CultureInfo.InvariantCulture),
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

    private void Give(Given given)
    {
        _reviews.RemoveAll(review => review.Login == given.Login);
        Requested.Remove(given.Login);
        _nextReview++;
        _reviews.Add(given with { Id = $"PRR_{number}_{_nextReview}" });
    }

    private readonly record struct Given(string Id, string Login, string State, bool IsBot);
}
