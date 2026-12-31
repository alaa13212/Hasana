using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Forms;

/// <summary>The files on their way into the texts of one form, which the form waits for before it is sent.</summary>
internal sealed class FormUploads
{
    private static readonly object KEY = new();

    private readonly List<Task> _running = new();
    private int _failedCount;

    /// <summary>Whether any file is on its way.</summary>
    public bool IsAny => _running.Exists(upload => !upload.IsCompleted);

    /// <summary>The uploads of the form that <paramref name="form" /> holds the answers of.</summary>
    public static FormUploads Of(EditContext form)
    {
        if (form.Properties.TryGetValue(KEY, out object? known))
            return (FormUploads)known;

        FormUploads uploads = new();
        form.Properties[KEY] = uploads;
        return uploads;
    }

    /// <summary>Has the form wait for <paramref name="upload" />, which tells whether its files became attachments.</summary>
    public void Add(Task<bool> upload)
    {
        _running.RemoveAll(earlier => earlier.IsCompleted);
        _running.Add(CountAsync(upload));
    }

    /// <summary>Waits until no file is on its way, also of those that set off meanwhile; whether all became attachments.</summary>
    public async Task<bool> WhenSentAsync()
    {
        int failedBefore = _failedCount;
        while (_running.Find(sending => !sending.IsCompleted) is { } upload)
            await upload;

        return _failedCount == failedBefore;
    }

    /// <summary>Ends with <paramref name="upload" />, counted when not all its files became attachments.</summary>
    private async Task CountAsync(Task<bool> upload)
    {
        await Task.WhenAny(upload);
        if (upload is not { IsCompletedSuccessfully: true, Result: true })
            _failedCount++;
    }
}
