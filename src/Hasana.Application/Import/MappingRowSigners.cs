using Hasana.Application.People;

namespace Hasana.Application.Import;

/// <summary>Who signs a project row: the leads by name, whether workspace admins sign it instead, and whether the caller may.</summary>
public readonly record struct MappingRowSigners(IReadOnlyList<PersonSummary> Leads, bool IsAdmins, bool CanSignOff);
