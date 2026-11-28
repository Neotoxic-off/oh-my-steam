using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using OhMySteam.Core.Cdp;

namespace OhMySteam.Core.Tests.Cdp;

public sealed class CdpSessionTests
{
    [Fact]
    public async Task SendAsync_CorrelatesResponseToItsCommand()
    {
        // A duplex pair of OS pipes, like the loader's pipe: agent writes on one, reads on the other.
        using AnonymousPipeServerStream agentToPeer = new AnonymousPipeServerStream(PipeDirection.Out);
        using AnonymousPipeClientStream peerIn = new AnonymousPipeClientStream(PipeDirection.In, agentToPeer.GetClientHandleAsString());
        using AnonymousPipeServerStream peerToAgent = new AnonymousPipeServerStream(PipeDirection.Out);
        using AnonymousPipeClientStream agentIn = new AnonymousPipeClientStream(PipeDirection.In, peerToAgent.GetClientHandleAsString());

        DuplexStream agentDuplex = new DuplexStream(agentIn, agentToPeer);
        using CdpSession session = new CdpSession(agentDuplex);
        using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = session.ReceiveLoopAsync(cts.Token);

        // The peer echoes each command id back as a result.
        Task peer = Task.Run(async () =>
        {
            CdpFrameReader reader = new CdpFrameReader();
            byte[] buffer = new byte[1024];
            int read = await peerIn.ReadAsync(buffer, cts.Token);
            foreach (string command in reader.Drain(buffer.AsSpan(0, read)))
            {
                using JsonDocument document = JsonDocument.Parse(command);
                int id = document.RootElement.GetProperty("id").GetInt32();
                byte[] response = CdpPipeProtocol.Encode($"{{\"id\":{id},\"result\":{{\"ok\":true}}}}");
                await peerToAgent.WriteAsync(response, cts.Token);
            }
        }, cts.Token);

        string result = await session.SendAsync("Runtime.enable", null, cts.Token);
        await peer;

        using JsonDocument parsed = JsonDocument.Parse(result);
        parsed.RootElement.GetProperty("result").GetProperty("ok").GetBoolean().Should().BeTrue();
    }

    private sealed class DuplexStream(Stream readStream, Stream writeStream) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new System.NotSupportedException();
        public override long Position { get => 0; set => throw new System.NotSupportedException(); }

        public override ValueTask<int> ReadAsync(System.Memory<byte> buffer, CancellationToken cancellationToken) =>
            readStream.ReadAsync(buffer, cancellationToken);

        public override ValueTask WriteAsync(System.ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken) =>
            writeStream.WriteAsync(buffer, cancellationToken);

        public override Task FlushAsync(CancellationToken cancellationToken) => writeStream.FlushAsync(cancellationToken);

        public override void Flush() => writeStream.Flush();
        public override int Read(byte[] buffer, int offset, int count) => readStream.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => writeStream.Write(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new System.NotSupportedException();
        public override void SetLength(long value) => throw new System.NotSupportedException();
    }
}
