using Hasana.Application.Branding;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Browser;

/// <summary>A picked logo file: what to upload and an address to preview it by, or why it cannot be used.</summary>
public sealed record PickedLogo(LogoUpload? Upload, string? Preview, Refusal? Refusal = null);
