using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of another project that a project can copy.</summary>
public sealed record CloneableField(long Id, string Name, CustomFieldKind Kind, string ProjectName)
{
    /// <summary>A custom field, as the database reads it.</summary>
    public static readonly Expression<Func<CustomField, CloneableField>> FROM_FIELD = field => new CloneableField(field.Id, field.Name, field.Kind, field.Project.Name);
}
