using System.Text.Json;
using System.Text.Json.Nodes;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The formatting of Asana's rich texts, as an import keeps it in Markdown.</summary>
public sealed class AsanaFormattingImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string ASSET = "https://app.asana.com/app/asana/-/get_asset?asset_id=";

    private const string OLD_LIST = "https://app.asana.com/0/1002/list?focus=true";

    /// <summary>Rich texts of Asana, and the Markdown each arrives as.</summary>
    private static readonly (string Html, string Markdown)[] TEXTS =
    [
        ("a <strong>b</strong> <em>c</em> <s>d</s> <u>e</u> <code>f_`g</code>", "a **b** *c* ~~d~~ e ``f_`g``"),
        ("a <strong>b <em>c</em></strong><s><strong>d</strong></s>", "a **b *c*~~d~~**"),
        ("<strong>Note: </strong>text, <strong>Due:</strong>today", "**Note:** text, **Due**:today"),
        ("x<strong>(y)</strong>z <strong> </strong>!", "x(**y**)z  !"),
        ("<strong>a<em>b</em></strong><em>c</em>", "**ab**c"),
        ("<strong>ملاحظة:</strong> راجع <em>النص</em>", "**ملاحظة:** راجع *النص*"),
        ("<strong>one\ntwo</strong>\n\nthree", "**one**\\\n**two**\n\nthree"),
        ("<h1>Goals</h1>\nWin <strong>big</strong>\n<h2>1. How</h2>Fast", "# Goals\n\nWin **big**\n\n## 1\\. How\n\nFast"),
        ("Do\n<ul><li>one<ul><li>two</li></ul></li><li><strong>three</strong></li></ul><ol><li>four</li><li>five\nsix<ul><li>seven</li></ul></li></ol>end",
            "Do\n\n- one\n  - two\n- **three**\n\n1. four\n2. five\\\n   six\n   - seven\n\nend"),
        ("<ul><li>a</li><ul><li>b</li></ul></ul><ul><li>c</li></ul>", "- a\n  - b\n\n+ c"),
        ("<blockquote>Said <em>so</em>\n\ntwice</blockquote>then", "> Said *so*\n>\n> twice\n\nthen"),
        ("<pre>if (a &lt; b)\n  go();\n```</pre>then<hr/>end", "````\nif (a < b)\n  go();\n```\n````\n\nthen\n\n***\n\nend"),
        ("- 2 * 3 # [x] &amp;copy; a_b\n1. x\n--\n+1 -5 1.5", "\\- 2 \\* 3 \\# \\[x\\] \\&copy; a\\_b\\\n1\\. x\\\n\\--\\\n+1 -5 1.5"),
        ("See!<a href=\"https://a.example/x_(y)?a=1&amp;b=2\">the <strong>plan</strong></a>, <a href=\"https://a.example/x_y\">https://a.example/x_y</a>",
            "See\\![the **plan**](https://a.example/x\\_%28y%29?a=1&b=2), <https://a.example/x_y>"),
        ("<a href=\"mailto:a@b.example\">a@b.example</a> <a href=\"javascript:x\">run</a> <a href=\"hasana:task/1\">task</a>", "[a@b.example](mailto:a@b.example) run task"),
        ("<a href=\"https://app.asana.com/0/1009/2999\" data-asana-gid=\"2999\" data-asana-type=\"task\">Old [plan] of app.asana.com/x</a>s", "<https://app.asana.com/0/1009/2999>s"),
        ("<a href=\"https://app.asana.com/0/1009/2999\" data-asana-gid=\"2999\" data-asana-type=\"task\" data-asana-dynamic=\"false\">my words</a>", "[my words](https://app.asana.com/0/1009/2999)"),
        ("<a href=\"https://a.example/x\">Read app.asana.com/0/1 first</a>", "Read app.asana.com/0/1 first <https://a.example/x>"),
        ("<strong><em>x</em></strong>", "***x***"),
        ("<em>a</em> <strong><em>b c</em></strong> <strong>d <em>e</em></strong>, <em><strong><s>f</s></strong></em>", "*a* ***b c*** **d *e***, ***~~f~~***"),
        ("Unclosed <strong>bold & <br>2 < 3", "Unclosed **bold &**\\\n**2 \\< 3**"),
    ];

    [Fact]
    public async Task Formatting_arrives_as_Markdown_and_every_word_with_it()
    {
        JsonArray tasks = new();
        for (int index = 0; index < TEXTS.Length; index++)
            tasks.Add(new JsonObject { ["gid"] = $"{2100 + index}", ["name"] = $"Text {index}", ["num_subtasks"] = 0, ["notes"] = "The plain text", ["html_notes"] = $"<body>{TEXTS[index].Html}</body>" });

        Crawl.Fill("1001", tasks.ToJsonString());

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(TEXTS.Select(text => text.Markdown), await db.Tasks.OrderBy(task => task.AsanaGid).Select(task => task.Description).ToListAsync(Ct));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<body></body>")]
    public async Task A_record_with_no_rich_text_uses_the_plain_one(string? html)
    {
        Fill(("- one *star*", html));

        await LoadAsync();

        Assert.Equal("- one \\*star\\*", await DescriptionAsync());
    }

    [Fact]
    public async Task Comments_and_verdicts_keep_their_formatting_and_the_page_shows_it()
    {
        const string html = "<body><strong>Good</strong>, but\n<ul><li>less <em>red</em></li></ul></body>";
        const string markdown = "**Good**, but\n\n- less *red*";
        Fill(("Plain", html), "\"num_subtasks\":1");
        Say("2001", html);
        Crawl.Asana.Changed["tasks/2001/subtasks"] = """
            {"data":[{"gid":"2020","name":"Sign off","resource_subtype":"approval","approval_status":"approved","completed":true,"completed_at":"2025-03-01T10:00:00.000Z","assignee":{"gid":"600","name":"Lina Haddad"},"num_subtasks":0}]}
            """;
        Say("2020", html);

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(markdown, await db.Comments.Select(comment => comment.Body).SingleAsync(Ct));
        Assert.Equal(markdown, await db.ReviewVerdicts.Select(verdict => verdict.Comment).SingleAsync(Ct));
        TaskDetail shown = await Workspace.Server.Api<ITaskService>(Lead.Browser).GetTaskAsync(await db.Tasks.Select(task => task.Id).SingleAsync(Ct), Ct);
        Assert.Contains("<strong>Good</strong>", shown.DescriptionHtml);
        Assert.Contains("<em>red</em>", shown.DescriptionHtml);
    }

    [Fact]
    public async Task Mentions_pictures_and_links_to_tasks_and_projects_keep_working_inside_formatting()
    {
        const string task = "https://app.asana.com/1/100/project/1002/task/2002?focus=true";
        const string item = "data-asana-gid=\"2002\" data-asana-type=\"task\"";
        Fill(("Plain", $"""
            <body><strong><a href="https://app.asana.com/0/profile/700" data-asana-gid="600" data-asana-type="user">@Lina</a></strong>x: <s><a href="{task}">{task}</a></s>
            <em><a href="{task}" {item} data-asana-dynamic="true">Archive it</a></em> or <a href="{task}" {item} data-asana-dynamic="false">that <strong>one</strong></a>
            <a href="{OLD_LIST}" data-asana-gid="1002" data-asana-type="project">Old site</a> <code>{OLD_LIST}</code>
            Look!<img data-asana-gid="3001" src="https://files.example/hero.png"/> <a href="{ASSET}3003" data-asana-gid="3003" data-asana-type="attachment">plan.pdf</a> <a href="{ASSET}3003">the plan</a></body>
            """));
        Crawl.Fill("1002", """[{"gid":"2002","name":"Archive it","num_subtasks":0}]""");
        Crawl.Attach("2001", ("3001", "hero.png"), ("3003", "plan.pdf"));

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Dictionary<string, long> files = await db.Attachments.ToDictionaryAsync(file => file.Name, file => file.Id, Ct);
        string linked = $"[](hasana:task/{await db.Tasks.Where(row => row.AsanaGid == "2002").Select(row => row.Id).SingleAsync(Ct)})";
        string project = $"[](hasana:project/{await db.Projects.Where(row => row.AsanaGid == "1002").Select(row => row.Id).SingleAsync(Ct)})";
        string pdf = $"[](hasana:attachment/{files["plan.pdf"]})";
        Assert.Equal($"[](hasana:person/{Lead.Id})x: ~~{linked}~~\\\n*{linked}* or that **one** ({linked})\\\n{project} `{OLD_LIST}`\\\nLook!![](hasana:attachment/{files["hero.png"]}) {pdf} the plan ({pdf})",
            await DescriptionAsync());
    }

    [Fact]
    public async Task A_text_cut_to_its_longest_closes_its_formatting()
    {
        string filler = new('x', Comment.MAX_BODY_LENGTH - 10);
        Fill(("Plain", "<body>Plain</body>"));
        Say("2001", $"<body>{filler} <strong>important words</strong></body>", $"<body>{filler} <a href=\"https://a.example/\">the words</a></body>", $"<body><pre>{filler}{filler}</pre></body>");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([$"{filler} **impor**", filler, $"```\n{filler}xx\n```"], await db.Comments.OrderBy(comment => comment.CreatedAt).Select(comment => comment.Body).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_comment_that_is_one_long_piece_keeps_the_words_that_fit()
    {
        const int max = Comment.MAX_BODY_LENGTH;
        string words = new('x', max);
        string stars = new('*', max);
        Fill(("Plain", "<body>Plain</body>"));
        Say("2001", $"<strong>{words}</strong>", $"<code>{words}</code>", $"<a href=\"https://a.example/\">{words}</a>", $"<strong>a <em><s>{words}</s></em></strong>", $"<code>`{words}</code>",
            $"<a href=\"https://a.example/{words}\">short words</a>", $"<strong>x{stars}</strong>", $"<ul><li><a href=\"https://a.example/{words}\">an item</a></li></ul>", $"<strong>{words[30..]} <a href=\"https://a.example/\">the words</a></strong>");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([$"**{words[4..]}**", $"`{words[2..]}`", $"[{words[22..]}](https://a.example/)", $"**a *~~{words[12..]}~~***", $"`` `{words[7..]} ``", "short words", $"**x{string.Concat(Enumerable.Repeat("\\*", (max - 5) / 2))}**", "an item", $"**{words[30..]} [the](https://a.example/)**"],
            await db.Comments.OrderBy(comment => comment.CreatedAt).Select(comment => comment.Body).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_name_of_an_item_that_no_Mention_stands_for_is_left_out_of_a_projects_description()
    {
        const string named = "<a href=\"https://app.asana.com/0/1002/2002\" data-asana-gid=\"2002\" data-asana-type=\"task\" data-asana-dynamic=\"true\">Secret plan</a>";
        Fill(("Plain", "<body>Plain</body>"));
        Crawl.Describe("1001", $$"""{"html_notes":{{Json($"<body>See {named}, ask</body>")}}}""");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal("See <https://app.asana.com/0/1002/2002>, ask", await db.Projects.Where(project => project.AsanaGid == "1001").Select(project => project.Description).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_named_file_right_after_an_exclamation_mark_arrives_as_a_link()
    {
        Fill(("Plain", $"<body>Look!<a href=\"{ASSET}3001\" data-asana-gid=\"3001\" data-asana-type=\"attachment\">hero.png</a></body>"));
        Crawl.Attach("2001", ("3001", "hero.png"));

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal($"Look\\![](hasana:attachment/{await db.Attachments.Select(file => file.Id).SingleAsync(Ct)})", await DescriptionAsync());
    }

    private static string Json(string? text) => JsonSerializer.Serialize(text);

    /// <summary>Has Spring release hold one task with the notes given and the JSON member <paramref name="more" />.</summary>
    private void Fill((string Plain, string? Html) notes, string more = "\"num_subtasks\":0") =>
        Crawl.Fill("1001", $$"""[{"gid":"2001","name":"Build the hero","completed":false,"notes":{{Json(notes.Plain)}},"html_notes":{{Json(notes.Html)}},{{more}}}]""");

    /// <summary>Has Lina write the rich <paramref name="texts" />, a minute apart, on the Asana task <paramref name="task" />.</summary>
    private void Say(string task, params string[] texts) => Crawl.Asana.Changed[$"tasks/{task}/stories"] = $$"""
        {"data":[{{string.Join(',', texts.Select((text, index) => $$"""{"gid":"{{task}}{{index}}","type":"comment","text":"Plain","html_text":{{Json(text)}},"created_at":"2025-03-01T09:0{{index}}:00.000Z","created_by":{"gid":"600","name":"Lina Haddad"} }"""))}}]}
        """;

    private async Task LoadAsync()
    {
        await Crawl.CrawlAsync();
        Assert.Equal(ImportLoadState.Finished, (await Crawl.LoadEverythingAsync()).Load!.State);
    }

    /// <summary>The description of the Asana task 2001.</summary>
    private async Task<string> DescriptionAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.Description).SingleAsync(Ct);
    }
}
