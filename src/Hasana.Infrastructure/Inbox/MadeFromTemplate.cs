using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A project just made from a project template, with the ids of its members and whether it is past its Target finish from the start.</summary>
internal sealed record MadeFromTemplate(Project Project, IReadOnlyList<long> MemberIds, bool IsPastTargetFinish);
