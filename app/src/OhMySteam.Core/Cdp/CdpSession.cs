using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OhMySteam.Core.Cdp;

/// <summary>
/// Speaks the Chrome DevTools Protocol over a duplex stream (the native loader's pipe). It frames
/// outgoing commands, correlates each response to its awaiting caller by <c>id</c>, and surfaces
/// unsolicited CDP events.
/// </summary>
public sealed class CdpSession(Stream stream) : IDisposable
{
    private readonly Stream _stream = stream;
    private readonly CdpFrameReader _reader = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<string>> _pending = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _nextId;

    /// <summary>Called for every CDP message that is not a command response (a protocol event).</summary>
    public Action<string>? EventReceived { get; set; }

    /// <summary>Sends a command and completes when its response arrives.</summary>
    /// <param name="method">CDP method, e.g. "Runtime.evaluate".</param>
    /// <param name="paramsJson">A ready JSON object for params, or null.</param>
    public async Task<string> SendAsync(
        string method,
        string? paramsJson,
        CancellationToken cancellationToken,
        string? sessionId = null)
    {
        int id = Interlocked.Increment(ref _nextId);
        TaskCompletionSource<string> completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = completion;

        byte[] frame = CdpPipeProtocol.Encode(CdpMessage.BuildCommand(id, method, paramsJson, sessionId));
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }

        using (cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken)))
        {
            return await completion.Task.ConfigureAwait(false);
        }
    }

    /// <summary>Reads frames until the stream ends or cancellation, dispatching responses and events.</summary>
    public async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        while (!cancellationToken.IsCancellationRequested)
        {
            int read = await _stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            foreach (string message in _reader.Drain(buffer.AsSpan(0, read)))
            {
                Dispatch(message);
            }
        }
    }

    private void Dispatch(string message)
    {
        if (CdpMessage.TryReadResponseId(message, out int id, out _)
            && _pending.TryRemove(id, out TaskCompletionSource<string>? completion))
        {
            completion.TrySetResult(message);
        }
        else
        {
            EventReceived?.Invoke(message);
        }
    }

    public void Dispose()
    {
        _writeLock.Dispose();
        _stream.Dispose();
    }
}
