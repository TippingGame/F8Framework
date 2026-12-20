---
name: f8-tools-net-workflow
description: Use F8Framework Util.Net to parse HTTP directory listings, check HTTP status or inspect local addresses. For file downloads use f8-features-download-workflow.
---

# Net Tools Workflow



## Use this skill when

- Parse a known HTML directory listing or check URI availability.
- Choose a transport for a single file, status check or long-lived connection.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/Net.cs (~7KB)

## Sources of truth

- Source file: Assets/F8Framework/Runtime/Utility/Net.cs

## Workflow

1. Import `F8Framework.Core`. `Util.Net.GetUrlFiles(html, ref names)` appends the displayed link names to a non-null list. The parser expects one simple double-quoted anchor per line. It ignores parent entries named `../`.
2. `PingURI(url)`, `PingUrlRootFiles(url)` and recursive `PingUrlFileList(url, ref files)` perform blocking requests. Keep them off Unity's main thread. They do not expose per-call cancellation or async callbacks.
3. For general GET or POST, timeouts and response bodies use UnityWebRequest. Use `FF8.Download` for downloads to files and `FF8.Network` for persistent channels.
4. Prefer this deterministic parser fixture in offline validation. Verify HTTP transfer separately against a temporary loopback server.

```csharp
var names = new System.Collections.Generic.List<string>();
Util.Net.GetUrlFiles("<a href=\"data.json\">data.json</a>", ref names);
if (names.Count != 1 || names[0] != "data.json")
    throw new System.IO.InvalidDataException("Listing mismatch");
```

## Output checklist

- Choose a parser for an existing index, or a transport for a network request.
- Validate the expected names or response body.
- For network operations, handle timeouts and failures.
