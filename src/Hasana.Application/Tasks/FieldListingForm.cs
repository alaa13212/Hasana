namespace Hasana.Application.Tasks;

/// <summary>What taking a field off its project's list, or putting it back, asks.</summary>
public sealed class FieldListingForm
{
    public long FieldId { get; set; }

    /// <summary>Whether the field is to be on the list.</summary>
    public bool IsListed { get; set; }
}
