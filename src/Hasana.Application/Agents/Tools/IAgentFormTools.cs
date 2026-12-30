using System.ComponentModel;
using Hasana.Application.Forms;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that read and send Forms, each as the agent's person could in the app; making, changing, opening and offering Forms is left to people.</summary>
public interface IAgentFormTools
{
    [AgentTool("list_forms", "List forms", Access = AgentAccess.ReadOnly)]
    [Description("The forms your person may send, each with the team that owns it: with projectId the open forms of a project, with teamId those the team offers for work to be asked of it, with both those that are both, and with neither every offered form. " +
                 "Read one with get_form and send it with send_form.")]
    Task<AgentPage<AgentForm>> ListFormsAsync(
        CancellationToken cancellationToken,
        [Description("A project to list the open forms of.")] long? projectId = null,
        [Description("A team to list the offered forms of.")] long? teamId = null);

    [AgentTool("get_form", "Get a form", Access = AgentAccess.ReadOnly)]
    [Description("An open form with its introduction as Markdown and its questions in order, by its formId, or by the key its link /forms/{key} ends in. Give taskId to fill it in on a task that exists: it then leaves out what the task answers already, " +
                 "and hasMoreReaders says whether sending it lets more people read the task. A question with shownForOptionIds is asked only when one of those options of an earlier question is picked. " +
                 "A Heading asks nothing. The key and version are what send_form takes.")]
    Task<AgentFormDetail> GetFormAsync(
        CancellationToken cancellationToken,
        [Description("The form's id. Give this or key.")] long? formId = null,
        [Description("The key the form's link ends in. Give this or formId.")] Guid? key = null,
        [Description("A task to fill the form in on; none to make a new one.")] long? taskId = null);

    [AgentTool("send_form", "Send a form")]
    [Description("Sends an open form as your person, by the key and version get_form gave, and answers the id of the task it made or was filled in on and the form's text for afterwards. Without taskId it makes one task, which waits where the form sends it, with your person as Requester. " +
                 "With taskId, for one task and only with a form its team offers, the answers go on that task and it is assigned to the team; a task that is with another team already is refused as AgentHandOffNotAllowed. " +
                 "Each answer names its questionId and gives only what the question's kind takes: text (one line, or Markdown for a LongText), number, date (yyyy-MM-dd), duration in hours and minutes such as 1h 30m, optionIds for a choice or YesNo, or files (name and Base64 content) and http or https links, under the size limit and the malware scan of the app. " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 "An answer to a question that is not shown does not count. Wrong or missing answers are refused with each question named, and a form changed since as FormChanged; nothing is made then. " +
                 "Your person and their agents send one form at most 60 times an hour, not counting forms filled in on a task; more is refused as FormSentTooOften, so try again later. " +
                 "MoreReadersNotConfirmed warns that more people could read a private task: tell your person, and call again with hasConfirmedReaders true only if they agree.")]
    Task<SentForm> SendFormAsync(AgentFormSending form, CancellationToken cancellationToken);
}
