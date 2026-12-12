using Hasana.Domain;

namespace Hasana.Application.Tasks;

/// <summary>An option of a Dropdown as an edit gives it: the id of one the field has, or null for a new one, and its name.</summary>
public sealed record FieldOptionAnswer(long? Id, string Name) : INamed
{
    long INamed.Id => Id ?? 0;
}
