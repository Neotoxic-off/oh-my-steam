using System;
using System.Collections.Generic;
using System.Text;

namespace OhMySteam.Core.Cdp;

/// <summary>
/// Framing for Chromium's <c>--remote-debugging-pipe</c>: each CDP message is UTF-8 JSON followed
/// by a single NUL byte. This is the wire the native loader hands the agent.
/// </summary>
public static class CdpPipeProtocol
{
    /// <summary>The byte that terminates each message on the pipe.</summary>
    public const byte Delimiter = 0;

    /// <summary>Encodes one JSON message as a framed pipe payload.</summary>
    public static byte[] Encode(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        int length = Encoding.UTF8.GetByteCount(json);
        byte[] frame = new byte[length + 1];
        Encoding.UTF8.GetBytes(json, frame);
        frame[length] = Delimiter;
        return frame;
    }
}

/// <summary>
/// Reassembles whole CDP messages from arbitrary pipe chunks. The pipe delivers bytes in any sizes,
/// so a message may span chunks or several may arrive at once; <see cref="Drain"/> yields each
/// complete message once its terminator is seen.
/// </summary>
public sealed class CdpFrameReader
{
    private readonly List<byte> _buffer = [];

    /// <summary>Adds a chunk and returns every complete message it completed, in order.</summary>
    public IReadOnlyList<string> Drain(ReadOnlySpan<byte> chunk)
    {
        List<string> messages = [];
        foreach (byte value in chunk)
        {
            if (value == CdpPipeProtocol.Delimiter)
            {
                messages.Add(Encoding.UTF8.GetString(_buffer.ToArray()));
                _buffer.Clear();
            }
            else
            {
                _buffer.Add(value);
            }
        }

        return messages;
    }

    /// <summary>Bytes buffered for a message not yet terminated.</summary>
    public int PendingByteCount => _buffer.Count;
}
