namespace Hasana.Infrastructure.Import;

/// <summary>An Asana user as a record of the crawl names them: their id and the name beside it, which may be missing.</summary>
internal readonly record struct AsanaPerson(string Gid, string? Name);
