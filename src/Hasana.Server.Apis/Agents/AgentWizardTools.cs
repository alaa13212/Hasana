using System.ComponentModel;
using Hasana.Application.Agents;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that ask, read and answer Wizard rounds, each as the agent's person could in the app.</summary>
[McpServerToolType]
internal sealed class AgentWizardTools(IAgentWizardRounds rounds)
{
    [McpServerTool(Name = "add_wizard_round", Title = "Ask a Wizard round", UseStructuredContent = true)]
    [Description("Adds a Wizard round to a task: a Decision Wizard questions file that people answer in Hasana, one question at a time. content is the JSON text of the file, at most 1 MB, and name its name. " +
                 "personIds are the ids of the people asked to answer, at most 200, your own person's (whoami) too; someone who could not read the task follows it from then on, and with none the round waits for nobody. Those asked are told, your own person included, and whoever asked is told of each finished set. " +
                 "The file is { config: { title, tagline }, questions: [...] }. A question has an id of its own, a section and a title, and may have question, context, because, links, skip (false to take no skipping), custom (false to take no typed answer) and detail or extra for evidence. Without a type it is a single choice of its options (labels, or up to 3 objects with label and text), with followups that open on the answers in when; " +
                 "type batch asks one of its options for each of its items (id, label); type number takes min, max, step and unit; type rank puts 2 to 10 options in order; type bracket plays 4 to 32 options off in pairs. recommend names the answer you suggest. Brainstorm files, backups and bare lists of questions are refused. " +
                 "The file is checked first: when it is wrong nothing is added, and the refusal WrongWizardRound lists what is wrong with the file and the first mistake of each question, so mend them all and send it again. " +
                 "A round is never corrected or closed by a tool: send a new one, and ask a person to close the wrong one. Read the answers with get_wizard_round when you like; the id is the round's attachment.")]
    public async Task<CreatedItem> AddRoundAsync(NewAgentWizardRound round, CancellationToken cancellationToken) => new(await rounds.AddAsync(round, cancellationToken));

    [McpServerTool(Name = "get_wizard_round", Title = "Read a Wizard round", ReadOnly = true, UseStructuredContent = true)]
    [Description("A Wizard round, by the id of its attachment as get_task lists it: its questions, whether it is closed, and in people everyone asked or who has begun, with their state (NotStarted, Answering, Finished) and how many questions they answered. " +
                 "answers has what a person finished, by questionId and lineId (a row of a question): a choice, typed words, a number, an order or the winners of a bracket, with a note; a question left open is not among them. Answers nobody finished stay hidden, except those of the person you act for, which are in mine as they stand. " +
                 "isByAgent marks an answer an agent gave. A picture that the file itself holds is left out; get the file with get_attachment_link to see it. NotWizardRound says that the attachment is no round, such as an answers file.")]
    public Task<AgentWizardRound> GetRoundAsync([Description("The id of the attachment that is the round.")] long attachmentId, CancellationToken cancellationToken) => rounds.GetAsync(attachmentId, cancellationToken);

    [McpServerTool(Name = "answer_wizard_round", Title = "Answer a Wizard round")]
    [Description("Answers questions of a Wizard round for the person you act for, in their own set, each marked as yours; at most 100 in one call, all saved or none. Give each answer the questionId of a question or follow-up, and lineId for a row, with one of choice (an option's label), typed, number, order (every label, best first) or winners with choice (each match of a bracket in turn, and the one left), and a note if you like. " +
                 "Only what the person left open takes an answer: where they answered or put a note it is refused as WizardAnswerNotOpen. You may change your own answers, or take one back by sending its ids alone, until the set is first finished; a change that would close a follow-up the person answered or put a note on is refused as WizardFollowUpAnswered, so leave that answer as it is. " +
                 "shouldFinish finishes the set once the answers are saved, with what is still open left open: everyone who reads the task then sees it, whoever asked is told, and the person is no longer waited for. Answers may be left out to only finish. A closed round is refused as WizardRoundClosed. " +
                 "This is for Wizard rounds only: no tool gives a verdict or answers a Decision request.")]
    public Task AnswerRoundAsync(AgentWizardAnswers answers, CancellationToken cancellationToken) => rounds.AnswerAsync(answers, cancellationToken);
}
