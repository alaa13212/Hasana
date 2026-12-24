using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The text of files as the Attachment viewer shows it.</summary>
public sealed class AttachmentTextTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int MEGABYTE = 1024 * 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        long project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData("scores.csv", "name,score\r\n\"Sara, N\",\"5 \"\"best\"\"\"\r\nOmar,3\r\n", "name|score", "Sara, N|5 \"best\"", "Omar|3")]
    [InlineData("prices.csv", "item;price\nLamp;1,5\nRug;20,75", "item|price", "Lamp|1,5", "Rug|20,75")]
    [InlineData("list.tsv", "a\tb, c\n1\t2, 3", "a|b, c", "1|2, 3")]
    [InlineData("tabs.csv", "a\tb\n1\t2;3", "a|b", "1|2;3")]
    [InlineData("title.csv", "Price list\nitem;price\nLamp;1,5", "Price list|", "item|price", "Lamp|1,5")]
    [InlineData("gaps.csv", "a;b;c\n1\n2;3", "a|b|c", "1||", "2|3|")]
    [InlineData("notes.csv", "id,name,notes\n1,Lamp,red;small\n2,Rug,blue;big;old", "id|name|notes", "1|Lamp|red;small", "2|Rug|blue;big;old")]
    [InlineData("ragged.csv", "a,b,c\n1\n\n2,\"two\nlines\"", "a|b|c", "1||", "2|two\nlines|")]
    public async Task A_table_has_a_header_numbered_rows_and_the_separator_it_uses(string name, string content, params string[] rows)
    {
        AttachmentText shown = await ReadAsync(name, content);

        IElement[] all = Parse(shown.Html!).QuerySelectorAll("tr").ToArray();
        Assert.Equal(rows, all.Select(row => string.Join('|', row.Children.Skip(1).Select(cell => cell.TextContent))));
        Assert.Equal(Enumerable.Range(1, rows.Length - 1).Select(number => number.ToString()), all.Skip(1).Select(row => row.QuerySelector("th[scope=row]")!.TextContent));
        Assert.All(all[0].Children.Skip(1), cell => Assert.Equal(("TH", "col"), (cell.TagName, cell.GetAttribute("scope"))));
        Assert.Null(shown.Source);
    }

    [Fact]
    public async Task Table_cells_follow_their_own_language_and_run_no_HTML()
    {
        AttachmentText shown = await ReadAsync("mixed.csv", "الاسم,المهمة,Hours\nسارة,<img src=x onerror=alert(1)>,5");

        IElement page = Parse(shown.Html!);
        Assert.Equal("rtl", page.QuerySelector("table")!.GetAttribute("dir"));
        Assert.Equal(["rtl", "rtl", "ltr", "rtl", "ltr", null], page.QuerySelectorAll("tr > :not(:first-child)").Select(cell => cell.GetAttribute("dir")));
        Assert.Empty(page.QuerySelectorAll("img"));
    }

    [Theory]
    [InlineData("Player.cs", "public class Player // hero\n{\n\n    int score = 5;\n}\n", "keyword:public", "keyword:class", "type:Player", "comment:// hero", "number:5")]
    [InlineData("save.json", "{ \"name\": \"<b>Sara</b>\" }", "attribute:\"name\"", "text:\"<b>Sara</b>\"")]
    [InlineData("page.html", "<script>alert(1)</script>", "tag:script")]
    [InlineData("app.toml", "# main\nname = \"x\"", "comment:# main")]
    public async Task Code_shows_as_coloured_numbered_lines_left_to_right(string name, string content, params string[] coloured)
    {
        AttachmentText shown = await ReadAsync(name, content);

        IElement page = Parse(shown.Html!);
        AssertLines(content.TrimEnd('\n').Split('\n'), page);
        string[] found = page.QuerySelectorAll("[class^=code-]").Select(part => $"{part.ClassName![5..]}:{part.TextContent}").ToArray();
        Assert.All(coloured, part => Assert.Contains(part, found));
        Assert.Equal("ltr", page.QuerySelector(".text-lines.is-code")!.GetAttribute("dir"));
        Assert.Empty(page.QuerySelectorAll("script, b, [dir=rtl]"));
        Assert.Equal((content, null), (shown.Source, shown.RichTextHtml));
    }

    [Fact]
    public async Task Arabic_in_code_stays_left_to_right_while_each_line_of_plain_text_follows_its_own_language()
    {
        const string content = "مرحبا بالجميع\n123\nHello all";

        IElement code = Parse((await ReadAsync("strings.lua", content)).Html!);
        IElement plain = Parse((await ReadAsync("notes.txt", content)).Html!);

        Assert.Empty(code.QuerySelectorAll("[dir=rtl]"));
        Assert.Equal(["rtl", "rtl", "ltr"], plain.QuerySelectorAll("[data-line] > span").Select(line => line.GetAttribute("dir")));
        AssertLines(content.Split('\n'), plain);
    }

    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16", false)]
    [InlineData("utf-16", true)]
    [InlineData("utf-16BE", false)]
    [InlineData("utf-16BE", true)]
    [InlineData("windows-1256", false)]
    public async Task Text_reads_right_in_every_encoding(string encoding, bool isMarked)
    {
        const string content = "مرحبا يا سارة\nHello";
        Encoding used = CodePagesEncodingProvider.Instance.GetEncoding(encoding) ?? Encoding.GetEncoding(encoding);
        byte[] bytes = used.GetBytes(content);

        long file = await UploadAsync("notes.txt", isMarked ? [.. used.Preamble, .. bytes] : bytes);

        Assert.Equal(content, (await Texts(_mona).GetTextAsync(file, Ct)).Source);
    }

    [Fact]
    public async Task Markdown_is_formatted_beside_its_source_runs_no_HTML_and_links_outside_pictures()
    {
        const string content = "# Plan\n\n<script>alert(1)</script> [run](javascript:alert(1)) ![logo](https://example.com/logo.png)\n\nمرحبا بالجميع\n\n```js\nconst a = 1;\n```\n";

        AttachmentText shown = await ReadAsync("README.md", content);

        IElement formatted = Parse(shown.RichTextHtml!);
        Assert.Equal("Plan", formatted.QuerySelector("h1")!.TextContent);
        Assert.Empty(formatted.QuerySelectorAll("script, img, a[href^=javascript]"));
        Assert.Equal("logo", formatted.QuerySelector("a[href='https://example.com/logo.png']")!.TextContent);
        Assert.Contains(formatted.QuerySelectorAll("p"), part => part.GetAttribute("dir") == "rtl");
        Assert.Equal("const", formatted.QuerySelector("pre .code-keyword")!.TextContent);
        AssertLines(content.TrimEnd('\n').Split('\n'), Parse(shown.Html!));
        Assert.Equal(content, shown.Source);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("code.cs")]
    [InlineData("README.md")]
    public async Task Text_over_1_MB_is_not_shown(string name)
    {
        byte[] full = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(new string('a', 1023) + "\n", 1024)));

        Assert.Equal(AttachmentTextState.Shown, (await ReadAsync(name, full)).State);
        Assert.Equal(new AttachmentText(AttachmentTextState.TooLarge), await ReadAsync(name, [.. full, (byte)'a']));
    }

    [Fact]
    public async Task A_table_over_1000_rows_or_10_MB_is_not_shown()
    {
        string rows = "id,name\n" + string.Concat(Enumerable.Range(1, 1000).Select(id => $"{id},x\n"));
        string wide = "id,name\n1," + new string('x', 10 * MEGABYTE - 10);

        Assert.Equal(AttachmentTextState.Shown, (await ReadAsync("full.csv", rows)).State);
        Assert.Equal(new AttachmentText(AttachmentTextState.TooLarge), await ReadAsync("over.csv", rows + "1001,x"));
        Assert.Equal(AttachmentTextState.Shown, (await ReadAsync("wide.csv", wide)).State);
        Assert.Equal(new AttachmentText(AttachmentTextState.TooLarge), await ReadAsync("wider.csv", wide + "x"));
    }

    [Fact]
    public async Task A_table_or_text_that_a_browser_could_not_draw_is_not_shown()
    {
        Assert.Equal(AttachmentTextState.TooLarge, (await ReadAsync("bomb.csv", new string(',', 100_000) + "\na\nb\nc")).State);
        Assert.Equal(AttachmentTextState.TooLarge, (await ReadAsync("row.csv", string.Concat(Enumerable.Repeat("a,", 5 * MEGABYTE)))).State);
        Assert.Equal(AttachmentTextState.TooLarge, (await ReadAsync("bomb.txt", string.Concat(Enumerable.Repeat("a\n", 200_000)))).State);
    }

    [Fact]
    public async Task An_empty_file_and_one_without_text_say_so()
    {
        Assert.Equal(new AttachmentText(AttachmentTextState.Empty), await ReadAsync("empty.csv", [32, 10]));
        Assert.Equal(new AttachmentText(AttachmentTextState.Unreadable), await ReadAsync("film.ts", [0x47, 0, 0, 0, 0, 1, 2, 3]));
    }

    [Fact]
    public async Task Only_whoever_may_open_the_file_reads_its_text_and_only_text_is_read()
    {
        long notes = await UploadAsync("notes.txt", "Here"u8.ToArray());
        long picture = await UploadAsync("hero.png", "Here"u8.ToArray());
        await AssertUnknownAsync(_omar, notes);
        await AssertUnknownAsync(_mona, picture);

        await _workspace.Server.Api<IAttachmentService>(_mona.Browser).RemoveAsync(notes, Ct);
        await AssertUnknownAsync(_mona, notes);
    }

    [Fact]
    public async Task A_code_block_with_a_language_has_colours_in_a_description_and_one_without_has_none()
    {
        await _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = "```c#\nint a = 1; // <b>\n```\n\n```\nint b;\n```\n\n```nonsense\nint c;\n```" }, Ct);

        IElement[] blocks = [];
        await CodeWaits.UntilAsync(async () =>
        {
            blocks = Parse((await _mona.Tasks.GetTaskAsync(_task, Ct)).DescriptionHtml).QuerySelectorAll("pre code").ToArray();
            return blocks[0].Children.Length > 0;
        });

        Assert.Equal(["int", "1", "// <b>"], blocks[0].QuerySelectorAll("[class^=code-]").Select(part => part.TextContent));
        Assert.Equal(["int a = 1; // <b>\n", "int b;\n", "int c;\n"], blocks.Select(block => block.TextContent));
        Assert.All(blocks[1..], block => Assert.Empty(block.Children));
    }

    [Fact]
    public async Task Every_comment_of_a_long_talk_has_its_colours_on_a_later_read()
    {
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        for (int i = 0; i < 30; i++)
            await comments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = $"```cs\nint a = {i};\n```" }, Ct);

        await CodeWaits.UntilAsync(async () => (await comments.GetCommentsAsync(_task, Ct)).All(comment => comment.BodyHtml.Contains("code-keyword", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(1_000, true)]
    [InlineData(3_000, false)]
    public async Task A_file_with_too_many_mentions_shows_only_its_source(int count, bool isFormatted)
    {
        AttachmentText shown = await ReadAsync("links.md", string.Join("\n\n", Enumerable.Range(1, count).Select(id => $"[](hasana:task/{id})")));

        Assert.Equal((AttachmentTextState.Shown, isFormatted), (shown.State, shown.RichTextHtml is not null));
        Assert.Equal(count * 2 - 1, Parse(shown.Html!).QuerySelectorAll("[data-line]").Length);
    }

    private static IElement Parse(string html) => new HtmlParser().ParseDocument(html).Body!;

    private static void AssertLines(string[] lines, IElement page)
    {
        IElement[] shown = page.QuerySelectorAll("[data-line]").ToArray();
        Assert.Equal(lines, shown.Select(line => line.TextContent));
        Assert.Equal(Enumerable.Range(1, lines.Length).Select(number => number.ToString()), shown.Select(line => line.GetAttribute("data-line")));
    }

    private IAttachmentTextService Texts(TestWorkspace.Member member) => _workspace.Server.Api<IAttachmentTextService>(member.Browser);

    private Task<long> UploadAsync(string name, byte[] content) =>
        new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(content)));

    private Task<AttachmentText> ReadAsync(string name, string content) => ReadAsync(name, Encoding.UTF8.GetBytes(content));

    private async Task<AttachmentText> ReadAsync(string name, byte[] content) => await Texts(_mona).GetTextAsync(await UploadAsync(name, content), Ct);

    private Task AssertUnknownAsync(TestWorkspace.Member member, long attachmentId) =>
        TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Texts(member).GetTextAsync(attachmentId, Ct));
}
