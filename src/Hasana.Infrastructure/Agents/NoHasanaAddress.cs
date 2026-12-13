using Hasana.Application.Agents;

namespace Hasana.Infrastructure.Agents;

/// <summary>The address outside any host that serves pages, where no agent is connected.</summary>
internal sealed class NoHasanaAddress : IHasanaAddress
{
    public string Root => throw new InvalidOperationException("Hasana's address is known only where pages are served.");
}
