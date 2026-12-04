using CupriNet.Hosting;
using QRCoder;

namespace CupriNet.Nodestar;

/// <summary>
/// An immutable snapshot of the node's current connection link, its short link, and the QR code of the short one.
///
/// <para><b>Why the QR code is not the link.</b> A link is a signed Intonation: since CupriNet 0.9.0 it carries a
/// Seal's public key and signature, about seven kilobytes between them, and a QR code holds a little over two. So
/// the QR code carries a <i>Summons</i> instead: the node's Sigil and its addresses, unsigned, because whoever
/// follows it pins that Sigil in the handshake. It is enough to pair with the node. It is <b>not</b> enough to
/// visit the site: a Summons names no Shrine and carries no WebRTC endpoint, so the browser client still needs the
/// link.</para>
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
    Func<DateTimeOffset>? clock = null)
{
    private readonly CupriNode _node = node ?? throw new ArgumentNullException(nameof(node));
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Lock _gate = new();
    private readonly Dictionary<LinkTransports, LinkSnapshot> _cache = [];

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
            var shortLink = _node.SummonUri(transports);
            var snapshot = new LinkSnapshot(link, shortLink, RenderQr(shortLink), now);
            _cache[transports] = snapshot;
            return snapshot;
        }
    }

    private static string RenderQr(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(data).GetGraphic(8));
    }
}
