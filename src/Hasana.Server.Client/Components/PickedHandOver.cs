using Hasana.Application.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>What the person picked to hand an Expected deliverable over as, and how that shows before the server answers.</summary>
public sealed record PickedHandOver(HandOverForm Form, HandedOverView Shown);
