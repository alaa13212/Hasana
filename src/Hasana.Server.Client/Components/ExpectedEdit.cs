using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Forms;

namespace Hasana.Server.Client.Components;

/// <summary>What the person sets on an Expected deliverable in a form, kept while the task stays open.</summary>
public sealed class ExpectedEdit
{
    private readonly LiveGuard<ExpectedDeliverableValues> _guard = new();

    /// <summary>The answers.</summary>
    public ExpectedDeliverableForm Form { get; }

    /// <summary>The Expected deliverable as the answers started from it.</summary>
    public ExpectedDeliverableView Item { get; private set; }

    /// <summary>Whether the person changed any answer.</summary>
    public bool IsChanged => _guard.IsChanged(Form.ToValues());

    private ExpectedEdit(ExpectedDeliverableView item, ExpectedDeliverableForm form)
    {
        (Item, Form) = (item, form);
        _guard.Filled(form.ToValues());
    }

    /// <summary>The edit that adds one to the task with <paramref name="taskId" />.</summary>
    public static ExpectedEdit New(long taskId) => new(ExpectedDeliverableView.NEW, new ExpectedDeliverableForm { TaskId = taskId });

    /// <summary>The edit that changes <paramref name="item" /> of the task with <paramref name="taskId" />.</summary>
    public static ExpectedEdit Of(ExpectedDeliverableView item, long taskId) => new(item, ExpectedDeliverableForm.From(item, taskId));

    /// <summary>Goes on from <paramref name="latest" />, which somebody else made of the same one, keeping what the person changed.</summary>
    public void Take(ExpectedDeliverableView latest)
    {
        Item = latest;
        Form.Take(latest.Values);
        _guard.Filled(latest.Values);
    }
}
