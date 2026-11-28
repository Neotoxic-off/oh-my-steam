using System.Text.Json;
using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class CdpMessageTests
{
    [Fact]
    public void BuildCommand_WithParams_EmbedsThemObject()
    {
        string json = CdpMessage.BuildCommand(7, "Runtime.evaluate", "{\"expression\":\"1+1\"}");

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        root.GetProperty("id").GetInt32().Should().Be(7);
        root.GetProperty("method").GetString().Should().Be("Runtime.evaluate");
        root.GetProperty("params").GetProperty("expression").GetString().Should().Be("1+1");
    }

    [Fact]
    public void BuildCommand_WithoutParams_OmitsParams()
    {
        string json = CdpMessage.BuildCommand(1, "Runtime.enable");

        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.TryGetProperty("params", out _).Should().BeFalse();
    }

    [Fact]
    public void TryReadResponseId_WithSuccessResponse_ReturnsIdAndNoError()
    {
        CdpMessage.TryReadResponseId("{\"id\":42,\"result\":{}}", out int id, out bool isError)
            .Should().BeTrue();
        id.Should().Be(42);
        isError.Should().BeFalse();
    }

    [Fact]
    public void TryReadResponseId_WithErrorResponse_FlagsError()
    {
        CdpMessage.TryReadResponseId("{\"id\":9,\"error\":{\"message\":\"no\"}}", out int id, out bool isError)
            .Should().BeTrue();
        id.Should().Be(9);
        isError.Should().BeTrue();
    }

    [Fact]
    public void TryReadResponseId_WithEvent_ReturnsFalse()
    {
        CdpMessage.TryReadResponseId("{\"method\":\"Target.attachedToTarget\",\"params\":{}}", out _, out _)
            .Should().BeFalse();
    }
}
