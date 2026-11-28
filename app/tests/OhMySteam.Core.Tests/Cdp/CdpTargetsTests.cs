using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class CdpTargetsTests
{
    [Fact]
    public void FindSharedContextTargetId_WithGenuineTarget_ReturnsId()
    {
        const string Json = """
            { "result": { "targetInfos": [
              { "targetId": "A", "title": "Steam", "url": "https://steamloopback.host/index.html?x=1" },
              { "targetId": "B", "title": "SharedJSContext", "url": "https://steamloopback.host/index.html?y=2" }
            ] } }
            """;

        CdpTargets.FindSharedContextTargetId(Json).Should().Be("B");
    }

    [Fact]
    public void FindSharedContextTargetId_WithSpoofedTitleOnWebPage_ReturnsNull()
    {
        // A store web page cannot impersonate SharedJSContext: its host is not the loopback host.
        const string Json = """
            { "result": { "targetInfos": [
              { "targetId": "evil", "title": "SharedJSContext", "url": "https://store.steampowered.com/app/1" }
            ] } }
            """;

        CdpTargets.FindSharedContextTargetId(Json).Should().BeNull();
    }

    [Fact]
    public void FindSharedContextTargetId_WhenAbsent_ReturnsNull()
    {
        const string Json = """
            { "result": { "targetInfos": [
              { "targetId": "A", "title": "Friends List", "url": "https://steamloopback.host/index.html" }
            ] } }
            """;

        CdpTargets.FindSharedContextTargetId(Json).Should().BeNull();
    }

    [Fact]
    public void FindSharedContextTargetId_WithMalformedJson_ReturnsNull()
    {
        CdpTargets.FindSharedContextTargetId("not json").Should().BeNull();
    }

    [Fact]
    public void ReadSessionId_WithAttachResult_ReturnsSessionId()
    {
        CdpTargets.ReadSessionId("{\"id\":3,\"result\":{\"sessionId\":\"ABC123\"}}").Should().Be("ABC123");
    }

    [Fact]
    public void ReadSessionId_WithoutSessionId_ReturnsNull()
    {
        CdpTargets.ReadSessionId("{\"id\":3,\"result\":{}}").Should().BeNull();
    }
}
