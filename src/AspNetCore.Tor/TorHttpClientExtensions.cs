using AspNetCore.Tor;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers HTTP clients that reach <c>.onion</c> addresses through Tor.
/// </summary>
public static class TorHttpClientExtensions
{
    /// <summary>
    /// Registers <see cref="TorHttpClient"/> as a singleton, so it can be injected
    /// wherever a hidden service needs to be called.
    /// </summary>
    /// <remarks>
    /// Options are bound from the <c>TorHttpOptions</c> configuration section first, then
    /// <paramref name="configure"/> is applied on top. By default the client refuses any
    /// address that is not a <c>.onion</c> host; see
    /// <see cref="TorHttpOptions.OnionOnly"/>.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional overrides applied after configuration binding.</param>
    /// <example>
    /// <code>
    /// builder.Services.AddTorHttpClient();
    /// // ...
    /// app.MapGet("/peer", (TorHttpClient tor) => tor.GetStringAsync("http://example.onion/"));
    /// </code>
    /// </example>
    public static IServiceCollection AddTorHttpClient(
        this IServiceCollection services,
        Action<TorHttpOptions>? configure = null)
    {
        services.AddOptions<TorHttpOptions>().BindConfiguration("TorHttpOptions");
        if (configure != null)
        {
            services.Configure(configure);
        }
        // A single client, because SocketsHttpHandler pools and recycles its own
        // connections.
        services.AddSingleton<TorHttpClient>();
        return services;
    }

    /// <summary>
    /// Registers a typed <c>HttpClient</c> for <typeparamref name="TClient"/> whose
    /// requests go through Tor's SOCKS proxy.
    /// </summary>
    /// <remarks>
    /// <typeparamref name="TClient"/> must take an <c>HttpClient</c> constructor
    /// parameter, as with any <c>IHttpClientFactory</c> typed client. Unlike
    /// <see cref="AddTorHttpClient(IServiceCollection, Action{TorHttpOptions})"/>, this
    /// overload does not read configuration: pass <paramref name="configure"/> to change
    /// the proxy endpoint or lift the <c>.onion</c> restriction.
    /// </remarks>
    /// <typeparam name="TClient">The typed client to register.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional overrides applied to the default options.</param>
    public static IHttpClientBuilder AddTorHttpClient<TClient>(
        this IServiceCollection services,
        Action<TorHttpOptions>? configure = null)
        where TClient : class
    {
        var options = new TorHttpOptions();
        configure?.Invoke(options);

        var builder = services.AddHttpClient<TClient>(client => client.Timeout = options.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => TorHttpClient.CreateSocksHandler(options));
        if (options.OnionOnly)
        {
            builder.AddHttpMessageHandler(() => new OnionOnlyHandler());
        }
        return builder;
    }
}
