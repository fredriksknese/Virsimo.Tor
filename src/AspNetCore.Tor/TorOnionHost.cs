using Microsoft.Extensions.Primitives;

namespace AspNetCore.Tor;


// The .onion address of the running hidden service, published to the rest of the app
// once Tor has handed it out.
internal sealed class TorOnionHost
{
    private ConfigurationReloadToken changeToken = new();

    public string? Address { get; private set; }

    public IChangeToken GetChangeToken() => changeToken;

    public void SetAddress(string address)
    {
        Address = address;
        // Swap the token before signalling it, so whatever reacts to the change reads
        // the new address rather than the one it replaced.
        Interlocked.Exchange(ref changeToken, new ConfigurationReloadToken()).OnReload();
    }
}
