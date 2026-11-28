using AwesomeAssertions;
using OhMySteam.Core.Agent;

namespace OhMySteam.Core.Tests.Agent;

public sealed class AgentCommandTests
{
    [Theory]
    [InlineData("{\"op\":\"apply\",\"id\":\"onyx\"}", AgentOp.Apply, "onyx")]
    [InlineData("{\"op\":\"install\",\"id\":\"dracula\"}", AgentOp.Install, "dracula")]
    [InlineData("{\"op\":\"remove\",\"id\":\"nord\"}", AgentOp.Remove, "nord")]
    public void TryParse_WithValidIdCommand_ParsesOpAndId(string json, AgentOp op, string id)
    {
        bool ok = AgentCommand.TryParse(json, out AgentCommand? command, out _);

        ok.Should().BeTrue();
        command.Should().Be(new AgentCommand(op, id));
    }

    [Theory]
    [InlineData("{\"op\":\"list\"}", AgentOp.List)]
    [InlineData("{\"op\":\"off\"}", AgentOp.Off)]
    public void TryParse_WithNoIdCommand_IgnoresId(string json, AgentOp op)
    {
        bool ok = AgentCommand.TryParse(json, out AgentCommand? command, out _);

        ok.Should().BeTrue();
        command.Should().Be(new AgentCommand(op, null));
    }

    [Theory]
    [InlineData("{\"op\":\"nuke\",\"id\":\"onyx\"}")]           // unknown op
    [InlineData("{\"op\":\"apply\"}")]                          // missing id
    [InlineData("{\"op\":\"apply\",\"id\":\"../etc\"}")]        // path, not an id
    [InlineData("{\"op\":\"apply\",\"id\":\"Onyx\"}")]          // uppercase not allowed
    [InlineData("{\"id\":\"onyx\"}")]                           // no op
    [InlineData("not json")]
    public void TryParse_WithInvalidCommand_Rejects(string json)
    {
        bool ok = AgentCommand.TryParse(json, out AgentCommand? command, out string? error);

        ok.Should().BeFalse();
        command.Should().BeNull();
        error.Should().NotBeNullOrEmpty();
    }
}
