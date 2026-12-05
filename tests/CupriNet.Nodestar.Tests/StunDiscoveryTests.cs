using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using CupriNet.Nodestar.WebRtc;
using Xunit;

namespace CupriNet.Nodestar.Tests;

public class StunDiscoveryTests
{
    [Fact]
    public async Task Native_discovery_advertises_bound_port_answers_binding_and_releases_socket()
    {
        var builder = NodestarApplication.CreateBuilder([]).UseWebRtc();
        var options = new NodestarOptions { PublicHost = "node.example", ListenAddress = "127.0.0.1", StunPort = 0 };
        var discovery = builder.StunDiscoveryFactory!(options);
        var port = int.Parse(discovery.Url[(discovery.Url.LastIndexOf(':') + 1)..]);
        try
        {
            Assert.Equal($"stun:node.example:{port}", discovery.Url);
            using var client = new UdpClient();
            client.Connect(IPAddress.Loopback, port);
            var request = new byte[20];
            request[1] = 1;
            BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(4), 0x2112A442);
            RandomNumberGenerator.Fill(request.AsSpan(8));
            await client.SendAsync(request);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var reply = (await client.ReceiveAsync(timeout.Token)).Buffer;
            Assert.Equal(0x0101, BinaryPrimitives.ReadUInt16BigEndian(reply));
            Assert.Equal(request.AsSpan(8, 12).ToArray(), reply.AsSpan(8, 12).ToArray());
            Assert.Equal(0x0020, BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(20)));
        }
        finally { await discovery.Service.DisposeAsync(); }
        using var rebound = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0.0.0.0")]
    [InlineData("127.0.0.1")]
    [InlineData("::")]
    public void Native_discovery_refuses_an_unusable_public_host(string? host)
    {
        var builder = NodestarApplication.CreateBuilder([]).UseWebRtc();
        Assert.Throws<InvalidOperationException>(() => builder.StunDiscoveryFactory!(
            new NodestarOptions { PublicHost = host, StunPort = 0 }));
    }
}
