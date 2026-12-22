namespace Hasana.Infrastructure.Import;

/// <summary>What the entries of an Import report are about: the load, and the Asana id and the name of the project it brings in.</summary>
internal readonly record struct ImportReportSource(long LoadId, string Gid, string Name);
