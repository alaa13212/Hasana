namespace Hasana.Server.Client.Navigation;

internal sealed class KnownNames : IKnownNames
{
    /// <summary>How many names are kept; all are forgotten beyond.</summary>
    private const int MOST_COUNT = 200;

    private readonly Dictionary<string, string> _names = new();

    public void Note(string address, string name)
    {
        if (_names.Count >= MOST_COUNT)
            _names.Clear();

        _names[address] = name;
    }

    public string? Find(string address) => _names.GetValueOrDefault(address);
}
