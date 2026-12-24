using Hasana.Application.Filtering;

namespace Hasana.Application.People;

/// <summary>What opening a person's page asks.</summary>
public sealed class PersonPageQuery
{
    /// <summary>The id of the person.</summary>
    public long PersonId { get; set; }

    /// <summary>The filter builder's conditions, which narrow the tasks; null for none.</summary>
    public FilterGroup? Where { get; set; }
}
