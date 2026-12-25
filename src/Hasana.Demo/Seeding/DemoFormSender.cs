using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Demo.Data;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Demo.Seeding;

/// <summary>Sends tasks through the demo's Forms.</summary>
internal sealed class DemoFormSender(DemoScript script, IServiceProvider services)
{
    /// <summary>Fills in the Form <paramref name="task" /> names with its answers; the id of the task it made.</summary>
    public async Task<long> SendAsync(DemoTask task)
    {
        long formId = script.IdOf(DemoKind.FORM, task.Form!);
        Guid key = await services.GetRequiredService<HasanaDbContext>().Forms.Where(form => form.Id == formId).Select(form => form.LinkKey).SingleAsync();
        IFormService forms = services.GetRequiredService<IFormService>();
        OpenFormView form = await forms.GetOpenFormAsync(key, default);
        List<SubmittedAnswer> answers = form.Questions.Where(question => question.Fills == FormAnswerPlace.Name)
            .Select(question => new SubmittedAnswer { QuestionId = question.Id, Text = task.Name }).ToList();
        foreach ((string label, JsonElement value) in task.Answers)
        {
            FormQuestionView question = form.Questions.FirstOrDefault(item => item.Label == label) ?? throw new InvalidOperationException($"The Form {form.Name} does not ask \"{label}\".");
            answers.Add(AnswerOf(question, value));
        }

        return (await forms.SendAsync(new FormSubmission { Key = key, Version = form.Version, Answers = answers }, default)).TaskId;
    }

    private SubmittedAnswer AnswerOf(FormQuestionView question, JsonElement value)
    {
        SubmittedAnswer answer = new() { QuestionId = question.Id };
        switch (question.Kind)
        {
            case FormQuestionKind.Number:
                answer.Number = value.GetDecimal();
                break;
            case FormQuestionKind.Date:
                answer.Date = script.Days.DateOf(value.GetInt32());
                break;
            case FormQuestionKind.YesNo:
                answer.OptionIds = [question.Options.First(option => option.IsYes == value.GetBoolean()).Id];
                break;
            case FormQuestionKind.SingleChoice or FormQuestionKind.MultipleChoice:
                IEnumerable<string?> names = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => item.GetString()) : [value.GetString()];
                answer.OptionIds = names.Select(name => question.Options.First(option => option.Name == name).Id).ToList();
                break;
            default:
                answer.Text = value.GetString();
                break;
        }

        return answer;
    }
}
