// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Application.Agents;

/// <summary>An open Form with its questions as an agent fills it in: the key and version to send it by, its introduction as Markdown, and nothing of its project.</summary>
public sealed record AgentFormDetail(long Id, Guid Key, int Version, string Name, string Introduction, IReadOnlyList<AgentFormQuestion> Questions)
{
    /// <summary>Whether sending it on the task asked for lets more people read the task or its subtasks; none for a Form that makes a task.</summary>
    public bool? HasMoreReaders { get; init; }

    /// <summary><paramref name="form" /> with <paramref name="introduction" /> as Markdown, less the date that somebody else settles for the task it is filled in on.</summary>
    public static AgentFormDetail From(OpenFormView form, string introduction)
    {
        bool isDateSettled = form.Task is { IsDateSettled: true };
        return new AgentFormDetail(form.Id, form.Key, form.Version, form.Name, introduction,
            form.Questions.Where(question => !isDateSettled || question.Fills != FormAnswerPlace.RequestedDate).Select(AgentFormQuestion.From).ToList())
        {
            HasMoreReaders = form.Task?.HasMoreReaders,
        };
    }
}
