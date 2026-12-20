using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>A Delivery project and the Status update it owes.</summary>
internal sealed record ProjectOwing(StatusRow Project, StatusOwing Owing);
