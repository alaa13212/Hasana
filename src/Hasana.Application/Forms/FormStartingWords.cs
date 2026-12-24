namespace Hasana.Application.Forms;

/// <summary>The words the question that names the task and the one for the Requested date start with, in the language of the page.</summary>
public readonly record struct FormStartingWords(string NameQuestion, string RequestedDateQuestion);
