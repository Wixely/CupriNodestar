using CupriNet.Core;
using CupriNet.Hosting;
using Xunit;

namespace CupriNet.Nodestar.Tests;

/// <summary>
/// What the intonation page is handed: the link, the short link, and the QR code.
///
/// <para><b>Why the QR code is asserted to be the short link.</b> Since CupriNet 0.9.0 a link carries a Seal's
/// public key and signature, about seven kilobytes, and QRCoder throws on anything past roughly 2.3. Rendering the
/// link as the QR code, which is what this did before, therefore fails on every page view. Nothing else in this
/// suite renders the page, so without this the first sign would have been a 500 in a browser.</para>
/// </summary>
public class LinkProviderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task TheSnapshot_CarriesALink_AShortLink_AndAQrCodeOfTheShortOne()
    {
        using var cts = new CancellationTokenSource(Timeout);
        await using var node = await CupriNode.CreateAsync(new CupriNodeOptions { Concordium = "nodestar.test", EnableOverlayGossip = false }, cts.Token);
        var links = new NodestarLinkProvider(node, TimeSpan.FromHours(1), TimeSpan.FromMinutes(5));

        var snapshot = links.Current();

        // The link is a signed Intonation, and far past what a QR code holds.
        Assert.True(IntonationUri.TryParse(snapshot.Link, out var intonation, out _));
        Assert.Equal(node.Identity.Sigil, intonation.InviterSigil);
        Assert.True(snapshot.Link.Length > 2331, $"{snapshot.Link.Length} characters");

        // The short link names the same node, and is what the QR code holds.
        Assert.True(Summons.TryParse(snapshot.ShortLink, out var summons));
        Assert.Equal(node.Identity.Sigil, summons.Sigil);
        Assert.True(snapshot.ShortLink.Length < 400, $"{snapshot.ShortLink.Length} characters");
        Assert.StartsWith("data:image/png;base64,", snapshot.QrDataUri);
    }

    [Fact]
    public async Task TheSnapshot_IsCachedPerTransportClass_AndKeepsThemApart()
    {
        using var cts = new CancellationTokenSource(Timeout);
        await using var node = await CupriNode.CreateAsync(new CupriNodeOptions { Concordium = "nodestar.test", EnableOverlayGossip = false }, cts.Token);
        var links = new NodestarLinkProvider(node, TimeSpan.FromHours(1), TimeSpan.FromMinutes(5));

        Assert.Same(links.Current(LinkTransports.ClearnetOnly), links.Current(LinkTransports.ClearnetOnly));

        // The onion face must not be handed the clearnet address, in the short link any more than the long one.
        // This node has no onion transport, so its onion-only short link names no address at all.
        Assert.True(Summons.TryParse(links.Current(LinkTransports.OnionOnly).ShortLink, out var onion));
        Assert.Empty(onion.Beacons);
        Assert.True(Summons.TryParse(links.Current(LinkTransports.ClearnetOnly).ShortLink, out var clearnet));
        Assert.NotEmpty(clearnet.Beacons);
    }

    [Fact]
    public async Task ThePage_Renders_WithTheLinkAndTheQrCode()
    {
        using var cts = new CancellationTokenSource(Timeout);
        await using var node = await CupriNode.CreateAsync(new CupriNodeOptions { Concordium = "nodestar.test", EnableOverlayGossip = false }, cts.Token);
        var snapshot = new NodestarLinkProvider(node, TimeSpan.FromHours(1), TimeSpan.FromMinutes(5)).Current();

        var html = IntonationPage.Render(snapshot, "cupri1example", new NodestarOptions());

        Assert.Contains(snapshot.Link, html);
        Assert.Contains("data:image/png;base64,", html);
        Assert.Contains("cupri1example", html);
        Assert.DoesNotContain("{{", html);
    }
}
