using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Where an item goes: the section it lands in (null for no section), what it lands beside, and how to read an item's id.</summary>
internal readonly record struct SectionPlace<T>(long? SectionId, INeighbourMove Move, Func<T, long> IdOf);
