namespace Hasana.Server.Apis.Tests;

/// <summary>Decision Wizard questions files that tests ask.</summary>
internal static class WizardFiles
{
    /// <summary>A choice with a follow-up, a number and a question with two rows.</summary>
    public const string ROUND = """
        { "config": { "title": "Checkout" }, "questions": [
          { "id": "hero", "section": "Look", "title": "Hero", "options": ["Blue", "Red"], "followups": [{ "id": "shade", "when": ["Blue"], "title": "Shade", "options": ["Light", "Dark"] }] },
          { "id": "size", "section": "Look", "title": "Size", "type": "number", "min": 1, "max": 9 },
          { "id": "themes", "section": "Sound", "title": "Themes", "type": "batch", "options": ["Keep", "Drop"], "items": [{ "id": "intro", "label": "Intro" }, { "id": "end", "label": "End" }] }
        ] }
        """;
}
