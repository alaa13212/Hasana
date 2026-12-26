namespace Hasana.Application.Forms;

/// <summary>The picture with <paramref name="Id" /> in the introduction of the Public form whose link has <paramref name="Key" />.</summary>
public sealed record PublicFormPicture(Guid Key, long Id);
