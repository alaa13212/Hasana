using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>What is sent through a Form: the answers, and what someone without an account gave as their name and email, null for someone signed in.</summary>
internal readonly record struct FormContent(FormFilling Filling, SenderContact? Contact = null)
{
    /// <summary>The description of the task, read already; null when it is still to be read, as it is for someone signed in.</summary>
    public FormDescription? Description { get; init; }
}
