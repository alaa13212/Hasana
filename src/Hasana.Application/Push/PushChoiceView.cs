using Hasana.Domain.Inbox;
using Hasana.Domain.Push;

namespace Hasana.Application.Push;

/// <summary>Whether the notices of <paramref name="Topic" /> go to a person's Push devices.</summary>
public sealed record PushChoiceView(NoticeTopic Topic, bool IsOn)
{
    /// <summary>One for each topic, in their order: as <paramref name="chosen" /> says, else as it is at first.</summary>
    public static IReadOnlyList<PushChoiceView> ListOf(IReadOnlyCollection<PushChoice> chosen) => Enum.GetValues<NoticeTopic>()
        .Select(topic => new PushChoiceView(topic, chosen.FirstOrDefault(choice => choice.Topic == topic)?.IsOn ?? PushChoice.IsOnAtFirst(topic))).ToList();
}
