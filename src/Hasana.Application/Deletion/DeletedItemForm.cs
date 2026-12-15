namespace Hasana.Application.Deletion;

/// <summary>Which deleted item to restore or purge.</summary>
public sealed class DeletedItemForm
{
    public DeletedKind Kind { get; set; }

    public long Id { get; set; }
}
