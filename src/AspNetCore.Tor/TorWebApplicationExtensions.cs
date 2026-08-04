using AspNetCore.Tor;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.Options;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Publishes an ASP.NET Core application as a Tor hidden service.
/// </summary>
public static class TorWebApplicationExtensions
{
    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Registers the background service that publishes this application as a Tor
        /// hidden service, and allows the resulting <c>.onion</c> address through host
        /// filtering.
        /// </summary>
        /// <remarks>
        /// <para>
        /// At startup the service connects to Tor's control port, authenticates with
        /// <see cref="TorHttpOptions.ControlPassword"/>, and issues <c>ADD_ONION</c>
        /// pointing at the port this application listens on. On shutdown it issues
        /// <c>DEL_ONION</c>.
        /// </para>
        /// <para>
        /// Options are bound from the <c>TorHttpOptions</c> configuration section. Pair
        /// this with <c>RunOverTorAsync()</c> to serve only over Tor, or call
        /// <c>app.Run()</c> as usual to keep the application's normal
        /// endpoints and publish them over Tor as well.
        /// </para>
        /// </remarks>
        /// <returns>The service collection, so further services can be chained.</returns>
        public IServiceCollection AddTorService()
        {
            builder.Services.AddOptions<TorHttpOptions>().BindConfiguration("TorHttpOptions");
            builder.Services.AddSingleton<TorOnionHost>();

            // Requests over Tor arrive with the .onion address in the Host header, which
            // host filtering rejects with "Bad Request - Invalid Hostname" unless it is in
            // AllowedHosts. The address is only known once the hidden service has been
            // registered, so it is pushed into the options system while the app runs.
            builder.Services.AddSingleton<TorHostFilteringSetup>();
            builder.Services.AddSingleton<IPostConfigureOptions<HostFilteringOptions>>(
                services => services.GetRequiredService<TorHostFilteringSetup>());
            builder.Services.AddSingleton<IOptionsChangeTokenSource<HostFilteringOptions>>(
                services => services.GetRequiredService<TorHostFilteringSetup>());

            return builder.Services.AddHostedService(services =>
             {
                 var options = services.GetRequiredService<IOptions<TorHttpOptions>>();

                 var logger = services.GetRequiredService<ILogger<TorService>>();
                 var onionHost = services.GetRequiredService<TorOnionHost>();
                 var server = services.GetRequiredService<IServer>();
                 var lifetime = services.GetRequiredService<IHostApplicationLifetime>();
                 return new TorService(options, logger, onionHost, server, lifetime);
             });
        }
    }

    extension(WebApplication app)
    {
        /// <summary>
        /// Runs the application as a hidden service only, then blocks until shutdown.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Any configured URLs (<c>ASPNETCORE_URLS</c>, <c>applicationUrl</c> in
        /// launchSettings.json, <c>UseUrls</c>) are discarded and replaced with a single
        /// loopback endpoint on a random free port, so the application is reachable only
        /// through Tor. Set <see cref="TorHttpOptions.LocalPort"/> to pin that port
        /// instead.
        /// </para>
        /// <para>
        /// Use <c>app.Run()</c> instead if the application should keep serving its normal
        /// endpoints alongside the hidden service.
        /// </para>
        /// </remarks>
        /// <param name="cancellationToken">Triggers shutdown.</param>
        /// <exception cref="InvalidOperationException">
        /// <c>AddTorService()</c> was not called on the builder.
        /// </exception>
        public Task RunOverTorAsync(CancellationToken cancellationToken = default)
        {
            if (app.Services.GetService<TorOnionHost>() == null)
            {
                throw new InvalidOperationException(
                    $"AddTorService() must be called on the builder before {nameof(RunOverTorAsync)}().");
            }
            var options = app.Services.GetRequiredService<IOptions<TorHttpOptions>>().Value;
            var port = options.LocalPort != 0 ? options.LocalPort : TorService.GetUnusedPort();

            // Discards any configured URLs, so the app is not also reachable off the
            // loopback interface while it is being published over Tor.
            app.Urls.Clear();
            app.Urls.Add($"http://127.0.0.1:{port}");
            return app.RunAsync(cancellationToken);
        }
    }
}
