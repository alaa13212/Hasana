using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tests;

/// <summary>What a form's rules refuse it for, for tests to compare.</summary>
internal static class FormRefusals
{
    public static IReadOnlyList<Refusal> Of(object form) => RefusalRules.Check(form).Select(found => found.Refusal).ToList();
}
