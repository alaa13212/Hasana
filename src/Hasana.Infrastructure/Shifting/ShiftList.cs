using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>The dependent tasks a shift moved and those it left in conflict.</summary>
internal sealed record ShiftList(IReadOnlyList<ShiftedTask> Shifted, IReadOnlyList<KeptTask> Kept);
