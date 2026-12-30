using Bunit;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Answers and checks the warning about the Rules that use something about to be removed.</summary>
internal static class RuleUseAnswers
{
    /// <summary>Has one Rule, Tag it, use whatever is asked about.</summary>
    public static void AnswerOneRuleUse(this FakeRemoteServer server) =>
        server.Answer<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default), new RulesAndFormsInUse([new RuleInUse(4, "Tag it", "Launch", HasToStop: true)], 0, 0));

    /// <summary>Checks that the expected list names the Rule and that the last question was about the expected things; answers the question.</summary>
    public static RuleUseQuery AssertNamesRuleUse<T>(this IRenderedComponent<T> screen, FakeRemoteServer server, (string ListId, RuleThing Thing, long[] Ids) expected) where T : IComponent
    {
        Assert.Contains("Tag it", screen.Find($"#{expected.ListId}-4").TextContent, StringComparison.Ordinal);
        RuleUseQuery asked = server.Sent<IRuleUseService, RuleUseQuery>(service => service.FindRulesAndFormsUsingAsync(default!, default))[^1];
        Assert.Equal(expected.Thing, asked.Thing);
        Assert.Equal(expected.Ids, asked.Ids);
        return asked;
    }
}
