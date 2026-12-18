using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A field the builder offers: a built-in one, or a Custom field by name and kind.</summary>
public sealed record FilterFieldOption(FilterField Field, string? CustomName = null, CustomFieldKind? CustomKind = null);
