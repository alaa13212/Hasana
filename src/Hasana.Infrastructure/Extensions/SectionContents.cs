namespace Hasana.Infrastructure.Extensions;

/// <summary>What a section being removed holds, and what already sits in no section.</summary>
internal readonly record struct SectionContents<T>(IReadOnlyList<T> Held, IReadOnlyList<T> Loose);
