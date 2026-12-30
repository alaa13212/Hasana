using Hasana.Application.Rules;

namespace Hasana.Server.Apis.Tests.Extensions;

internal static class RuleBranchFormExtensions
{
    /// <summary><paramref name="branch" /> with <paramref name="inner" /> at its end.</summary>
    public static RuleBranchForm With(this RuleBranchForm branch, params RuleBranchForm[] inner)
    {
        branch.Branches = [.. inner];
        return branch;
    }
}
