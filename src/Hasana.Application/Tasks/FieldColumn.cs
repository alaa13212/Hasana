using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A Custom field that a project's List view can show as a column.</summary>
public sealed record FieldColumn(long Id, string Name, CustomFieldKind Kind) : INamed
{
    /// <summary>The column of a field, as the database reads it.</summary>
    public static readonly Expression<Func<CustomField, FieldColumn>> FROM_FIELD = field => new FieldColumn(field.Id, field.Name, field.Kind);
}
