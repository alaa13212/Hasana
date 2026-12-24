using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>A Form, read with its project and questions, as it is sent: its answers, the name of the sender, and the ids of the Tags its project lists.</summary>
internal readonly record struct FormSending(Form Form, FormFilling Filling, string Sender, IReadOnlySet<long> ListedTagIds);
