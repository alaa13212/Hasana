namespace Hasana.Infrastructure.Import;

/// <summary>How words of a rich text stand out.</summary>
[Flags]
internal enum Emphasis
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Strikethrough = 4,
}
