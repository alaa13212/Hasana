using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Extensions;

internal static class StartDateFaultExtensions
{
    /// <summary>The <see cref="Refusal" /> that <paramref name="fault" /> stands for; null for none.</summary>
    public static Refusal? ToRefusal(this StartDateFault fault) => fault switch
    {
        StartDateFault.InIntake => Refusal.StartDateNotInIntake,
        StartDateFault.NoDueDate => Refusal.StartDateNeedsDueDate,
        StartDateFault.AfterDueDate => Refusal.StartDateAfterDueDate,
        StartDateFault.Milestone => Refusal.StartDateNotOnMilestone,
        _ => null,
    };
}
