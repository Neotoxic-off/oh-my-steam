using System.Collections.Generic;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class CdpPipeProtocolTests
{
    [Fact]
    public void Encode_AppendsNulTerminator()
    {
        byte[] frame = CdpPipeProtocol.Encode("{\"id\":1}");

        frame[^1].Should().Be(CdpPipeProtocol.Delimiter);
        Encoding.UTF8.GetString(frame[..^1]).Should().Be("{\"id\":1}");
    }

    [Fact]
    public void Drain_SplitsMultipleMessagesInOneChunk()
    {
        CdpFrameReader reader = new CdpFrameReader();
        byte[] chunk = [.. CdpPipeProtocol.Encode("a"), .. CdpPipeProtocol.Encode("b")];

        IReadOnlyList<string> messages = reader.Drain(chunk);

        messages.Should().Equal("a", "b");
        reader.PendingByteCount.Should().Be(0);
    }

    [Fact]
    public void Drain_ReassemblesMessageSplitAcrossChunks()
    {
        CdpFrameReader reader = new CdpFrameReader();
        byte[] whole = CdpPipeProtocol.Encode("hello");

        IReadOnlyList<string> first = reader.Drain(whole.AsSpan(0, 3));
        IReadOnlyList<string> second = reader.Drain(whole.AsSpan(3));

        first.Should().BeEmpty();
        second.Should().Equal("hello");
    }

    [Fact]
    public void Drain_KeepsTrailingPartialMessageBuffered()
    {
        CdpFrameReader reader = new CdpFrameReader();

        IReadOnlyList<string> messages = reader.Drain(Encoding.UTF8.GetBytes("partial"));

        messages.Should().BeEmpty();
        reader.PendingByteCount.Should().Be("partial".Length);
    }
}
