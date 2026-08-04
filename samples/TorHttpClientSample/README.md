# TorHttpClientSample

A console app that fetches a hidden service through Tor's SOCKS proxy, using
`AddTorHttpClient()`.

Only needs Tor's **SocksPort** (9050) — no control port, no password.

```bash
dotnet run                              # fetches DuckDuckGo's onion service
dotnet run http://your-service.onion/   # fetches something else
```

Expected output:

```text
GET http://duckduckgogg42xjoc72x3sjasowoarfbgcmvfimaftt6twagswzczad.onion/
  200 OK, 168693 bytes

GET https://example.com/  (clearnet, expected to be refused)
  refused: 'https://example.com/' is not a .onion address. ...
```

The second request shows the default `.onion` restriction: `TorHttpClient` throws rather
than letting a non-hidden-service URL out through an exit node. Set
`TorHttpOptions:OnionOnly` to `false` to allow the clearnet.
