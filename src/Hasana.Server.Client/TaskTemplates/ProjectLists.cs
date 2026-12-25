using Hasana.Application.Tasks;
using Hasana.Domain;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>The custom fields and tags on a project's lists, which its tasks can hold.</summary>
public sealed record ProjectLists(IReadOnlyList<CustomFieldSummary> Fields, IReadOnlyList<INamed> Tags);
