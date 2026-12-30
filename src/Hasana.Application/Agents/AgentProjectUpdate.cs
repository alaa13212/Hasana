using System.ComponentModel;
using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent updating a project asks, each part left out to keep it: the Overview text, <c>OwnerId</c>, the Project owner, 0 for none, and a Delivery project's <c>Start</c> date and
///     <c>TargetFinish</c>, each with its date left out to clear it.
/// </summary>
public sealed record AgentProjectUpdate(
    [property: Description("The project to change.")]
    long ProjectId,
    [property: Description("A new Overview text as Markdown, in place of the whole old one.")]
    string? Description = null,
    [property: Description("The new Project owner; 0 for none.")]
    long? OwnerId = null,
    [property: Description("A Delivery project's start date; no date clears it.")]
    DateUpdate? Start = null,
    [property: Description("A Delivery project's Target finish; no date clears it.")]
    DateUpdate? TargetFinish = null);
