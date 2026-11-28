using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class CdpTargetClassifierTests
{
    [Theory]
    [InlineData("page", "SharedJSContext", "https://steamloopback.host/index.html?x=1", CdpTargetRole.SharedContext)]
    [InlineData("page", "Welcome to Steam", "https://store.steampowered.com/", CdpTargetRole.Web)]
    [InlineData("page", "Community", "https://steamcommunity.com/app/1", CdpTargetRole.Web)]
    [InlineData("page", "Sign in to Steam", "about:blank?createflags=4098", CdpTargetRole.Login)]
    [InlineData("page", "Steam", "about:blank?createflags=274", CdpTargetRole.Ignore)]
    [InlineData("worker", "SharedJSContext", "https://steamloopback.host/x", CdpTargetRole.Ignore)]
    [InlineData("page", "SharedJSContext", "https://store.steampowered.com/", CdpTargetRole.Web)]
    public void Classify_ReturnsTheRole(string type, string title, string address, CdpTargetRole expected)
    {
        CdpTargetClassifier.Classify(type, title, address).Should().Be(expected);
    }

    [Fact]
    public void Classify_SharedContextTitleOnAWebHost_IsNotSharedContext()
    {
        // A web page cannot pose as SharedJSContext: its host is not the loopback host.
        CdpTargetClassifier.Classify("page", "SharedJSContext", "https://store.steampowered.com/")
            .Should().NotBe(CdpTargetRole.SharedContext);
    }
}
