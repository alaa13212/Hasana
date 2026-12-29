using Hasana.Application.Inbox;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A part of the Inbox as an agent lists it: every queue with how many rows are New in it, and a page of the part's rows.</summary>
public sealed record AgentInboxList(IReadOnlyList<InboxQueueSummary> Queues, AgentPage<AgentInboxRow> Rows);
