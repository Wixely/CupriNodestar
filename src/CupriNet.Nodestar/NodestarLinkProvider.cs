using CupriNet.Core;
using CupriNet.Hosting;
using QRCoder;
using QRCoder.Exceptions;

namespace CupriNet.Nodestar;

/// <summary>
/// An immutable snapshot of the node's current connection link, its short link, and the QR code of the short one.
///
/// <para><b>Why the QR code is not the link.</b> A link is a signed Intonation: it carries a Seal's public key and
/// signature, about seven kilobytes between them, and a QR code holds a little over two. So the QR code carries a
/// <i>Summons</i> instead, which is unsigned, because whoever follows it pins what it names in the handshake.</para>
///
/// <para><b>What it names.</b> The site, when there is one and it can be reached this way: its address, where it
/// is served, and the WebRTC endpoint a browser dials. That is everything a visit needs, so the QR code opens the
/// site by itself. It names the site and not this node, as a visit does. With no site to name, or on the Tor
/// face where a browser has nothing to dial, it names the node: enough to pair with it.</para>
/// </summary>
public sealed record LinkSnapshot(string Link, string ShortLink, string QrDataUri, DateTimeOffset GeneratedAt);

/// <summary>
/// Caches the node's minted connection link (and its QR) per transport class, re-minting only after a refresh
/// interval rather than on every request. A fresh mint rotates the nonce/timestamp and re-snapshots reachability, so
/// the served link stays current without a page view costing a mint.
///
/// <para>Each transport class is cached <b>separately</b> for a security reason, not a performance one: the clearnet
/// face and the Tor face must never be served the same link. See <see cref="Current"/>.</para>
/// </summary>
public sealed class NodestarLinkProvider(
    CupriNode node,
    TimeSpan lifetime,
    TimeSpan refreshInterval,
    Func<DateTimeOffset>? clock = null,
    Func<Signet?>? site = null)
{
    private readonly CupriNode _node = node ?? throw new ArgumentNullException(nameof(node));
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Lock _gate = new();
    private readonly Dictionary<LinkTransports, LinkSnapshot> _cache = [];

    /// <summary>
    /// What a Nodestar's short link says is hosted. CupriNet lists no such names and reads none; this one is ours,
    /// and it is how a client tells a site's link from a chat server's or a game lobby's before it connects.
    /// </summary>
    public const string SiteService = "site";

    /// <summary>
    /// The cached link for a transport class, minted afresh only when that class's entry is missing or stale.
    ///
    /// <para><b>Why the class matters.</b> A visitor who reached this page over Tor must not be handed the node's
    /// clearnet beacons — that would expose the IP the onion exists to hide, and push them off their own Tor path. So
    /// the onion face asks for <see cref="LinkTransports.OnionOnly"/> and the clearnet face for
    /// <see cref="LinkTransports.ClearnetOnly"/>, and the two are never interchangeable.</para>
    /// </summary>
    public LinkSnapshot Current(LinkTransports transports = LinkTransports.All)
    {
        var now = _clock();
        lock (_gate)
        {
            if (_cache.TryGetValue(transports, out var cached) && now - cached.GeneratedAt < refreshInterval)
                return cached;

            var link = _node.IntoneUri(lifetime, now, transports);
            // The same transport class for both: a short link handed out on the Tor face must not name the
            // clearnet address any more than the long one may.
            var shortLink = ShortLink(transports);
            var snapshot = new LinkSnapshot(link, shortLink, RenderQr(shortLink), now);
            _cache[transports] = snapshot;
            return snapshot;
        }
    }

    /// <summary>
    /// The site's short link where it would reach the site, and the node's otherwise. A site is served to browsers
    /// over WebRTC and to others on the Shrine port, both clearnet; an onion address reaches the node's own port,
    /// which answers as the node. So a site's short link with nothing clearnet in it would lead nowhere.
    /// </summary>
    private string ShortLink(LinkTransports transports)
    {
        if (site?.Invoke() is { } signet && _node.ShrineAddresses.Contains(signet.Address))
        {
            var summons = _node.Summon(signet, transports, SiteService);
            if (summons.Beacons.Count > 0 && (summons.WebRtc is not null || summons.Beacons.Any(b => b.Port > 0)))
                return summons.ToUri();
        }

        return _node.SummonUri(transports);
    }

    internal static string RenderQr(string text)
    {
        using var generator = new QRCodeGenerator();
        // Newer signed links can exceed a single QR's capacity. The link must still
        // be served so browsers can connect and visitors can copy it.
        foreach (var level in new[] { QRCodeGenerator.ECCLevel.M, QRCodeGenerator.ECCLevel.L })
        {
            try
            {
                using var data = generator.CreateQrCode(text, level);
                return "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(data).GetGraphic(8));
            }
            catch (DataTooLongException) { }
        }
        return string.Empty;
    }
}
