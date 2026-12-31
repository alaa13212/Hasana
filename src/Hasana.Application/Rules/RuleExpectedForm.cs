using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Rules;

/// <summary>An Expected deliverable a Rule adds to a task, as it is chosen.</summary>
public sealed class RuleExpectedForm : ExpectedDeliverableFormBase
{
    /// <summary>An item with the same answers that can be changed on its own.</summary>
    public RuleExpectedForm Copy() => (RuleExpectedForm)MemberwiseClone();

    /// <summary>The answers that ask for <paramref name="values" />, to be changed.</summary>
    public static RuleExpectedForm From(ExpectedDeliverableValues values)
    {
        RuleExpectedForm form = new();
        form.Fill(values);
        return form;
    }
}
