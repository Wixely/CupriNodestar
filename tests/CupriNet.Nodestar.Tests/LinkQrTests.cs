using Xunit;

namespace CupriNet.Nodestar.Tests;

public class LinkQrTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(2400)]
    public void Links_that_fit_a_QR_produce_a_PNG(int length)
    {
        var uri = NodestarLinkProvider.RenderQr(new string('a', length));
        Assert.StartsWith("data:image/png;base64,", uri);
        var png = Convert.FromBase64String(uri.Split(',')[1]);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
    }

    [Fact]
    public void Oversized_links_remain_available_without_a_QR()
    {
        var link = "cuprinet://intone/" + new string('a', 5000);
        var qr = NodestarLinkProvider.RenderQr(link);
        Assert.Empty(qr);
        var html = IntonationPage.Render(new LinkSnapshot(link, link, qr, DateTimeOffset.UtcNow), null,
            new NodestarOptions());
        Assert.Contains(link, html);
        Assert.Contains("id=\"qr\" hidden", html);
        Assert.Contains("Copy the connection link above.", html);
    }
}
