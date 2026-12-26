using Hasana.Application.Rules;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a test of the pages that list and make Rules stands on: the browser they use and a server that saves a Rule.</summary>
public abstract class RuleScreenContextBase : LocalisedContextBase
{
    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    protected RuleScreenContextBase()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<IRuleService, SavedRule>(service => service.SaveRuleAsync(default!, default), new SavedRule(83, 1));
    }

    protected RuleForm Saved() => Server.Sent<IRuleService, RuleForm>(service => service.SaveRuleAsync(default!, default))[^1];
}
