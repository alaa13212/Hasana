using Hasana.Domain.People;

namespace Hasana.Domain.Tasks;

/// <summary>A fold of one group of a person's My Tasks that they left open; nobody else sees it.</summary>
public sealed class MyTaskFold
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The person's own section the fold is in; null for Recently assigned.</summary>
    public long? SectionId { get; set; }

    public MyTaskFoldKind Kind { get; set; }

    public Person Person { get; set; } = null!;

    public MyTaskSection? Section { get; set; }
}
