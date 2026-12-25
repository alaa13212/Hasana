using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Drafts;

/// <summary>The ids of the items of drafts to read and what the caller may read.</summary>
internal readonly record struct AskedDraftItems(long[] Ids, ReadScope Scope);
