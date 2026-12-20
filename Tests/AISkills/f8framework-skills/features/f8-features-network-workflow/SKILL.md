---
name: f8-features-network-workflow
description: Use when implementing or troubleshooting Network feature workflows — TCP, KCP, WebSocket client and server communication in F8Framework.
---

# Network Feature Workflow

> **⚠️ IMPORTANT**: Before using this feature, you **MUST** formally initialize F8Framework in the launch sequence. Ensure `ModuleCenter.Initialize(this);` has run first, then create the required module, for example `FF8.Network = ModuleCenter.CreateModule<NetworkManager>();`.


## Use this skill when

- The task is about network communication using TCP, KCP, or WebSocket.
- The user needs to create client or server channels.
- Troubleshooting connection, data transfer, or disconnection issues.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. For usage docs, read: Assets/F8Framework/Tests/Network/README.md

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/Network
- Test docs: Assets/F8Framework/Tests/Network

## Key classes and interfaces

| Class | Role |
|-------|------|
| `NetworkManager` | Core module. Access via `FF8.Network`. |
| `TcpClientChannel` | TCP client connection. |
| `TcpServerChannel` | TCP server listener. |
| `KcpClientChannel` | KCP client connection (reliable UDP). |
| `KcpServerChannel` | KCP server listener. |
| `SimpleWebClient` | WebSocket client. |
| `SimpleWebServer` | WebSocket server. |

## API quick reference

### TCP/KCP Client

Import `F8Framework.Core` and `F8Framework.Launcher`. Keep one launcher driving `ModuleCenter.Update()`. Start a test peer on an ephemeral loopback port before using this client example.

```csharp
// Coroutine body. Supply port for a TCP peer that echoes Telepathy frames.
var client = new TcpClientChannel("TCP_CLIENT");
byte[] ping = { 0x46, 0x38 };
bool sent = false, echoed = false;
client.OnConnected += () => sent = client.SendMessage(ping);
client.OnDataReceived += data =>
    echoed = data.Length >= 2 && data[0] == ping[0] && data[1] == ping[1];
FF8.Network.AddChannel(client);
try
{
    client.Connect("127.0.0.1", port);
    float stop = UnityEngine.Time.realtimeSinceStartup + 8;
    while (!echoed && UnityEngine.Time.realtimeSinceStartup < stop)
        yield return null;
    if (!sent || !echoed) throw new System.TimeoutException("TCP echo failed");
}
finally
{
    client.Close();
    FF8.Network.RemoveChannel(client);
}
```

- `Connect` is asynchronous. Send after `OnConnected`. TCP uses Telepathy framing with a four-byte big-endian payload length.
- The TCP channel forwards the pooled ArraySegment backing array as `byte[]`. Decode the known fixed-size payload during the callback. Its array length can exceed the message length. For variable sizes preserve the original segment bounds in the adapter or define validated framing at the application layer.
- `Close` disconnects and `RemoveChannel` queues deregistration. Allow the next update to process removal. Use `KcpClientChannel` with a KCP peer for reliable UDP.

### TCP/KCP Server
```csharp
var server = new TcpServerChannel("TCP_SERVER", 8010);
server.OnConnected += (id, ip) => LogF8.LogNet($"Client {id} connected from {ip}");
server.OnDataReceived += (id, data) => LogF8.LogNet($"Data from {id}");
server.OnDisconnected += id => LogF8.LogNet($"Client {id} disconnected");
if (!server.Start()) throw new System.InvalidOperationException("TCP start failed");
FF8.Network.AddChannel(server);
// Keep server alive. On teardown call server.Close() and FF8.Network.RemoveChannel(server).
```

### WebSocket Client

Import `System` and `JamesFrowen.SimpleWeb`. Reference the bundled SimpleWebTransport assembly. Declare a field `SimpleWebClient wsClient`, call `wsClient.ProcessMessageQueue()` in Update and `wsClient.Disconnect()` during teardown. This example sends a message once connected.

```csharp
var tcpConfig = new TcpConfig(true, 5000, 5000);
wsClient = SimpleWebClient.Create(32000, 100, tcpConfig);
wsClient.onConnect += () => wsClient.Send(new ArraySegment<byte>(new byte[] { 1, 2 }));
wsClient.onDisconnect += () => { };
wsClient.onData += data => LogF8.LogNet($"Received {data.Count} bytes");
wsClient.onError += e => LogF8.LogNet(e.Message);
wsClient.Connect(new Uri("ws://127.0.0.1:7778"));
```

### WebSocket Server

Use the bundled server on a supported desktop target. Supply a configured `SslConfig` and a valid port. Declare a field `SimpleWebServer wsServer`, call `wsServer.ProcessMessageQueue()` in Update and `wsServer.Stop()` on teardown. The echo callback uses the received segment while its buffer is valid.

```csharp
var tcpConfig = new TcpConfig(true, 5000, 5000);
wsServer = new SimpleWebServer(100, tcpConfig, 32000, 5000, sslConfig, 1000);
wsServer.onConnect += connection => LogF8.LogNet($"Connected {connection.Id}");
wsServer.onDisconnect += connection => LogF8.LogNet($"Disconnected {connection.Id}");
wsServer.onData += (connection, data) => wsServer.SendOne(connection, data);
wsServer.onError += (connection, error) => LogF8.LogNet(error.Message);
wsServer.Start(checked((ushort)port));
```

### Optional multi-threading
```csharp
FF8.Network.StartThread(); // Note: WebGL does not support threads
```

## Workflow

1. Choose protocol: TCP (reliable), KCP (reliable UDP, low latency), WebSocket (browser/cross-platform).
2. Create channel with name and port.
3. Register connection callbacks before connecting.
4. Add TCP and KCP channels to `FF8.Network`. The standalone SimpleWeb objects have their own queue.
5. For WebSocket, call `ProcessMessageQueue()` in Update.
6. Serialize data as `byte[]` for transmission.
7. Handle reconnection logic in `OnDisconnected` callback.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Connection refused | Server not running or wrong port | Verify server address and port |
| WebGL thread crash | Using `StartThread()` on WebGL | Don't use multi-threading on WebGL |
| SSL handshake fails | Invalid certificate | Check SSL config and cert.json. Ensure SslProtocols.Tls12 is used. |
| Data mismatch | Serialization error | Ensure client and server use same byte order/format |

## Cross-module dependencies

- ModuleCenter drives TCP and KCP ticks unless the separate network thread is explicitly enabled. Marshal Unity API access to the Unity thread when using the threaded path.

## Output checklist

- Protocol selected (TCP/KCP/WebSocket).
- Client and/or server channels configured.
- Data serialization format defined.
- Validation status and remaining risks.
