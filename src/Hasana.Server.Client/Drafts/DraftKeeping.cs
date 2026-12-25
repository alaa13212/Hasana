using Hasana.Application.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>What keeps the draft of a Form: the server, the clock, and what runs once it was saved.</summary>
internal readonly record struct DraftKeeping(IFormDraftService Drafts, TimeProvider Clock, Func<Task> Changed);
