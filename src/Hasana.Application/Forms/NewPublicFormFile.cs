namespace Hasana.Application.Forms;

/// <summary>A file someone without an account uploads: the key of the link of the Public form it is for, the name it came with, its bytes and how many there are when the sender says.</summary>
public sealed record NewPublicFormFile(Guid Key, string Name, Stream Content, long? Length = null);
