namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that runs the next step of the load <paramref name="LoadId" />, as its slice number <paramref name="Number" />.</summary>
internal sealed record ImportSlice(long LoadId, int Number);
