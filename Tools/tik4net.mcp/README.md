# tik4net.mcp

An [MCP](https://modelcontextprotocol.io) server that exposes MikroTik routers to an MCP client
(Claude Code, Claude Desktop, …) through [tik4net](https://github.com/danikf/tik4net). It provides four
tools:
- **`mikrotik_call`** — runs any RouterOS command over **every** tik4net transport, so you can inspect and
  modify a router, or debug/compare the wire protocol across transports, from an AI assistant.
- **`mikrotik_cli_complete`** — drives RouterOS terminal **Tab-completion** to enumerate the menu tree and
  an object's settable parameters (the scriptable way to "map" a router / resolve an entity's writable
  fields). CLI terminal transports only.
- **`mikrotik_discover`** — finds MikroTik routers on the local segment via MNDP broadcast. No host, no
  credentials — the tool to reach for when you do not yet know the router's address or MAC.
- **`mikrotik_romon_discover`** — scans a router's **RoMON** overlay and returns the RoMON id of each
  neighbour: the id `mikrotik_call` needs to reach a router *through* that one, including routers with no
  IP address and routers this machine cannot route to.

## Install

```
dotnet tool install -g tik4net.mcp
```

This puts `tik4net-mcp` on your PATH (requires the .NET 10 runtime). Point your MCP client at that
command over stdio:

```jsonc
{
  "mcpServers": {
    "tik4net-mcp": {
      "command": "tik4net-mcp",
      "type": "stdio"
    }
  }
}
```

That is the right setup for *using* the server. Developing it is a different story, below.

## Working on the server (or on tik4net itself)

A server process holds a lock on the binary it runs. Run it straight from `bin/` and
`dotnet build tik4net.sln` fails; run it from the installed global tool and reinstalling fails
instead — including when the lock belongs to a *different* client session you did not want to
disturb. Neither is a good edit loop.

So in this repository the checked-in [`.mcp.json`](../../.mcp.json) starts the server through
[`run-dev.ps1`](run-dev.ps1), which copies `bin/<Configuration>/net10.0` into a throw-away directory
under `%TEMP%` and runs it from there. Nothing inside the repository or the tool store is ever
locked, and the loop becomes:

```
dotnet build tik4net.sln          # never blocked, however many clients are connected
```

and that is all: the next call is answered by the new build. The staged copy runs as a **relay**
(`tik4net.mcp --relay`, [`DevRelay.cs`](DevRelay.cs)) that runs the real server as a child; when a request
arrives after a rebuild, it stages the new build, replays the client's handshake to it, retires the old
child and tells the client `notifications/tools/list_changed`. No reconnect, no uninstall, no NuGet cache
purge, no stopping anyone else's server. It swaps only between calls, never with an answer outstanding,
and only once the build output is two seconds old, so a half-written build is never copied. A change to
`DevRelay.cs` itself is the one thing that still needs a reconnect: the relay runs from the copy staged at
connect time.

The script does not build — an MCP client cannot report a build failure, it would just get a server
that never starts — so it always runs the output of your last build, and says which one on stderr.
It stages `Debug` by default (what a plain `dotnet build` produces); override with
`-Configuration Release` or `$env:TIK4NET_MCP_CONFIGURATION`. Staged copies older than two days are
deleted on the next launch, skipping any that a server is still using.

**The server runs from one of eight fixed directories**, `%TEMP%\tik4net.mcp-dev\slot-0` … `slot-7`, the first
one no other session is using. Windows Firewall keys its rules on the program's path, so the "allow access"
prompt comes once per slot, not once per build — and a prompt that is dismissed becomes a **Block** rule, which
drops the inbound broadcast `mikrotik_discover` listens for, and with it a MAC-layer call given an IP address
instead of a MAC (`cannot determine MAC address`). Calls the router answers are not affected. Allow the slots once
(elevated):

```powershell
0..7 | ForEach-Object { New-NetFirewallRule -DisplayName "tik4net.mcp dev slot $_" -Direction Inbound -Action Allow -Protocol UDP -Program "$env:TEMP\tik4net.mcp-dev\slot-$_\tik4net.mcp.exe" }
```

It is a PowerShell script, so on Linux/macOS use the installed-tool configuration shown above and
reinstall after each change.

### Installing from source

For a fresh machine, or to use this build outside the repository:

```
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/tik4net.mcp/install-tool.ps1
```

`install-tool.ps1` stops any running server (which would otherwise hold a lock on its own binary),
packs Release, and reinstalls the global tool. Use it for every refresh, not just the first install
— `dotnet tool update` is a no-op while the version is unchanged, so a rebuilt 4.0.0 would silently
leave the old binary in place. Pass `-Force` to skip the confirmation prompt when running
non-interactively.

Restart your MCP client afterwards; it will not reconnect to the replaced server on its own.

> **Do not point your MCP client at `dotnet run --project Tools/tik4net.mcp/…`.** That server holds
> a lock on its own `bin/` output, and `dotnet build tik4net.sln` — which includes this project —
> then fails. Use `run-dev.ps1` (staged copy) or the installed tool (outside the repository).

### Its commands are `mcp`-tagged on the wire

Every binary-API `.tag` this server sends reads `mcp-<pid>-<stamp>-<counter>`, where a program that has
not set a prefix uses `app` instead. So a wire trace or a router-side capture that has both this server
and the integration suite in it says which command came from which — and the `pid` field means two
processes running at once can never issue the same tag, which a bare counter starting at 1 in every
process could not promise.

This is for reading traces, not for correctness: RouterOS echoes a tag back on the session that sent it
and each connection reads only its own socket, so identical values in two processes were never actually
confusable.

## The `mikrotik_call` tool

| Parameter         | Type     | Description |
|-------------------|----------|-------------|
| `command`         | string   | API command path, e.g. `/ip/address/print`, `/system/resource/print` |
| `connectionString` | string | The whole connection as one connection string (`TikConnectionSetup.FromConnectionString`), in place of the connection parameters below: `transport=Ssh;host=192.168.88.1;user=admin;password=secret`. Without `transport` the tool's default is used; an unknown key is refused, and so is a connection parameter given beside it |
| `host`            | string   | Router IP or hostname (required without `connectionString`) |
| `username`        | string   | Login user (required without `connectionString`) |
| `password`        | string   | Login password (may be empty), or a reference read by the server: `env:TIK4NET_…` or `file:<any path>/TIK4NET_…` (only names starting with `TIK4NET_`; no `dpapi:`) — the same holds for `romonAgentPassword` and the passwords in `connectionString` |
| `transport`       | string   | Transport (default `Api`): `Api`, `ApiSsl`, `Rest`, `RestSsl`, `Telnet`, `Ssh`, `MacTelnet`, `WinboxCli`, `WinboxCliMac`, `WinboxNative`, `WinboxNativeMac` |
| `port`            | int      | TCP/UDP port; `0` = transport default |
| `routerMac`       | string   | Router MAC — only the MAC-layer transports `MacTelnet` / `WinboxCliMac` / `WinboxNativeMac` (else MNDP discovery) |
| `allowInvalidCertificate` | bool | `ApiSsl` / `RestSsl`: accept a self-signed or invalid router certificate (default `false` — validated against the OS trust store) |
| `traceLevel`      | string   | `off` (default), `words` (raw words/CLI lines), or `bytes` (words **plus** a byte/frame-level wire trace: pre-ANSI terminal bytes, mepty `PULL`/prompt/settle notes, M2 frame chunks, socket I/O). The byte trace is process-wide: a second `bytes` call while one runs is refused with `ERROR (argument): another byte trace is running` |
| `traceChannels`   | string[] | `bytes` only: keep just these channels; omit = all. The set is not closed — the main ones are `api.word`, `rest.http`, `telnet.sock`, `ssh.pty`, `mactelnet.udp`, `login`, `wbxcli.mepty`, `wbxtcp.frame`, `wbxtcp.sock`, `wbx.codec`, `wbx.session`, `wbx.romon` and the CLI family's `cli.*` (`cli.page`, `cli.json`, `cli.dsv`, `cli.resync`, `cli.cancel`); run once unfiltered to see what a transport emits |
| `includeRawTrace` | bool     | Back-compat alias for `traceLevel='words'` |
| `includeRouterLog`| bool     | Also append the router's own `/log` lines emitted **during** the command, as a `--- ROUTER LOG ---` section — captured over a **separate** connection, never less private than the call: the binary API for a call already in clear text (`Api`, `Rest`, `Telnet`, `MacTelnet`; on the given `port` when the transport is `Api`, else 8728), API-SSL for `ApiSsl`/`RestSsl` (with the call's certificate options; the given `port` when the transport is `ApiSsl`, else 8729), and the call's own transport for `Ssh` and the `Winbox*` transports. It never perturbs the session under test and stays out of the wire trace; through a RoMON agent, over a second relayed session |
| `routerLogTail`   | int      | Max router-log lines to keep (`includeRouterLog` only), default `200` |
| `executeMode`     | string   | `auto` (default: `add` through `ExecuteScalar`, `set`/`unset`/`remove`/`move`/`enable`/`disable`/`comment` through `ExecuteNonQuery`, any other verb as a read through `ExecuteList`) or `nonquery` (force `ExecuteNonQuery()` for action verbs like `/system/script/run`, which the read refuses with `NotSupportedException` on the command transports) |
| `romonAgentHost`  | string   | RoMON: the agent to go through — IP/hostname, or on `MacTelnet` its MAC. When set, `host` is the **target's RoMON id** and `username`/`password` are the **target's**. `Telnet`, `Ssh`, `MacTelnet` (through `/tool romon ssh`) and the four `Winbox*` transports (through the agent's WinBox relay); not `Api`/`Rest` |
| `romonAgentUsername` | string | RoMON: user on the agent (required with `romonAgentHost`) |
| `romonAgentPassword` | string | RoMON: password on the agent (may be empty) |
| `romonAgentPort`  | int      | RoMON: the agent's port; `0` = transport default (`port` and `routerMac` are refused through RoMON) |
| `parameters`      | string[] | Extra API words — filter `?name=value`, name-value `=name=value` |

All transports accept the same `command` / `parameters` format. Only `Api` / `ApiSsl` support
Listen/Streaming.

**The answer.** A read answers with a JSON array of its rows, or `OK (no data returned)` when there are none.
`get` answers with one row named after its `value-name` (`[{"name": "CHR"}]`), or `ret` — the whole row as one
as-value string — without one; a row that is not there is no rows. `add` answers `[{"ret": "*AB"}]`, the new
`.id` under the API's own word. A write answers `OK (no data returned)`, `nonquery` `OK (action executed, no
data returned)`, and a failure one `ERROR (<kind>): <message>` line — `argument`, `auth`, `network`, `trap`,
`romon: …`, `cancelled`, or the exception's type name. A call the client cancels cancels the running command
on every transport (each runs commands asynchronously); connecting is not cancelled.

### The build stamp

Every tool response names the assemblies that produced it — version, the **build timestamp of both**, and
the path they ran from: `mikrotik_call` appends a trailing
`--- MCP SERVER --- tik4net.mcp 4.0.0 built 2026-08-25 09:46:25, tik4net.dll built 2026-08-25 09:46:54 (…)`
line, and the other tools carry the same text in a `serverBuild` property.

The dev launcher runs each session from a throw-away copy of the build output, so the server can be
replaced while clients are connected — which also means the repository cannot tell you which build is
answering. The relay moves to a new build on the first call after it, so the stamp is how you confirm
it did.

Two timestamps because they move independently, and the one that matters is usually not the wrapper: a
solution build after a library-only edit refreshes `tik4net.dll` in the output directory while MSBuild
skips `tik4net.mcp.dll`, whose own compile is up to date. A `tik4net.mcp` timestamp older than your edit
is therefore not evidence the answer is stale.

You do not have to compare by hand. `run-dev.ps1` passes the directory it staged from in
`TIK4NET_MCP_SOURCE_DIR`, and the server re-checks it on every call: when the repository has been built
since, the stamp gains `— STALE: … this answer describes the PREVIOUS code; the dev relay switches to the
new build on the next call.` — a build that landed during the call, or one still inside its two settling
seconds. No note means the running copy matches the last build. The installed global tool has no source
directory to be behind, so it never carries the note.

### Examples

```jsonc
// read
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "command": "/system/resource/print" }

