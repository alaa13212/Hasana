namespace Hasana.Domain.Search;

/// <summary>One word of a search, as the spellings that count as it: the word itself and, for Arabic, the word without its attached prefixes.</summary>
public sealed record SearchTerm(IReadOnlyList<string> Variants);
