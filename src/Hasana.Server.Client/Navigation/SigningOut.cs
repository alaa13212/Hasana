using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Navigation;

/// <summary><see cref="ISigningOut" /> of this page.</summary>
public sealed class SigningOut : ISigningOut
{
    public event EventHandler? Changed;

    private readonly List<Func<bool>> _uploads = [];

    public bool IsUnderWay { get; private set; }

    public LeaveGuards Guards { get; } = new();

    public bool IsUploading => _uploads.Exists(isSending => isSending());

    public void AddUploads(Func<bool> isSending) => _uploads.Add(isSending);

    public void RemoveUploads(Func<bool> isSending) => _uploads.Remove(isSending);

    public void Begin() => Turn(true);

    public void GiveUp() => Turn(false);

    private void Turn(bool isUnderWay)
    {
        IsUnderWay = isUnderWay;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
