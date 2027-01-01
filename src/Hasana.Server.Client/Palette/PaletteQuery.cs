using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Palette;

/// <summary>What a person typed to find an entry of the Command palette, and the tasks and projects they opened lately.</summary>
public readonly record struct PaletteQuery(string Text, IReadOnlyList<MentionLink> Opened);
