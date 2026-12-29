using System.ComponentModel;
using Hasana.Application.Agents.Tools;

namespace Hasana.Application.Portfolios;

/// <summary>What changing what a portfolio lists asks: the projects and nested portfolios to add and those to remove.</summary>
public sealed class PortfolioItemsForm
{
    [Description("The portfolio to change.")]
    [Needed]
    public long PortfolioId { get; set; }

    /// <summary>The ids of the projects to add, after those listed already.</summary>
    [Description("Projects to add.")]
    public IReadOnlyList<long> AddedProjectIds { get; set; } = [];

    /// <summary>The ids of the projects to remove.</summary>
    [Description("Projects to remove.")]
    public IReadOnlyList<long> RemovedProjectIds { get; set; } = [];

    /// <summary>The ids of the portfolios to nest, after those listed already.</summary>
    [Description("Portfolios to nest.")]
    public IReadOnlyList<long> AddedPortfolioIds { get; set; } = [];

    /// <summary>The ids of the nested portfolios to remove.</summary>
    [Description("Nested portfolios to remove.")]
    public IReadOnlyList<long> RemovedPortfolioIds { get; set; } = [];
}
