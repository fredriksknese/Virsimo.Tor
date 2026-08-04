using System.Net;
using Microsoft.Extensions.Options;

namespace AspNetCore.Tor;

/// <summary>
/// An <see cref="HttpClient"/> that reaches <c>.onion</c> addresses by routing every
/// request through Tor's SOCKS proxy. Use it exactly like an <see cref="HttpClient"/>.
/// </summary>
/// <remarks>
/// By default it refuses any address that is not a <c>.onion</c> host, so a wrong or
/// attacker-supplied URL cannot leave the hidden service network through Tor's exit
/// nodes. Set <see cref="TorHttpOptions.OnionOnly"/> to <see langword="false"/> to allow
/// the clearnet. Register it with <c>services.AddTorHttpClient()</c>.
/// </remarks>
public class TorHttpClient : HttpClient
{
    /// <summary>
    /// Creates a client for a Tor daemon in its default location, <c>127.0.0.1:9050</c>,
    /// restricted to <c>.onion</c> addresses.
    /// </summary>
    public TorHttpClient() : this(new TorHttpOptions())
    {
    }

    /// <summary>Creates a client from configured options.</summary>
    /// <param name="options">The Tor options, normally supplied by dependency injection.</param>
    public TorHttpClient(IOptions<TorHttpOptions> options) : this(options.Value)
    {
    }

    /// <summary>Creates a client from explicit options.</summary>
    /// <param name="options">The Tor options.</param>
    public TorHttpClient(TorHttpOptions options) : base(CreateHandler(options), disposeHandler: true)
    {
        Timeout = options.Timeout;
    }

    internal static SocketsHttpHandler CreateSocksHandler(TorHttpOptions options) => new()
    {
        // SocketsHttpHandler speaks SOCKS itself, and hands .onion hostnames to Tor
        // rather than trying to resolve them locally.
        Proxy = new WebProxy($"socks5://{options.SocksHost}:{options.SocksPort}"),
        UseProxy = true,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };

    internal static HttpMessageHandler CreateHandler(TorHttpOptions options)
    {
        var socksHandler = CreateSocksHandler(options);
        return options.OnionOnly ? new OnionOnlyHandler(socksHandler) : socksHandler;
    }
}
