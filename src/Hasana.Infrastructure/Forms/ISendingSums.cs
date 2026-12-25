using Hasana.Application.Forms;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Forms;

/// <summary>Sets the sums a browser works out before it sends a Public form, and checks their answers.</summary>
internal interface ISendingSums
{
    /// <summary>A new sum.</summary>
    SendingSum Set();

    /// <summary>Uses <paramref name="answer" /> up; refuses with <see cref="Refusal.SendingNotChecked" /> one that is missing, wrong, too old or used before.</summary>
    Task UseAsync(SumAnswer? answer, CancellationToken cancellationToken);
}
