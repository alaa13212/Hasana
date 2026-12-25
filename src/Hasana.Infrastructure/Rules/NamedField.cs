using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>Custom fields of any project that are of one kind and have a name, lower-cased, in common.</summary>
internal readonly record struct NamedField(string Name, CustomFieldKind Kind);
