using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>A Form, read with its project and questions, as it is sent: its answers, the name of the sender, empty when nobody signed in gave none, and the ids of the Tags its project lists.</summary>
internal readonly record struct FormSending(Form Form, FormFilling Filling, string Sender, IReadOnlySet<long> ListedTagIds)
{
    /// <summary>What someone without an account gave as their name and email; null for someone signed in.</summary>
    public SenderContact? Contact { get; init; }
}
