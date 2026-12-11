using Hasana.Domain;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>The entities a kind of mention names, the mentioned ids among them and the page address each has, if any.</summary>
internal sealed record MentionSource<T>(IQueryable<T> Items, MentionKind Kind, long[] Ids, Func<long, string?> AddressOf) where T : class, INamed;
