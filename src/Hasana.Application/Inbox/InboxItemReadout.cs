namespace Hasana.Application.Inbox;

/// <summary>What is read beside an Inbox item to list it.</summary>
/// <param name="Text">The item worded in the page's language, else the recipient's saved one.</param>
/// <param name="PageProjectId">The project whose page shows the item's task to the recipient, or null when it is about no task or no readable project page shows it.</param>
public readonly record struct InboxItemReadout(string Text, long? PageProjectId);
