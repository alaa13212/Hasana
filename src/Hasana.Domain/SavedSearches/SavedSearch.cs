using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.SavedSearches;

/// <summary>A search, its words, filter, scope and number of a Report, that a person keeps under a name in their own sidebar.</summary>
[Index(nameof(OwnerId), nameof(Position))]
[Index(nameof(LinkKey), IsUnique = true)]
public sealed class SavedSearch : IPositioned
{
    /// <summary>The longest name a saved search has.</summary>
    public const int MAX_NAME_LENGTH = 100;

    /// <summary>The longest words a saved search holds, and a search takes.</summary>
    public const int MAX_TEXT_LENGTH = 200;

    public long Id { get; set; }

    /// <summary>What the link of the saved search names it by; whoever has it may open the search.</summary>
    public Guid LinkKey { get; private set; } = Guid.NewGuid();

    public long OwnerId { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the saved search stands among its owner's, counting from 1.</summary>
    public int Position { get; set; }

    [StringLength(MAX_TEXT_LENGTH)] public string Text { get; set; } = string.Empty;

    /// <summary>The filter builder's conditions as a filter address writes them; null for none.</summary>
    public string? FilterText { get; set; }

    /// <summary>The place the search is limited to as a search address writes it, such as <c>project:12</c>; null for the whole workspace.</summary>
    public string? ScopeText { get; set; }

    /// <summary>The number of a Report whose tasks it lists as a search address writes it; null for none.</summary>
    public string? ReportText { get; set; }

    public Person Owner { get; set; } = null!;
}
