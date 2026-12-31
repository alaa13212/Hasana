namespace Hasana.Application.Agents.Tools;

/// <summary>
///     Everything an agent and the CLI can do in Hasana, one property for each set of tools: the MCP server implements it and the CLI
///     makes its commands from it.
/// </summary>
public interface IAgentToolSets
{
    IAgentPersonTools Person { get; }

    IAgentReadTools Reading { get; }

    IAgentWriteTools Writing { get; }

    IAgentDecisionTools Decisions { get; }

    IAgentExpectedTools Expected { get; }

    IAgentFormTools Forms { get; }

    IAgentGoalTools Goals { get; }

    IAgentInboxTools Inbox { get; }

    IAgentIntakeTools Intake { get; }

    IAgentPortfolioTools Portfolios { get; }

    IAgentProjectTools Projects { get; }

    IAgentReviewTools Reviews { get; }

    IAgentRuleTools Rules { get; }

    IAgentTemplateTools Templates { get; }

    IAgentWizardTools Wizards { get; }
}
