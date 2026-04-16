using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Oscilloscope.Core;
using Oscilloscope.Core.Acquire;

namespace Oscilloscope.Transport
{
    /// <summary>
    /// TCP 接收器 — 监听端口，接收外部信号源发来的 SamplePoint 二进制流。
    /// 收到数据后写入 ChannelBuffer（通过 DmaWriter）。
    ///
    /// 协议：纯二进制流，每个 SamplePoint = 16 bytes (Time:8 + Value:8)。
    /// 不握手，不自报。用户在示波器端配置好通道参数后启动监听。
    /// </summary>
    public sealed class TcpReceiver : IDisposable
    {
        private readonly ChannelBuffer _buffer;
        private readonly DmaWriter _writer;
        private Socket? _listener;
        private Socket? _client;
        private bool _isDisposed;

        public int Port { get; }
        public bool IsConnected => _client != null && _client.Connected;
        public long ReceivedBytes { get; private set; }

        public TcpReceiver(ChannelBuffer buffer, int port)
        {
            _buffer = buffer;
            _writer = new DmaWriter(buffer);
            Port = port;
        }

        /// <summary>
        /// 启动监听，等待一个客户端连接，然后持续接收数据。
        /// 阻塞调用线程，直到取消或缓冲区满。
        /// </summary>
        public async Task ListenAndReceiveAsync(CancellationToken ct)
        {
            _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _listener.Bind(new IPEndPoint(IPAddress.Any, Port));
            _listener.Listen(1);

            try
            {
                // 等待连接
                _client = await AcceptAsync(_listener, ct);

                // 接收循环
                await ReceiveLoopAsync(ct);
            }
            catch (OperationCanceledException) { }
            finally
            {
                Disconnect();
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken ct)
        {
            byte[] recvBuf = new byte[SamplePoint.Size * 4096]; // 64KB buffer

            while (!ct.IsCancellationRequested && !_writer.IsFull)
            {
                int bytesRead = await _client!.ReceiveAsync(new ArraySegment<byte>(recvBuf), SocketFlags.None);
                if (bytesRead == 0) break; // 对方断开

                ReceivedBytes += bytesRead;

                // 按完整 SamplePoint 写入
                int completePoints = bytesRead / SamplePoint.Size;
                for (int i = 0; i < completePoints; i++)
                {
                    long time = BitConverter.ToInt64(recvBuf, i * SamplePoint.Size);
                    long value = BitConverter.ToInt64(recvBuf, i * SamplePoint.Size + 8);
                    if (!_writer.Write(time, value))
                        return; // 缓冲区满
                }
            }
        }

        public void Disconnect()
        {
            _client?.Close();
            _client?.Dispose();
            _client = null;
        }

        private static async Task<Socket> AcceptAsync(Socket listener, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<Socket>();
            using var reg = ct.Register(() => tcs.TrySetCanceled());

            listener.BeginAccept(ar =>
            {
                try { tcs.TrySetResult(listener.EndAccept(ar)); }
                catch (Exception ex) { tcs.TrySetException(ex); }
            }, null);

            return await tcs.Task;
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                Disconnect();
                _listener?.Close();
                _listener?.Dispose();
                _isDisposed = true;
            }
        }
    }
}
