namespace Hasana.Domain.Reviews;

/// <summary>A round whose Author is told once that its date passed.</summary>
public interface IAuthorReminded
{
    /// <summary>The date the Author was last told has passed; null until they are.</summary>
    DateOnly? AuthorLateRemindedFor { get; set; }
}
