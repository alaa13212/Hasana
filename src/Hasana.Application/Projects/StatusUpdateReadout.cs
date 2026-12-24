using Hasana.Application.Likes;

namespace Hasana.Application.Projects;

/// <summary>What is read beside a Status update to show it in full; its Markdown parts are empty unless <paramref name="CanEdit" />.</summary>
/// <param name="CanEdit">Whether the reader may change it.</param>
public readonly record struct StatusUpdateReadout(bool CanEdit, string CurrentProgress, string CurrentProgressHtml, string NextSteps, string NextStepsHtml, LikesView Likes);
