using Hasana.Domain.Search;

namespace Hasana.Infrastructure.Mentions;

/// <summary>The words typed to find an item by name, as written and as search looks for them.</summary>
internal sealed record MentionWords(string Typed, IReadOnlyList<SearchTerm> Terms);
