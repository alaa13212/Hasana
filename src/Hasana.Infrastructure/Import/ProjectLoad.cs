namespace Hasana.Infrastructure.Import;

/// <summary>Which crawled project to bring into Hasana, for which load and as which person.</summary>
internal readonly record struct ProjectLoad(long LoadId, long StarterId, long AsanaProjectId);