// filtered print
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "command": "/ip/firewall/filter/print", "parameters": ["?action=drop"] }

// compare a transport against the API baseline, with raw word trace
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "command": "/ip/address/print", "transport": "WinboxNative", "traceLevel": "words" }

// byte/frame-level wire trace of a WinBox CLI command (diagnose a terminal hang/desync)
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "command": "/interface/print", "parameters": ["detail"], "transport": "WinboxCli",
  "traceLevel": "bytes", "traceChannels": ["wbxcli.mepty"] }

// wire trace + the router's own log lines for the same command (device-side view alongside ours)
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "command": "/tool/wol", "parameters": ["=mac=00:11:22:33:44:55", "=interface=badiface"],
  "transport": "Telnet", "traceLevel": "bytes", "includeRouterLog": true }

// the same connection as one string (host = the target's RoMON id, romon.* = the agent)
{ "command": "/system/identity/print",
  "connectionString": "transport=Ssh;host=AA:BB:CC:DD:EE:FF;user=admin;password=target-pw;romon.host=192.168.88.1;romon.user=admin;romon.password=agent-pw" }

// a router behind a RoMON agent: host is its RoMON id, username/password its own
{ "host": "AA:BB:CC:DD:EE:FF", "username": "admin", "password": "target-pw",
  "command": "/system/identity/print", "transport": "Ssh",
  "romonAgentHost": "192.168.88.1", "romonAgentUsername": "admin", "romonAgentPassword": "agent-pw" }
