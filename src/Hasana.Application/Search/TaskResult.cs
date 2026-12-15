using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>A task a search found; <c>ProjectId</c> and <c>ProjectName</c> name the project whose page shows it to the searcher, or are null when no readable project page does.</summary>
public sealed record TaskResult(long Id, string Name, WorkStatus Status, long? ProjectId, string? ProjectName);
