using Hasana.Application.Agents.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Agents;

/// <summary>What runs each set of tools for one call.</summary>
internal sealed class AgentToolSets(IServiceProvider services) : IAgentToolSets
{
    public IAgentPersonTools Person => Create<AgentPersonTools>();

    public IAgentReadTools Reading => Create<AgentReadTools>();

    public IAgentWriteTools Writing => Create<AgentWriteTools>();

    public IAgentDecisionTools Decisions => Create<AgentDecisionTools>();

    public IAgentExpectedTools Expected => Create<AgentExpectedTools>();

    public IAgentFormTools Forms => Create<AgentFormTools>();

    public IAgentGoalTools Goals => Create<AgentGoalTools>();

    public IAgentInboxTools Inbox => Create<AgentInboxTools>();

    public IAgentIntakeTools Intake => Create<AgentIntakeTools>();

    public IAgentPortfolioTools Portfolios => Create<AgentPortfolioTools>();

    public IAgentProjectTools Projects => Create<AgentProjectTools>();

    public IAgentReviewTools Reviews => Create<AgentReviewTools>();

    public IAgentRuleTools Rules => Create<AgentRuleTools>();

    public IAgentTemplateTools Templates => Create<AgentTemplateTools>();

    public IAgentWizardTools Wizards => Create<AgentWizardTools>();

    private T Create<T>() => ActivatorUtilities.CreateInstance<T>(services);
}
