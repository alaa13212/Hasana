using Hasana.Application.Attachments;

namespace Hasana.Server.Client.Browser;

/// <summary>Where files go, and the most bytes each may be.</summary>
public sealed record FileDestination(AttachmentPlace Place, long SizeLimit);
