using Hasana.Application.Refusals;
using Hasana.Domain.Slack;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of names of emoji in Slack, with or without colons; an empty one is fine.</summary>
public sealed class EmojiNamesAttribute() : RefusalAttributeBase(Refusal.InvalidLeaveEmoji)
{
    public override bool IsValid(object? value) => value is IReadOnlyList<string?> names && names.All(name => name is not null && SlackEmoji.IsName(SlackEmoji.NameIn(name)));
}
