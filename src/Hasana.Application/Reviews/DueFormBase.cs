using System.Text.Json.Serialization;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What asks somebody to answer by a date, which can newly be chosen only from today on.</summary>
public abstract class DueFormBase
{
    /// <summary>The first day that can be picked, as known where the date is picked; null where it is not known.</summary>
    [JsonIgnore]
    public EarliestDue? EarliestDue { get; set; }

    /// <summary>Whether the date picked is before the first day that can be.</summary>
    [JsonIgnore]
    public bool IsDueInPast => EarliestDue?.IsBrokenBy(AskedDue) == true;

    /// <summary>The date the answer is wanted by; null for none picked.</summary>
    protected abstract DateOnly? AskedDue { get; }
}
