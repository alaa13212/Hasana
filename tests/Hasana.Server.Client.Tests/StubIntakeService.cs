using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IIntakeService" /> whose groups the test sets.</summary>
internal sealed class StubIntakeService : IIntakeService
{
    public List<IntakeGroup> Groups { get; } =
    [
        new IntakeGroup(1, "Art",
        [
            new IntakeRow(21, "Set up the rig", WorkStatus.ToDo, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"),
                new PersonSummary(7, "Huda Karim", "huda@alnoor.example")),
        ]),
        new IntakeGroup(2, "Characters", []),
    ];

    public Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(long teamId, CancellationToken cancellationToken) =>
        teamId == Groups[0].TeamId ? Task.FromResult<IReadOnlyList<IntakeGroup>>(Groups.ToList()) : throw new RefusedException(Refusal.UnknownTeam);
}
