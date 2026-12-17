namespace Hasana.Infrastructure.Branding;

/// <summary>The job that forgets the file under <paramref name="Key" /> when no logo came to hold it.</summary>
internal sealed record ReleaseLogoFile(string Key);
