// ReSharper disable NotAccessedPositionalProperty.Global -- the script reads these, not this code.

namespace Hasana.Server.Client.Browser;

/// <summary>The id of the element that shows the check of Cloudflare Turnstile, the organisation's site key and the code of the page's language.</summary>
public sealed record RobotCheckPlace(string ElementId, string SiteKey, string Language);
