namespace Hasana.Application.Forms;

/// <summary>What sending a Form came to: the id of the task it made or was filled in on and the Form's text for afterwards, empty for none.</summary>
public sealed record SentForm(long TaskId, string AfterSending);
