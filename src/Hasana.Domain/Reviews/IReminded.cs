namespace Hasana.Domain.Reviews;

/// <summary>Whoever is waited on by a date, with the dates they were reminded of.</summary>
public interface IReminded
{
    /// <summary>The date they were last reminded is near; null until they are.</summary>
    DateOnly? DueSoonRemindedFor { get; set; }

    /// <summary>The date they were last told has passed; null until they are.</summary>
    DateOnly? LateRemindedFor { get; set; }
}
