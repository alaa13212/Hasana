using System.Text;
using Hasana.Application.Attachments;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Highlighting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files opened while the first load of a language takes longer than all the work on one file may.</summary>
public sealed class SlowGrammarTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("js", "README.md", "# Plan\n\n```js\nconst a = 1;\n```\n")]
    [InlineData("markdown", "README.md", "# Plan\n\n```js\nconst a = 1;\n```\n")]
    [InlineData(".js", "app.js", "const a = 1;\n")]
    public async Task A_language_that_loads_slowly_costs_an_opened_file_no_colours(string slowLanguage, string name, string content)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<Func<ICodeHighlighter>>(() => new SlowHighlighter(slowLanguage))));
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch the hero");
        long file = await new AttachmentCalls(workspace, mona).UploadAsync(new AttachmentPlace { TaskId = task }, (name, new ByteArrayContent(Encoding.UTF8.GetBytes(content))));

        AttachmentText shown = await workspace.Server.Api<IAttachmentTextService>(mona.Browser).GetTextAsync(file, Ct);

        bool isMarkdown = name.EndsWith(".md", StringComparison.Ordinal);
        Assert.Contains("code-", shown.Html, StringComparison.Ordinal);
        Assert.Contains("code-keyword", isMarkdown ? shown.RichTextHtml : shown.Html, StringComparison.Ordinal);
    }

    /// <summary>Highlights as Hasana does, but loads <paramref name="slowLanguage" /> slowly the first time.</summary>
    private sealed class SlowHighlighter(string slowLanguage) : ICodeHighlighter
    {
        /// <summary>Longer than all the work on one file may take.</summary>
        private static readonly TimeSpan LOAD_TIME = TimeSpan.FromSeconds(9);

        private readonly CodeHighlighter _real = new();
        private bool _isLoaded;

        public bool Load(string language)
        {
            if (language == slowLanguage && !_isLoaded)
            {
                CancellationToken.None.WaitHandle.WaitOne(LOAD_TIME);
                _isLoaded = true;
            }

            return _real.Load(language);
        }

        public IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken) => _real.Read(lines, language, cancellationToken);
    }
}
