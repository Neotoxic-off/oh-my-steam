using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using OhMySteam.Core.Agent;
using OhMySteam.Core.Cdp;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Agent;

public sealed class AgentHostTests
{
    [Fact]
    public async Task ApplyThemeAsync_WithUnsafeCss_ReturnsViolationsAndInjectsNothing()
    {
        // A stream that fails any write, so a safe-path injection would throw if attempted.
        using CdpSession session = new CdpSession(new ThrowOnWriteStream());
        AgentHost host = new AgentHost(session, "(css)=>css");

        CssSanitizeResult result = await host.ApplyThemeAsync("@import url(https://evil/a);", CancellationToken.None);

        result.IsSafe.Should().BeFalse();
        result.Violations.Should().Contain(v => v.Rule == "import");
    }

    private sealed class ThrowOnWriteStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => 0;
        public override long Position { get => 0; set { } }

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("injection must not happen for unsafe CSS");

        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
    }
}
