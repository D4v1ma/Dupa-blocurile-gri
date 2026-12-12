using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Brasov.Net
{
    /// <summary>
    /// One TCP connection speaking the framed protocol. A background task reads frames into <see cref="Incoming"/>;
    /// another writes queued frames, so the game thread never blocks on the network.
    /// </summary>
    public sealed class FramedConnection
    {
        readonly TcpClient _tcp;
        readonly NetworkStream _stream;
        readonly ConcurrentQueue<byte[]> _out = new ConcurrentQueue<byte[]>();
        readonly SemaphoreSlim _signal = new SemaphoreSlim(0);
        readonly int _maxQueued;
        int _queued, _closed, _started;
        volatile bool _closeAfterFlush, _receiveEnded;
        volatile string _closeReason;

        public readonly ConcurrentQueue<(MsgType type, byte[] payload)> Incoming = new ConcurrentQueue<(MsgType, byte[])>();
        public readonly string Remote;
        /// <summary>Incoming frames waiting beyond this count close the connection (flooding).</summary>
        public int maxIncoming = 4000;

        public bool Closed => Volatile.Read(ref _closed) != 0;
        /// <summary>Closed, or closing once the queued frames are sent. Nothing more should be sent or handled.</summary>
        public bool Closing => _closeAfterFlush || Closed;
        public string CloseReason => _closeReason;

        public FramedConnection(TcpClient tcp, int maxQueued = 4096)
        {
            _tcp = tcp;
            _tcp.NoDelay = true;
            _stream = tcp.GetStream();
            _maxQueued = maxQueued;
            try { Remote = tcp.Client.RemoteEndPoint?.ToString() ?? "?"; }
            catch (Exception) { Remote = "?"; }
        }

        public void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0) return;
            Task.Run(ReceiveLoop);
            Task.Run(SendLoop);
        }

        async Task ReceiveLoop()
        {
            var buf = new byte[16384];
            var frames = new FrameReader();
            try
            {
                while (!Closed)
                {
                    int n = await _stream.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                    if (n <= 0) break;
                    // While closing, keep reading (so the socket doesn't reset and lose our last frame) but drop everything.
                    if (_closeAfterFlush) continue;
                    frames.Push(buf, 0, n);
                    while (frames.TryRead(out var type, out var payload)) Incoming.Enqueue((type, payload));
                    if (Incoming.Count > maxIncoming) { Close("flooding"); return; }
                }
                EndReceive("disconnected");
            }
            catch (NetFormatException e) { EndReceive("protocol error: " + e.Message); }
            catch (Exception) { EndReceive("connection lost"); }
        }

        void EndReceive(string reason)
        {
            _receiveEnded = true;
            // A graceful close in progress finishes in the send loop.
            if (!_closeAfterFlush) Close(reason);
        }

        async Task SendLoop()
        {
            try
            {
                while (true)
                {
                    await _signal.WaitAsync().ConfigureAwait(false);
                    if (Closed) return;
                    while (_out.TryDequeue(out var frame))
                    {
                        Interlocked.Decrement(ref _queued);
                        await _stream.WriteAsync(frame, 0, frame.Length).ConfigureAwait(false);
                    }
                    if (_closeAfterFlush)
                    {
                        while (_out.TryDequeue(out var frame)) await _stream.WriteAsync(frame, 0, frame.Length).ConfigureAwait(false);
                        await _stream.FlushAsync().ConfigureAwait(false);
                        // Half-close and give the other side a moment to read the last frame and hang up.
                        try { _tcp.Client.Shutdown(SocketShutdown.Send); } catch (Exception) { }
                        for (int i = 0; i < 50 && !_receiveEnded; i++) await Task.Delay(20).ConfigureAwait(false);
                        Close(_closeReason ?? "closed");
                        return;
                    }
                }
            }
            catch (Exception)
            {
                Close("connection lost");
            }
        }

        public void Send(byte[] frame)
        {
            if (Closed || _closeAfterFlush || frame == null) return;
            if (Interlocked.Increment(ref _queued) > _maxQueued) { Close("too slow"); return; }
            _out.Enqueue(frame);
            _signal.Release();
        }

        /// <summary>Sends <paramref name="frame"/> after everything already queued, then closes.</summary>
        public void SendAndClose(byte[] frame, string reason)
        {
            if (Closed || _closeAfterFlush) return;
            _closeReason = reason;
            if (frame != null) _out.Enqueue(frame);
            _closeAfterFlush = true;
            _signal.Release();
        }

        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            if (_closeReason == null) _closeReason = reason;
            try { _signal.Release(); } catch (Exception) { }
            try { _tcp.Close(); } catch (Exception) { }
        }
    }
}
