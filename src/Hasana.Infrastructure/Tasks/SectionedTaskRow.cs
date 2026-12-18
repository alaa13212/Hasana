using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task row and the id of the section it sits in, null when it sits in none.</summary>
internal sealed record SectionedTaskRow(long? SectionId, TaskRow Row);
