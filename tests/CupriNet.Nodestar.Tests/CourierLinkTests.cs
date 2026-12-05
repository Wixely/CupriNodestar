using CupriNet.Core;
using CupriNet.Courier;
using CupriNet.Hosting;
using CupriNet.Vessel;
using Xunit;

namespace CupriNet.Nodestar.Tests;

public class CourierLinkTests
{
    [Fact]
    public async Task Signed_link_uses_configured_routes_and_discovery_without_site_metadata()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var node = await CupriNode.CreateAsync(new CupriNodeOptions
        {
            Concordium = "courier.test",
            EnableOverlayGossip = false,
            EnableCourier = true,
            AdvertisedBeacons = [new(EndpointKind.Manual, "node.example", 47654)],
            WebRtcTransport = new TestTransport(),
        }, timeout.Token);
        var now = DateTimeOffset.UtcNow;
        var link = NodestarCourierLink.Create(node, TimeSpan.FromMinutes(5), now, ["stun:stun.example:3478"]);
        var parsed = CourierBrokerLink.Parse(link.ToUri());
        parsed.Validate(node.Network, node.Suite, now);
        Assert.Equal("node.example", Assert.Single(parsed.Endpoint.Beacons).Host);
        Assert.Equal(47655, parsed.Endpoint.WebRtc!.Port);
        Assert.Equal("stun:stun.example:3478", Assert.Single(parsed.DiscoveryServers));
        Assert.Null(parsed.Endpoint.Shrine);
        Assert.Empty(parsed.Endpoint.Litany);
        Assert.Empty(parsed.Endpoint.RelayRoutes);
        Assert.ThrowsAny<Exception>(() => (parsed with { StunServers = ["stun:changed.example:3478"] })
            .Validate(node.Network, node.Suite, now));
    }

    private sealed class TestTransport : IWebRtcTransport
    {
        public WebRtcEndpoint Parameters => new()
        {
            IceUfrag = "test", IcePassword = "synthetic-test-password-only",
            FingerprintAlgorithm = "sha-256", Fingerprint = new byte[32], Port = 47655,
        };
        public event Action<IVessel>? ChannelAccepted { add { } remove { } }
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
