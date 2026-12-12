namespace Hasana.Application.Attachments;

/// <summary>The job that forgets the file under <paramref name="Key" /> once no attachment of a posted place holds it.</summary>
public sealed record ReleaseAttachmentContent(string Key);
