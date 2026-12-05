using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CupriNet.Nodestar.Tests;

public class CourierAdvertisementTests
{
    [Theory]
    [InlineData("https://game.example")]
    [InlineData("https://other.example")]
    [InlineData("null")]
    [InlineData("")]
    public void Wildcard_cors_allows_public_fetches_without_credentials(string origin)
    {
        var options = new NodestarOptions();
        options.CourierAllowedOrigins.Add("*");
        var front = new NodestarWebFront(null!, options, () => null, null, null, NullLogger.Instance)
        { CourierLink = () => "signed-link" };
        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = origin;
        front.CourierAdvertisement(context);
        Assert.Equal("*", context.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Empty(context.Response.Headers.AccessControlAllowCredentials.ToString());
    }

    [Theory]
    [InlineData("https://game.example", true)]
    [InlineData("https://other.example", false)]
    [InlineData("https://game.example.evil.example", false)]
    [InlineData("null", false)]
    [InlineData("", false)]
    public void Cors_allows_only_the_configured_origin(string origin, bool allowed)
    {
        var options = new NodestarOptions();
        options.CourierAllowedOrigins.Add("https://game.example");
        var front = new NodestarWebFront(null!, options, () => null, null, null, NullLogger.Instance)
        { CourierLink = () => "signed-link" };
        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = origin;
        front.CourierAdvertisement(context);
        Assert.Equal(allowed ? origin : "", context.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Equal("Origin", context.Response.Headers.Vary.ToString());
        Assert.Empty(context.Response.Headers.AccessControlAllowCredentials.ToString());
    }

    [Theory]
    [InlineData(false, false, 8080, 200)]
    [InlineData(false, false, 8081, 404)]
    [InlineData(true, false, 8080, 404)]
    [InlineData(false, true, 8080, 404)]
    public void Advertisement_is_available_only_when_enabled_on_clearnet(
        bool torOnly, bool disabled, int localPort, int expectedStatus)
    {
        var options = new NodestarOptions { TorOnly = torOnly, TorFacePort = 8081 };
        var front = new NodestarWebFront(null!, options, () => null, null, null, NullLogger.Instance);
        var called = false;
        if (!disabled) front.CourierLink = () => { called = true; return "signed-courier-link"; };
        var context = new DefaultHttpContext();
        context.Connection.LocalPort = localPort;
        var result = front.CourierAdvertisement(context);
        Assert.Equal(expectedStatus, ((IStatusCodeHttpResult)result).StatusCode ?? StatusCodes.Status200OK);
        Assert.Equal(expectedStatus == 200, called);
        if (called) Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
    }
}
