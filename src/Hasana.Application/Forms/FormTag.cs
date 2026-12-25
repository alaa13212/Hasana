using System.Linq.Expressions;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Forms;

/// <summary>A Tag an option of a Form may add, and whether the Form's project lists it now; one it does not is added to no task.</summary>
public sealed record FormTag(long Id, string Name, bool IsListed)
{
    /// <summary>A Tag with whether the project with <paramref name="projectId" /> lists it, as the database reads it.</summary>
    public static Expression<Func<Tag, FormTag>> ListedBy(long projectId) => tag => new FormTag(tag.Id, tag.Name, tag.Listings.Any(listing => listing.ProjectId == projectId));

    /// <summary>The Tag of <paramref name="listed" />, read with it, which the project made from the template lists.</summary>
    public static FormTag From(ProjectTemplateTag listed) => new(listed.TagId, listed.Tag.Name, IsListed: true);
}
