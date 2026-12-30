namespace Hasana.Application.Import;

/// <summary>What is read beside a project of the Asana workspace to show it: its items in the Raw crawl, whether a finished load brought it into Hasana, and whether Asana refused the latest crawl its list of tasks.</summary>
public readonly record struct AsanaProjectReadout(AsanaItemCount Count, bool IsImported, bool HasRefusedTasks);
