namespace Hasana.Application.Tasks;

/// <summary>What creating a custom field asks, with the project that gets it.</summary>
public sealed class NewCustomFieldForm : NewFieldFormBase
{
    public long ProjectId { get; set; }
}
