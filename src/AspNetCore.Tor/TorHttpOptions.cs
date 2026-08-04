namespace AspNetCore.Tor;

/// <summary>
/// Settings for talking to the local Tor daemon. Bound from the <c>TorHttpOptions</c>
/// configuration section.
/// </summary>
public sealed class TorHttpOptions
{
    /// <summary>Host of Tor's SOCKS proxy. Defaults to <c>127.0.0.1</c>.</summary>
    public string SocksHost { get; init; } = "127.0.0.1";

    /// <summary>Port of Tor's SOCKS proxy. Defaults to <c>9050</c>.</summary>
    public int SocksPort { get; init; } = 9050;

    /// <summary>Port of Tor's control port. Defaults to <c>9051</c>.</summary>
    public int ControlPort { get; init; } = 9051;

    /// <summary>Host of Tor's control port. Defaults to <c>127.0.0.1</c>.</summary>
    public string ControlHost { get; init; } = "127.0.0.1";

    /// <summary>
    /// Password for Tor's control port, matching the <c>HashedControlPassword</c> in
    /// torrc. Keep it out of source control: use user secrets, an environment variable,
    /// or another secret store.
    /// </summary>
    public string ControlPassword { get; init; } = "my_password";

    /// <summary>
    /// Base64 ED25519-V3 key of an existing hidden service, so the same <c>.onion</c>
    /// address is served across restarts. When empty, a new address is generated on
    /// every start.
    /// </summary>
    public string PrivateKey { get; init; } = "";

    /// <summary>
    /// The local port the hidden service forwards to. <c>0</c> uses the port the
    /// application is actually listening on.
    /// </summary>
    public int LocalPort { get; init; } = 0;

    /// <summary>Timeout applied to clients created by <c>AddTorHttpClient</c>.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(100);

    /// <summary>
    /// Restricts <see cref="TorHttpClient"/> to <c>.onion</c> addresses. Turning this off
    /// lets requests reach the clearnet through Tor's exit nodes.
    /// </summary>
    public bool OnionOnly { get; init; } = true;
}
