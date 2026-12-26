namespace Hasana.Infrastructure.Attachments;

/// <summary>A text of one owner, as it is stored, that is copied to another.</summary>
internal readonly record struct TextCopy(TextOwner From, TextOwner To, string Text);
