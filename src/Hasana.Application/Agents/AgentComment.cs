// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A comment as an agent reads it: its Markdown, with the Mentions and inline attachments named as the agent's person may read them now, and its Likes, null once it is deleted.</summary>
public sealed record AgentComment(long Id, string Author, string Body, DateTimeOffset CreatedAt, bool IsDeleted, IReadOnlyList<AgentAttachment> Attachments, AgentLikes? Likes);
