using Hasana.Domain.People;

namespace Hasana.Application.Projects;

/// <summary>What is read beside the review rules of a project or project template: the people every review takes an Approve from, and whether the caller may change the rules.</summary>
public readonly record struct ReviewRulesReadout(IEnumerable<Person> RequiredReviewers, bool CanEdit);
