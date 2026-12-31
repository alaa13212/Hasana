namespace Hasana.Domain.Reviews;

/// <summary>What the heading of a Deliverable is made of: its name, empty for none, and its kind, null for none.</summary>
public readonly record struct HeadedDeliverable(string Name, (string Name, DeliverableCarries Carries)? Kind);
