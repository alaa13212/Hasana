using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The days Asana planned a project for: its start and its due date, each null for none.</summary>
internal readonly record struct PlannedDates(DateOnly? Start, DateOnly? Due)
{
    /// <summary>Whether Asana gave the project either.</summary>
    public bool HasAny => Start is not null || Due is not null;

    /// <summary>The planned days in Asana's record of a project.</summary>
    public static PlannedDates Of(JsonNode project) => new(project["start_on"].AsDay(), project["due_on"].AsDay());
}
