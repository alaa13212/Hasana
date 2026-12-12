using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A tag as it shows on a task.</summary>
public sealed record TagSummary(long Id, string Name, TagColour Colour);
