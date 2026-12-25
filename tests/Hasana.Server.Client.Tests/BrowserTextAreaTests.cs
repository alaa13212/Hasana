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
    public async Task A_module_that_fails_leaves_the_text_alone()
    {
        BunitJSModuleInterop module = JSInterop.SetupModule(MODULE);
        module.Setup<string>("format", _ => true).SetException(new JSException("no"));

        string? text = await TextArea.FormatAsync(new ElementReference("box"), EditorFormat.Bold);

        Assert.Null(text);
    }

    [Fact]
    public void The_settings_reach_the_browser_without_what_only_the_page_can_run()
    {
        EditorSettings settings = new()
        {
            ToolbarId = "bar",
            IsSentByKeys = true,
            IsLeftByKeys = false,
            CodeLanguage = "Language {0}",
            NoLanguage = "None",
            FilePath = "/",
            PictureEndings = [".png"],
            AudioEndings = [".mp3"],
            CanTakeFiles = true,
            PictureSizes = ["small"],
            DefaultPictureSize = "small",
            MentionKinds = ["task"],
            MentionWords = new Dictionary<string, string> { ["task"] = "Task:" },
            LinkSchemes = ["https"],
        };

        string sent = JsonSerializer.Serialize(settings, JsonSerializerOptions.Web);

        Assert.Equal("""{"toolbarId":"bar","isSentByKeys":true,"isLeftByKeys":false,"codeLanguage":"Language {0}","noLanguage":"None","filePath":"/","pictureEndings":[".png"],"audioEndings":[".mp3"],"canTakeFiles":true,"pictureSizes":["small"],"defaultPictureSize":"small","mentionKinds":["task"],"mentionWords":{"task":"Task:"},"linkSchemes":["https"]}""", sent);
    }
}
