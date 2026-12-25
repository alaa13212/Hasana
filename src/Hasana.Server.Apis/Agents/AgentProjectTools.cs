using System.ComponentModel;
using Hasana.Application.Agents;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that make projects and arrange their sections, each as the agent's person could in the app; deleting a project or a section is left to people.</summary>
[McpServerToolType]
internal sealed class AgentProjectTools(IAgentProjectWriter writer)
{
    [McpServerTool(Name = "create_project", Title = "Create a project", UseStructuredContent = true)]
    [Description("Creates a project, kind Delivery (the default) or Backlog, owned by the team teamId, on whose projects the person must work (ProjectChangeNotAllowed otherwise). " +
                 "It may have a description as Markdown (Mentions are links such as [Huda](hasana:person/12)), an ownerId, the Project owner, who works on the team's projects and is the person you act for when left out, " +
                 "a startDate and targetFinish, for a Delivery project only, a visibility, Public or Private, and the names of its first sections in order, at most 100. " +
                 "No tool changes the visibility later, so ask the person when it matters. Everything the call does happens, or nothing does. " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 "With templateId, a project template from list_project_templates, the project is made from it: it then takes only teamId, name, ownerId, startDate, targetFinish and roles, and kind, description, visibility and sections are refused as AgentPartNotWithTemplate. " +
                 "Each of roles names a Template role by roleId and who fills it, a personId or a teamId; a role left out is skipped. The Rules of the template are on from the start, and its Forms arrive closed. " +
                 "The answer has the id and the sections, and fromTemplate names what was skipped or left out: skippedRoles, people, portfolios, required reviewers who are deactivated (leftOutReviewers), Forms that send to no team, Rules to fix, Task templates in part or with a task nobody gets because of who fills its role (partialTaskTemplates), and hasUsualReviewRules when the template's review rules were not applied; tell the person of these.")]
    public Task<AgentMadeProject> CreateProjectAsync(NewAgentProject project, CancellationToken cancellationToken) => writer.CreateProjectAsync(project, cancellationToken);

    [McpServerTool(Name = "change_sections", Title = "Change a project's sections", UseStructuredContent = true)]
    [Description("Renames, adds and reorders the sections of a project the person may change, in that order and all or none; get_project lists them with their ids. " +
                 "rename gives sections new names; add makes sections of these names, one after another: last by default, first with addPlace.isAtStart, or after the section addPlace.afterSectionId; " +
                 "move puts each sectionId where its place says in the same way, one move after another. Each list takes at most 100 entries in one call. No tool deletes a section. The answer lists all the sections in order.")]
    public async Task<AgentPage<AgentNamed>> ChangeSectionsAsync(AgentSectionsChange change, CancellationToken cancellationToken) => new(await writer.ChangeSectionsAsync(change, cancellationToken));
}
