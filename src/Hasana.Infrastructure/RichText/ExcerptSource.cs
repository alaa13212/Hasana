namespace Hasana.Infrastructure.RichText;

/// <summary>A text to show the start of; nothing is shown of one that only shows or links the files of <paramref name="OwnFileIds" />.</summary>
internal readonly record struct ExcerptSource(string Markdown, IReadOnlyCollection<long> OwnFileIds);
