using Hasana.Application.Likes;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>The Likes of one thing as an agent reads them: how many, and the names of those who gave them.</summary>
public sealed record AgentLikes(int Count, IReadOnlyList<string> Names)
{
    /// <summary>The Likes <paramref name="likes" /> shows; null for a thing that shows none, such as a deleted comment.</summary>
    public static AgentLikes? From(LikesView? likes) => likes is null ? null : new AgentLikes(likes.Count, likes.Names);
}
