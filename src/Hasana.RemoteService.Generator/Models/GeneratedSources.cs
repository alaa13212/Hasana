namespace Hasana.RemoteService.Generator.Models;

/// <summary>The generator's whole output as text, so the incremental pipeline skips emitting when nothing changed.</summary>
internal sealed record GeneratedSources(string? Client, string? Server);
