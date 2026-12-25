namespace Hasana.Server.Client.Descriptions;

/// <summary>The part of a page one text that saves itself is written in.</summary>
/// <param name="Draw">Draws the text again after a save, or after one failed.</param>
/// <param name="Flush">Has the saver take what was typed up to now.</param>
public sealed record DescriptionScreen(Func<Task> Draw, Func<Task> Flush);
