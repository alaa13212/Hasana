using Hasana.Application.Likes;

namespace Hasana.Infrastructure.Projects;

/// <summary>What a reader may do with a Status update, and its Likes as they see them.</summary>
internal readonly record struct StatusUpdateReading(bool CanEdit, LikesView Likes);
