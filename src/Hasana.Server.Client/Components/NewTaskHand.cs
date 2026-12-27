using Hasana.Application.People;

namespace Hasana.Server.Client.Components;

/// <summary>Whom a new task begun on their page is given to: the person, the ids of the teams they are in, whose projects it can go to, and the element id of the button that began it.</summary>
public sealed record NewTaskHand(PersonSummary Person, IReadOnlyList<long> TeamIds, string ButtonId);
