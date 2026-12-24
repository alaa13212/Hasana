using Hasana.Application.Portfolios;
using Hasana.Application.Tasks;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What a project template's page shows besides what the template itself holds.</summary>
/// <param name="Portfolios">The portfolios to join that the caller may read, by name.</param>
/// <param name="PrivatePortfolioCount">How many of the portfolios to join the caller may not read.</param>
public sealed record ProjectTemplateReadout(
    string Description,
    string DescriptionHtml,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<TemplateViewForm> Views,
    IReadOnlyList<TemplateMemberSummary> Members,
    IReadOnlyList<PortfolioSummary> Portfolios,
    int PrivatePortfolioCount,
    bool CanChange);
