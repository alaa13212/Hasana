namespace Hasana.Domain.Tasks;

/// <summary>A place in a person's Your move that a task's completing or reopening moved or marked, with how it stood before.</summary>
public sealed class MovedTaskPlace
{
    public long PersonId { get; set; }

    public long TaskId { get; set; }

    /// <summary>The rank before; null when the person had no place for the task.</summary>
    public long? RankBefore { get; set; }

    /// <summary>Whether the task showed as back to the person before.</summary>
    public bool IsBackBefore { get; set; }

    /// <summary>The rank the change left.</summary>
    public long RankAfter { get; set; }

    /// <summary>Puts <paramref name="place" /> back as it stood, unless the person moved it since; answers whether it should go, as there was none before.</summary>
    public bool PutBack(MyTaskPlace place)
    {
        if (place.Rank != RankAfter)
            return false;

        place.IsBack = IsBackBefore;
        if (RankBefore is not { } rank)
            return place.SectionId is null;

        place.Rank = rank;
        return false;
    }
}
