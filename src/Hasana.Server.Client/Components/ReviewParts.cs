using Hasana.Application.Reviews;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The parts of a review that stand in the list of a task's Expected deliverables: what shows under a Deliverable, null for one that shows elsewhere, what heads one, and what is done with the request as a whole, null without a review.</summary>
public sealed record ReviewParts(Func<DeliverableView, RenderFragment?> Of, Func<DeliverableView, string> TitleOf, RenderFragment? Foot);
