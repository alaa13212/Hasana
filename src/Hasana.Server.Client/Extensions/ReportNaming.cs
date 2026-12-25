using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the words for a number of a Report are made with.</summary>
/// <param name="NameOf">What a thing of a type with an id is called.</param>
/// <param name="ReaderId">The id of the person reading; null while that is not known.</param>
public readonly record struct ReportNaming(Func<FilterValueType, long, string> NameOf, long? ReaderId);
