namespace Hasana.Domain.Tasks;

/// <summary>A value for a field; only the part of the field's kind is set.</summary>
public interface IFieldAnswer
{
    string? Text { get; }

    decimal? Number { get; }

    /// <summary>The id of the chosen option of a Dropdown field.</summary>
    long? OptionId { get; }

    /// <summary>The day of a Date field.</summary>
    DateOnly? Date { get; }

    /// <summary>The length of a Duration field, in seconds.</summary>
    int? Seconds { get; }
}
