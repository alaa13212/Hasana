using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskNameLabels(HasanaDbContext db, IWorkChanges changes, IVisibility visibility, ITaskTagging tagging, ITaskFieldAnswers answers) : ITaskNameLabels
{
    public async Task TakeFromNamesAsync(IReadOnlyList<TaskItem> tasks, CancellationToken cancellationToken)
    {
        List<TaskItem> bracketed = tasks.Where(task => task.Name.Contains('[')).ToList();
        if (bracketed.Count == 0)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> homeIds = await db.ReadableHomeIdsOf(scope, bracketed[0].Id).Distinct().ToListAsync(cancellationToken);
        List<Tag> tags = await db.TagsListedBy(homeIds).AsNoTracking().ToListAsync(cancellationToken);
        List<CustomField> fields = await db.FieldsListedBy(homeIds).AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => field.Kind == CustomFieldKind.Dropdown)
            .ToListAsync(cancellationToken);
        foreach (TaskItem task in bracketed)
        {
            NameLabels labels = new(tags, fields);
            string name = BracketedWords.TakeOut(task.Name, labels.TryTake);
            if (name.Length == 0 || name == task.Name)
                continue;

            task.Name = name;
            await tagging.PutOnAsync(labels.TagIds, [task.Id], cancellationToken);
            await answers.SetAsync(task, labels.Answers, cancellationToken);
        }
    }

    /// <summary>What the brackets of one name give, of the Tags and Dropdowns its task may have.</summary>
    private sealed class NameLabels(IReadOnlyList<Tag> tags, IReadOnlyList<CustomField> fields)
    {
        public HashSet<long> TagIds { get; } = new();

        public Dictionary<CustomField, FieldAnswer> Answers { get; } = new();

        /// <summary>Takes the Tag and the option named <paramref name="words" />; false when there is neither.</summary>
        public bool TryTake(string words)
        {
            bool isOption = TryTakeOption(words);
            if (tags.FirstOrDefault(tag => IsNamed(tag.Name, words)) is not { } named)
                return isOption;

            TagIds.Add(named.Id);
            return true;
        }

        private static bool IsNamed(string name, string words) => name.Equals(words, StringComparison.OrdinalIgnoreCase);

        private bool TryTakeOption(string words)
        {
            List<CustomFieldOption> named = fields.SelectMany(field => field.Options).Where(option => IsNamed(option.Name, words)).ToList();
            if (named is not [{ } option])
                return false;

            CustomField field = fields.Single(item => item.Id == option.CustomFieldId);
            FieldAnswer answer = default(FieldAnswer) with { OptionId = option.Id };
            return Answers.TryAdd(field, answer) || Answers[field] == answer;
        }
    }
}
