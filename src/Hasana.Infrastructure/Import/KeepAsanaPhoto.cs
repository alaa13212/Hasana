namespace Hasana.Infrastructure.Import;

/// <summary>The queued job that gives the photo of the Asana user <paramref name="Gid" /> to the person they are.</summary>
internal sealed record KeepAsanaPhoto(string Gid);
