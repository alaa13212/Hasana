using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Pictures;

/// <summary>A picked file, and why it cannot be used; null when it can.</summary>
public sealed record PickedPicture(Refusal? Refusal);
