namespace Hasana.Infrastructure.People;

/// <summary>The job that forgets the copies under <paramref name="Key" /> when no Person picture holds them.</summary>
internal sealed record ReleasePersonPicture(string Key);
