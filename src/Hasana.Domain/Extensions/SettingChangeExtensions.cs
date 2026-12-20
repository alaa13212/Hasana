using Hasana.Domain.Activity;
using Hasana.Domain.People;

namespace Hasana.Domain.Extensions;

public static class SettingChangeExtensions
{
    /// <summary>Records that <paramref name="person" /> made each of <paramref name="changes" /> at <paramref name="at" />.</summary>
    public static void RecordAuthor(this IEnumerable<SettingChangeBase> changes, Person person, DateTimeOffset at)
    {
        foreach (SettingChangeBase change in changes)
            change.RecordAuthor(person, at);
    }
}
