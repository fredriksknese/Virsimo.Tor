using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace AspNetCore.Tor;


// Adds the .onion address to the host filtering allow list, and tells the options
// system to re-run this whenever the address changes.
internal sealed class TorHostFilteringSetup(TorOnionHost onionHost)
    : IPostConfigureOptions<HostFilteringOptions>, IOptionsChangeTokenSource<HostFilteringOptions>
{
    public string Name => Microsoft.Extensions.Options.Options.DefaultName;

    public IChangeToken GetChangeToken() => onionHost.GetChangeToken();

    public void PostConfigure(string? name, HostFilteringOptions options)
    {
        var address = onionHost.Address;
        if (address == null)
        {
            return;
        }
        // This runs after the framework has filled AllowedHosts from configuration, so
        // the configured hosts are kept and the .onion address is added alongside them.
        var allowedHosts = options.AllowedHosts?.ToList() ?? new List<string>();
        if (!allowedHosts.Contains(address, StringComparer.OrdinalIgnoreCase))
        {
            allowedHosts.Add(address);
        }
        options.AllowedHosts = allowedHosts;
    }
}
