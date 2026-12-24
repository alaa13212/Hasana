namespace Hasana.Domain.AccessRequests;

/// <summary>A row that names one project, portfolio or goal by its id, the other two ids being null.</summary>
public interface IAccessItemReference
{
    long? ProjectId { get; }

    long? PortfolioId { get; }

    long? GoalId { get; }
}
