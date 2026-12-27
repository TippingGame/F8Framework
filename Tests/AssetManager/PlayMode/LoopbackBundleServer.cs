#if UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace F8Framework.AssetManager.PlayModeTests
{
    // 只提供构造时选定的测试包。客户端传入的路径不参与磁盘读取。
    internal sealed class LoopbackBundleServer : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly Thread worker;
        private readonly Dictionary<string, string> files = new Dictionary<string, string>();
        private readonly int offset;
        private readonly ConcurrentDictionary<string, int> requests = new ConcurrentDictionary<string, int>();
        private readonly ManualResetEventSlim gate = new ManualResetEventSlim(true);
        private readonly string prefix;
        private volatile bool stopped;
        private volatile string blocked;
        private volatile string missing;
        private volatile string truncated;
        private Exception failure;

        internal string Address { get; }
        internal string Url(string name) => Address + prefix + name;
        internal int Count(string name) => requests.TryGetValue(prefix + name, out int count) ? count : 0;
        internal void SetMissing(string name) => missing = name == null ? null : prefix + name;
        internal void SetTruncated(string name) => truncated = name == null ? null : prefix + name;
        internal void Hold(string name)
        {
            gate.Reset();
            blocked = prefix + name;
        }
        internal void Resume() => gate.Set();

        internal LoopbackBundleServer(string folder, string platform, string[] names, int offset = 0)
        {
            prefix = "/Remote/" + platform + "/AssetBundles/" + platform + "/";
            this.offset = offset;
            foreach (string name in names) files.Add(prefix + name, Path.Combine(folder, name));
            listener.Start();
            Address = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            worker = new Thread(Serve) { IsBackground = true, Name = "F8 bundle tests" };
            worker.Start();
        }

        private void Serve()
        {
            try
            {
                while (!stopped)
                {
                    using var client = listener.AcceptTcpClient();
                    client.ReceiveTimeout = client.SendTimeout = 2500;
                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    string request = reader.ReadLine();
                    if (request == null) continue;
                    while (!string.IsNullOrEmpty(reader.ReadLine())) { }
                    var parts = request.Split(' ');
                    string path = parts.Length == 3 && parts[0] == "GET" ? parts[1] : "";
                    requests.AddOrUpdate(path, 1, (_, count) => count + 1);
                    if (path == blocked && !gate.Wait(10000)) throw new TimeoutException(path);
                    if (stopped) return;
                    bool found = files.TryGetValue(path, out string file) && path != missing;
                    string status = found ? "200 OK" : "404 Not Found";
                    var body = found ? File.ReadAllBytes(file) : null;
                    int length = found ? body.Length + offset : 0;
                    byte[] header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {length}\r\n" +
                        "Content-Type: application/octet-stream\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                    stream.Write(header, 0, header.Length);
                    if (!found) continue;
                    if (offset > 0) stream.Write(new byte[offset], 0, offset);
                    // 保留声明的长度，仅发一半数据就关闭连接。
                    stream.Write(body, 0, path == truncated ? body.Length / 2 : body.Length);
                }
            }
            catch (Exception exception)
            {
                if (!stopped) failure = exception;
            }
        }

        public void Dispose()
        {
            stopped = true;
            gate.Set();
            listener.Stop();
            if (!worker.Join(3500)) throw new TimeoutException("F8 loopback server did not stop.");
            gate.Dispose();
            if (failure != null) throw new IOException("F8 loopback server failed.", failure);
        }
    }
}
#endif
