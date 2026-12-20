namespace Hasana.Application.Import;

/// <summary>What is read beside a project of the Asana workspace to show it.</summary>
/// <param name="Count">How many of its items the Raw crawl has stored and how many still wait.</param>
/// <param name="IsImported">Whether a finished load brought the project into Hasana.</param>
public readonly record struct AsanaProjectReadout(AsanaItemCount Count, bool IsImported);
