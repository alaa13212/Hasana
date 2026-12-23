using Hasana.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A portfolio that the projects made from a template join.</summary>
[PrimaryKey(nameof(ProjectTemplateId), nameof(PortfolioId))]
[Index(nameof(PortfolioId))]
public sealed class ProjectTemplatePortfolio
{
    public long ProjectTemplateId { get; set; }

    public long PortfolioId { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    public Portfolio Portfolio { get; set; } = null!;
}
