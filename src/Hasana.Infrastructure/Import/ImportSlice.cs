namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that loads the next project of the load <paramref name="LoadId" />, as its slice number <paramref name="Number" />.</summary>
internal sealed record ImportSlice(long LoadId, int Number);
