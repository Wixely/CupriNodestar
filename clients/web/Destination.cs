using CupriNet.Abstractions;
using CupriNet.Core;

namespace CupriNet.Nodestar.Client;

/// <summary>
/// Where a visit goes: which site, on which network, and how a browser reaches it. Two kinds of link give one.
///
/// <para>A <b>link</b> (an Intonation) is signed by the node and names the site it advertises. A <b>short link</b>
/// (a Summons) is the one small enough for a QR code: it names the site directly and is not signed. Both are safe
/// to follow for the same reason, which is that the visit pins the site's address in the handshake. A short link
/// that was altered on the way either names a different site or reaches nothing that can answer as this one.</para>
/// </summary>
internal sealed record Destination(Concordium Network, Sigil Signet, WebRtcEndpoint? WebRtc, IReadOnlyList<Beacon> Beacons)
{
    /// <summary>True when <paramref name="link"/> is either kind of link, whatever it turns out to name.</summary>
    public static bool IsLink(string link)
        => Summons.TryParse(link, out _) || IntonationUri.TryParse(link, out _, out _);

    /// <summary>What a Nodestar calls a site in its short link. The same word as the node's <c>NodestarLinkProvider.SiteService</c>.</summary>
    internal const string SiteService = "site";

    /// <summary>Reads either kind of link. Throws with a reason a visitor can act on.</summary>
    public static Destination Parse(string link)
    {
        if (Summons.TryParse(link, out var summons))
        {
            // A short link names a node or a site. A node's has nothing to visit behind it.
            if (summons.Kind != SummonsKind.Shrine)
                throw new InvalidOperationException("that short link names a node, not a site — ask for the site's link");

            // What is hosted behind a short link is the application's to say, and CupriNet lists nothing: it may
            // as well be a chat server or a game lobby as a site. A Nodestar says "site", which is the node's
            // NodestarLinkProvider.SiteService. One that says nothing is tried as a site; one that says anything
            // else is somebody else's to open, and saying so beats a visit that connects and then makes no sense.
            if (summons.Service is { } service && service != SiteService)
                throw new InvalidOperationException($"that short link is for '{service}', not a site — this client only opens sites");
            return new Destination(summons.Network, summons.Sigil, summons.WebRtc, summons.Beacons);
        }

        if (!IntonationUri.TryParse(link, out var intonation, out var reason))
            throw new InvalidOperationException($"that link is unusable: {reason}");

        // A Pilgrim pins the Shrine's Signet. Without one in the link there is nothing to visit — a connection
        // with nothing to ask for.
        if (intonation.Shrine is not { } signet)
            throw new InvalidOperationException("that node advertises no site in its link");

        return new Destination(intonation.Network, signet, intonation.WebRtc, intonation.Beacons);
    }
}
