using Hasana.Application.Tasks;

namespace Hasana.Application.Selections;

/// <summary>A Custom field on the list of a project that all the selected tasks share.</summary>
public sealed record SelectionField(string ProjectName, CustomFieldSummary Field);