```

**Through RoMON.** The connection logs in to the agent and continues with `/tool romon ssh` (`Telnet`, `Ssh`,
`MacTelnet`) or through the agent's WinBox relay (the four `Winbox*` transports); see the wiki's
*RoMON connection* page for what the routers need. A relay failure answers `ERROR (romon: <Reason>)` —
`TargetUnreachable`, `TargetRefusedLogin`, `RomonNotEnabledOnAgent`, … — and a relay that ends mid-command
`ERROR (romon: relay ended, commandMayHaveRun=…)`. `includeRouterLog` reads the target's log over a second
relayed session through the same agent, since an API connection cannot dial a RoMON id.

## The `mikrotik_cli_complete` tool

Enumerates what RouterOS would **Tab-complete** for a partial CLI command — the scriptable way to walk the
menu tree or resolve an object's writable fields from a live router.

| Parameter   | Type   | Description |
|-------------|--------|-------------|
| `connectionString` | string | The whole connection as one connection string (`TikConnectionSetup.FromConnectionString`), in place of the connection parameters below: `transport=Ssh;host=192.168.88.1;user=admin;password=secret`. Without `transport` the tool's default is used; an unknown key is refused, and so is a connection parameter given beside it |
| `host`      | string | Router IP or hostname |
| `username`  | string | Login user |
| `password`  | string | Login password (may be empty) |
| `input`     | string | Partial CLI line, **exactly as typed before Tab** — include the trailing space to list the next word. RouterOS 6 completes only the space form of a menu path (`/ip firewall filter add `) and answers nothing after the slash form; RouterOS 7 takes both |
| `transport` | string | CLI terminal transport (default `Telnet`): `Telnet`, `Ssh`, `WinboxCli`, `MacTelnet`, `WinboxCliMac`. `Api`/`Rest`/`WinboxNative*` are rejected |
| `port`      | int    | TCP/UDP port; `0` = transport default |
| `routerMac` | string | Router MAC — only `MacTelnet` / `WinboxCliMac` |
| `romonAgentHost` / `romonAgentUsername` / `romonAgentPassword` / `romonAgentPort` | | As for `mikrotik_call`: complete on a router behind a RoMON agent (`Telnet`, `Ssh`, `MacTelnet`) |

Returns `{ input, transport, tokens[], raw }`. After a **menu path** (`/interface `) `tokens` are child
menus + verbs; after **`add `/`set `** (`/interface/vlan add `) they are the **settable parameter names** —
the writable field set for that object. `tokens` is empty when the input completes to a single unique token.
Long names may be column-truncated by RouterOS — use `mikrotik_call` `… /print` with `=detail=` for full
names. Supported on all CLI terminal transports (Telnet, Ssh, WinboxCli, MacTelnet, WinboxCliMac).

```jsonc
// settable parameters of /interface/vlan (the entity's writable fields)
{ "host": "192.168.88.1", "username": "admin", "password": "",
  "input": "/interface/vlan add " }

