using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Where an item goes: the move that says it, and how to read an item's id.</summary>
internal readonly record struct SectionPlace<T>(INeighbourMove Move, Func<T, long> IdOf);
