using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's Status updates say of it today: how it is going, null for no status, and whether a Status update is past its due day.</summary>
/// <param name="HasNoneSinceReopening">Whether the project is open though its latest Status update is a Complete one, which leaves it without a status.</param>
public readonly record struct ProjectStatusReadout(StatusUpdateValue? Status, bool HasNoneSinceReopening, bool IsLate);
