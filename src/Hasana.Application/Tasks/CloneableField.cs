using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field of another project that a project can copy.</summary>
public sealed record CloneableField(long Id, string Name, CustomFieldKind Kind, string ProjectName);
