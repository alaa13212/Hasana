namespace Hasana.Domain.Tasks;

/// <summary>One choice of a Dropdown field, whether a project's custom field or a Portfolio field.</summary>
public interface IFieldOption : INamed
{
    new string Name { get; set; }

    /// <summary>Where the option stands among its field's options, counting from 1.</summary>
    int Position { get; set; }
}
