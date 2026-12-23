using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TagExtensions
{
    /// <summary>The one of <paramref name="tags" /> named <paramref name="name" />, or a new tag of that name in the colour fewest of the colours <paramref name="readTaken" /> gives have.</summary>
    public static async Task<Tag> FindOrMakeAsync(this IQueryable<Tag> tags, string name, Func<Task<List<TagColour>>> readTaken, CancellationToken cancellationToken) =>
        await tags.WhereNameIs(tag => tag.Name, name).SingleOrDefaultAsync(cancellationToken) ?? new Tag { Name = name, Colour = Tag.LeastUsedColour(await readTaken()) };
}
