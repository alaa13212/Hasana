using Hasana.Server.Client.Palette;

namespace Hasana.Server.Client.Components;

/// <summary>What decides which steps a person can begin with: what they may create, whether they are a workspace admin, and whether a team offers them a Form.</summary>
public sealed record HomeStartFacts(IReadOnlyList<PaletteEntry> Creates, bool IsAdmin, bool HasForms);
