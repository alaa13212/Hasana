namespace Hasana.Domain.Tasks;

/// <summary>A value for a field; only the part of the field's kind is set.</summary>
public interface IFieldAnswer
{
    string? Text { get; }

    decimal? Number { get; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    long? OptionId { get; }
}
