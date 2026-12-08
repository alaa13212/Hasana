namespace Hasana.Application.About;

/// <param name="Version">The Hasana release, such as 0.3.1.</param>
/// <param name="Schema">The last migration applied to the database.</param>
public sealed record AboutInfo(string Version, string Schema);
