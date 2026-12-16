namespace Hasana.Application.Attachments;

/// <summary>The job that forgets the file under <paramref name="Key" /> once neither a posted place nor a draft holds it.</summary>
public sealed record ReleaseAttachmentContent(string Key);
