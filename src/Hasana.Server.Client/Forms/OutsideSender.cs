using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Forms;

/// <summary>Someone without an account who answers a Form, and where they send files; null when they give only links.</summary>
public sealed record OutsideSender(FileDestination? Files);
