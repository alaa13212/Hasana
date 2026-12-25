using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>What is sent through a Form: the answers, and what someone without an account gave as their name and email, null for someone signed in.</summary>
internal readonly record struct FormContent(FormFilling Filling, SenderContact? Contact = null);
