using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Browser;

/// <summary>
///     A file the browser was asked to send: the id of the attachment it became, or what it was refused for; neither when it could not
///     be sent at all.
/// </summary>
public sealed record SentFile(string Name, long Size, long? Id = null, Refusal? Refusal = null);
