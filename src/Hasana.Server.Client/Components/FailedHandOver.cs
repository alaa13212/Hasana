using Hasana.Application.Reviews;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Components;

/// <summary>An Expected deliverable as it was when files were sent for it, and those of them the server did not take.</summary>
public sealed record FailedHandOver(ExpectedDeliverableView Item, UntakenFiles Untaken);
