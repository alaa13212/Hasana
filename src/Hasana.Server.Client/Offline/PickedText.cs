using Hasana.Application.RichText;

namespace Hasana.Server.Client.Offline;

/// <summary>The text a person picked of the two that were written for <paramref name="Place" />.</summary>
/// <param name="Newer">What stood there as they picked.</param>
public sealed record PickedText(UnsentPlace Place, string Text, SavedDescription Newer);
