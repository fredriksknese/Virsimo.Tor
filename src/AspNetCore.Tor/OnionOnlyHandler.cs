namespace AspNetCore.Tor;

// Rejects any request that is not addressed to a .onion host, so a wrong or
// attacker-supplied URL cannot quietly leave the hidden service network through
// Tor's exit nodes.
internal sealed class OnionOnlyHandler : DelegatingHandler
{
    public OnionOnlyHandler()
    {
    }

    public OnionOnlyHandler(HttpMessageHandler innerHandler) : base(innerHandler)
    {
    }

    // Compares the IDN form, so a Unicode host that merely looks like it ends in
    // .onion is punycode here and does not match.
    public static bool IsOnionAddress(Uri? uri)
    {
        if (uri == null)
        {
            return false;
        }
        string host;
        try
        {
            host = uri.IdnHost;
        }
        catch (UriFormatException)
        {
            // A host that cannot even be normalized is not a hidden service.
            return false;
        }
        return host.EndsWith(".onion", StringComparison.OrdinalIgnoreCase);
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!IsOnionAddress(request.RequestUri))
        {
            throw new HttpRequestException(
                $"'{request.RequestUri}' is not a .onion address. This client only reaches hidden " +
                $"services; set {nameof(TorHttpOptions)}.{nameof(TorHttpOptions.OnionOnly)} to false to allow anything else.");
        }
        return base.SendAsync(request, cancellationToken);
    }
}
