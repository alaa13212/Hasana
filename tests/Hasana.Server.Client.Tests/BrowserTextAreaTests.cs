using System.Text.Json;
using Bunit;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

public sealed class BrowserTextAreaTests : BunitContext
{
    private const string MODULE = "./js/textarea.js";

    private static readonly EditorSettings SETTINGS = new()
    {
        ToolbarId = "bar",
        PhoneBarId = "phone-bar",
        TableToolsId = "table-tools",
        IsSentByKeys = true,
        IsLeftByKeys = false,
        CodeLanguage = "Language {0}",
        NoLanguage = "None",
        FilePath = "/",
        PictureEndings = [".png"],
        AudioEndings = [".mp3"],
        CanTakeFiles = true,
        IsForPicturesOnly = true,
        PictureSizes = ["small"],
        DefaultPictureSize = "small",
        MentionKinds = ["task"],
        MentionWords = new Dictionary<string, string> { ["task"] = "Task:" },
        LinkSchemes = ["https"],
    };

    private IBrowserTextArea TextArea => Services.AddServerClient().BuildServiceProvider().GetRequiredService<IBrowserTextArea>();

    [Fact]
    public async Task A_format_is_applied_by_the_module_and_the_text_it_answers_comes_back()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(MODULE);
        module.Setup<string>("format", _ => true).SetResult("**bold**");

        string? text = await TextArea.FormatAsync(new ElementReference("box"), EditorFormat.OrderedList);

        Assert.Equal("**bold**", text);
        Assert.Equal("orderedList", Assert.Single(module.Invocations).Arguments[1]);
    }

    [Fact]
    public async Task A_change_of_a_table_and_Undo_run_in_the_module_and_the_text_they_answer_comes_back()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(MODULE);
        module.Setup<string>("editTable", _ => true).SetResult("| a | |");
        module.Setup<string>("undo", _ => true).SetResult("| a |");

        Assert.Equal("| a | |", await TextArea.EditTableAsync(new ElementReference("box"), TableEdit.AddColumn));
        Assert.Equal("| a |", await TextArea.UndoAsync(new ElementReference("box")));
        Assert.Equal("addColumn", module.Invocations["editTable"].Single().Arguments[1]);
    }

    [Fact]
    public async Task A_module_that_fails_leaves_the_text_alone()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(MODULE);
        module.Setup<string>("format", _ => true).SetException(new JSException("no"));

        string? text = await TextArea.FormatAsync(new ElementReference("box"), EditorFormat.Bold);

        Assert.Null(text);
    }

    [Fact]
    public async Task An_editor_whose_module_does_not_load_is_not_started()
    {
        StubModuleLoading failing = new(MODULE);
        JSInterop.AddInvocationHandler(failing);
        failing.Fail();

        Assert.Null(await TextArea.StartEditorAsync(new ElementReference("box"), SETTINGS));
    }

    [Fact]
    public void The_settings_reach_the_browser_without_what_only_the_page_can_run()
    {
        string sent = JsonSerializer.Serialize(SETTINGS, JsonSerializerOptions.Web);

        Assert.Equal("""{"toolbarId":"bar","phoneBarId":"phone-bar","tableToolsId":"table-tools","isSentByKeys":true,"isLeftByKeys":false,"codeLanguage":"Language {0}","noLanguage":"None","filePath":"/","pictureEndings":[".png"],"audioEndings":[".mp3"],"canTakeFiles":true,"isForPicturesOnly":true,"pictureSizes":["small"],"defaultPictureSize":"small","mentionKinds":["task"],"mentionWords":{"task":"Task:"},"linkSchemes":["https"]}""", sent);
    }
}
