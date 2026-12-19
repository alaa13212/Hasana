namespace Hasana.Infrastructure.People;

/// <summary>Who a change is recorded and told as: the session's person, for a change GitHub made the Author of the round, or for what a job sends the person who made the change.</summary>
internal interface IChangeActor
{
    /// <summary>The id of the actor; null for a request with no session.</summary>
    long? PersonId { get; }

    bool IsAgent { get; }

    bool IsGitHub { get; }

    /// <summary>The id of the actor; refuses a request with no session.</summary>
    long RequirePersonId();

    /// <summary>Records what follows as made by GitHub on a round <paramref name="authorId" /> submitted.</summary>
    void ActForGitHub(long authorId);

    /// <summary>Tells what follows as <paramref name="personId" />'s, for what a job sends later with no session.</summary>
    void ActLater(long personId);
}
