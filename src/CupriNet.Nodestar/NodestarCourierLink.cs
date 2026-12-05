using CupriNet.Core;
using CupriNet.Courier;
using CupriNet.Hosting;

namespace CupriNet.Nodestar;

internal static class NodestarCourierLink
{
    internal static CourierBrokerLink Create(CupriNode node, TimeSpan lifetime, DateTimeOffset now, string[] stunServers)
    {
        // CupriNet 0.10's Courier path uses SelfBeacons, which ignores AdvertisedBeacons.
        // Keep its enabled/clearnet checks, but mint using the ordinary link's configured routes.
        var courier = node.IntoneCourier(lifetime, now);
        var endpoint = IntonationMint.Intone(node.Identity, node.Suite, new IntonationOptions
        {
            Network = node.Network,
            Beacons = node.Summon(LinkTransports.ClearnetOnly).Beacons,
            WebRtc = courier.WebRtc,
            Lifetime = lifetime,
            Moniker = courier.Moniker,
        }, now);
        var link = CourierBrokerLink.Create(endpoint, node.Identity, node.Suite, stunServers);
        link.Validate(node.Network, node.Suite, now);
        return link;
    }
}
