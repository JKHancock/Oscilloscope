using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Oscilloscope.Core;

namespace Oscilloscope.Transport
{
    /// <summary>
    /// TCP 发送器 — 连接到示波器的 TCP 接收端口，持续发送 SamplePoint 二进制流。
    /// 供 Mock 信号发生器使用。
    /// </summary>
    public sealed class TcpSender : IDisposable
    {
        private Socket? _client;
        private bool _isDisposed;

        public string Host { get; }
        public int Port { get; }
        public bool IsConnected => _client != null && _client.Connected;
        public long SentPoints { get; private set; }

        public TcpSender(string host, int port)
        {
            Host = host;
            Port = port;
        }

        /// <summary>连接到示波器</summary>
        public async Task ConnectAsync(CancellationToken ct = default)
        {
            _client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await _client.ConnectAsync(new IPEndPoint(IPAddress.Parse(Host), Port), ct);
        }

        /// <summary>发送单个 SamplePoint</summary>
        public bool Send(SamplePoint sample)
        {
            if (_client == null || !_client.Connected) return false;
            byte[] buf = new byte[SamplePoint.Size];
            BitConverter.TryWriteBytes(buf.AsSpan(0, 8), sample.Time);
            BitConverter.TryWriteBytes(buf.AsSpan(8, 8), sample.Value);
            _client.Send(buf);
            SentPoints++;
            return true;
        }

        /// <summary>批量发送 SamplePoint</summary>
        public int SendBatch(ReadOnlySpan<SamplePoint> samples)
        {
            if (_client == null || !_client.Connected) return 0;

            int count = samples.Length;
            byte[] buf = new byte[count * SamplePoint.Size];

            for (int i = 0; i < count; i++)
            {
                BitConverter.TryWriteBytes(buf.AsSpan(i * SamplePoint.Size, 8), samples[i].Time);
                BitConverter.TryWriteBytes(buf.AsSpan(i * SamplePoint.Size + 8, 8), samples[i].Value);
            }

            _client.Send(buf, count * SamplePoint.Size, SocketFlags.None);
            SentPoints += count;
            return count;
        }

        public void Disconnect()
        {
            _client?.Close();
            _client?.Dispose();
            _client = null;
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                Disconnect();
                _isDisposed = true;
            }
        }
    }
}