// child menus + verbs under /ip
{ "host": "192.168.88.1", "username": "admin", "password": "", "input": "/ip " }
```

## The `mikrotik_discover` tool

Finds MikroTik routers on the local network segment by listening for the **MNDP** broadcast (UDP 5678)
that every RouterOS device sends. Takes **no host and no credentials** — this is the tool for when you do
not yet know the router's address, when a rebuilt VM may have changed its IP/MAC/identity, or when several
MikroTiks share the segment and picking the wrong one would be a coin flip.

| Parameter            | Type | Description |
|----------------------|------|-------------|
| `timeoutSeconds`     | int  | How long to listen; default `6`, clamped to 1–60. 5–8 is plenty — devices re-broadcast every few seconds |
| `stopWhenFirstFound` | bool | Return on the first answer. Faster, but you get whichever device broadcast first — do **not** use it when choosing between routers |

Returns `{ serverBuild, timeoutSeconds, count, routers[] }`, each router carrying `identity`, `ipv4`, `ipv6`, `mac`,
`version`, `platform`, `boardName`, `uptime`, `softwareId` (the RouterOS software id, which licensing names the
device by) and `interfaceName` (the router's interface the announcement left by). The `mac` is what the
MAC-layer transports (`MacTelnet`, `WinboxCliMac`, `WinboxNativeMac`) need.

> **Zero rows is ambiguous, and usually not an empty segment.** The common cause is the *host* firewall
> dropping the inbound UDP 5678 broadcast — it fails silently and looks identical to "no routers here".
> A router on a different subnet is invisible too: MNDP does not cross a router.

```jsonc
{ "timeoutSeconds": 6 }
```

## The `mikrotik_romon_discover` tool

Scans one router's **RoMON** overlay — the layer-2 overlay MikroTik devices build between themselves — and
returns the neighbours it can reach, each with the RoMON id that addresses it. That id is what
`mikrotik_call` takes as `host` when `romonAgentHost` names this router, so this is the tool that turns a
reachable router into a way in to the ones behind it: a router with **no IP address**, or one on a segment
this machine cannot route to. (`mikrotik_discover` is the other half of the picture — MNDP, this machine's
own segment, no credentials.)

| Parameter         | Type | Description |
|-------------------|------|-------------|
| `connectionString` | str  | The whole connection as one connection string (`TikConnectionSetup.FromConnectionString`), in place of the connection parameters below: `transport=Ssh;host=192.168.88.1;user=admin;password=secret`. Without `transport` the tool's default is used; an unknown key is refused, and so is a connection parameter given beside it |
| `host`            | str  | The router to scan **from** — the one that would relay. Its MAC on the MAC-layer transports |
| `username` / `password` | str | Credentials on that router |
| `transport`       | str  | Default `Api`; any tik4net transport |
| `durationSeconds` | int  | How long to scan; default `3`, clamped to 2–30. Below 2 the CLI transports report nothing |
| `port`            | int  | `0` = transport default |
| `routerMac`       | str  | MAC-layer transports only |

Returns `{ serverBuild, host, transport, durationSeconds, romonEnabled, currentId, count, neighbours[] }`.
`currentId` is *this* router's own RoMON id; each neighbour carries `address` (its RoMON id), `identity`,
`version`, `board`, `hops`, `cost`, `path`, `l2mtu` and `uptime`.

> **RoMON is off by default, on both ends.** An empty list with `romonEnabled=false` is the usual reason;
> a neighbour that has not enabled it does not answer either (`/tool/romon/set enabled=yes`). This is a live
> scan, not a stored table — a router that is down is simply absent.

```jsonc
{ "host": "192.168.88.1", "username": "admin", "password": "", "durationSeconds": 3 }
```

## Documentation

Full docs, the per-transport RAW trace format, and prerequisites for each transport are on the
**[MCP server wiki page](https://github.com/danikf/tik4net/wiki/MCP-server)**.

Licensed under the same terms as tik4net (see LICENSE).
