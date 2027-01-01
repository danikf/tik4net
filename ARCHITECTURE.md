# tik4net architecture

A map of the codebase for contributors. For *usage* documentation see the [wiki](https://github.com/danikf/tik4net/wiki); for agent-facing working rules see [AGENTS.md](AGENTS.md).

## Layer cake

```
tik4net.objects  — O/R mapper: [TikEntity]/[TikProperty] → metadata cache → CRUD extensions,
                   change tracking, list merge
        │
ITikConnection / ITikCommand  — transport-neutral contract + capability model
        │
   ┌────┴───────────────────────────────────────────────────────────────────┐
   │ TikConnectionBase           — open state, timeouts, encoding, row trace │
   │ ├─ ApiConnection            — binary sentence protocol (the reference)  │
   │ └─ TikCommandConnectionBase — shared base for all command transports    │
   │     ├─ CliConnectionBase    — Telnet, MAC-Telnet, WinBox CLI ×2, SSH    │
   │     ├─ RestConnection       — RouterOS 7.1+ REST/JSON                   │
   │     └─ WinboxNativeConnection — structured M2 (+ MAC variant)           │
   └─────────────────────────────────────────────────────────────────────────┘
   Support: Mndp (discovery), Crypto (EC-SRP5, WinBox stream cipher),
            TikPath, TikQueryStack, PollingMonitorEngine, capability flags
```

## Packages

| Package | Project | TFM | Notes |
|---|---|---|---|
| `tik4net` | `tik4net/` + `tik4net.objects/`, packed by `tik4net.package/` | `netstandard2.0;net10.0` | Core **and** O/R mapper — two assemblies, one package, plus the compile-time analyzers of `tik4net.analyzers/` in `analyzers/dotnet/cs/`. Runtime dep on the `netstandard2.0` leg only: `System.Text.Json` (net10.0 has it in the shared framework, so that leg has no dependencies at all) |
| `tik4net.ssh` | `tik4net.ssh/` | `netstandard2.0;net10.0` | Satellite — isolates the `Renci.SshNet` dependency |
| `tik4net.testing` | `tik4net.testing/` | `netstandard2.0;net10.0` | `TikFakeConnection` for router-free consumer tests; `TikEntityTransportCheck`, the one live-router class, for an entity author |
| `tik4net.mcp` | `Tools/tik4net.mcp/` | .NET tool | Dev/debug MCP helper, not a user-facing library |

`tik4net/` and `tik4net.objects/` are both `IsPackable=false` — they build assemblies, but the
`tik4net` package itself is produced by `tik4net.package/`, a project that compiles nothing and
only collects the two DLLs (plus their XML docs) into `lib/<tfm>/` for each target framework, and the
analyzer DLL into `analyzers/dotnet/cs/`. It
exists because `tik4net.objects` references `tik4net`, so `tik4net` cannot reference it back to pack it.

`netstandard2.0` is not being phased out — Unity/Xamarin/.NET Framework reach is a stated goal (see the
README) — so multi-targeting only *adds* the `net10.0` leg. The `net10.0` build is also where the
`net10.0`-only async streaming API lives (`ITikStreamingCommand`, `IAsyncEnumerable<ITikReSentence>`) — see
the `tik4net` core section below.

Consequently `tik4net.ssh` and `tik4net.testing` reference their compile-time projects with
`PrivateAssets="all"` and additionally reference `tik4net.package`, which is what puts the real
`tik4net` dependency into their `.nuspec`. Without that split they would declare a dependency on
a package ID that does not exist on nuget.org.

That dependency is **exact** (`[5.0.0]`, not the lower bound NuGet writes for a project reference): both satellites are
friend assemblies that compile against tik4net's internals, which carry no compatibility promise between builds, so a
later core would fail them at run time rather than at install. They opt in with `PinProjectReferenceVersions`, whose
target in `Directory.Build.props` rewrites the version the pack targets collected, and the pack job in `build.yml`
checks the `.nuspec`.

Non-shipping: `samples/tik4net.samples` (the demo app — `console`/`torch`/`crud` subcommands, net10.0),
`tik4net.examples` (compile-check for the wiki snippets, net48) and `tik4net.benchmarks` (BenchmarkDotNet,
net10.0). All SDK-style.

## Layer 1 — `tik4net` core

**The project root is the public contract.** Every file in `tik4net/` itself holds a public type in the `tik4net`
namespace: the connection interfaces and facets, the setup, the exceptions, the value types. Internal types live in
folders and take the folder's namespace — `Connection/` (`tik4net.Connection`: the transport base, the command model,
the connection string, timeouts, trap classification), `Helpers/` (`tik4net.Helpers`: `Guard`, `LinqEx`),
`WireTextFormats/` (`tik4net.WireTextFormats`: the router's text spelling of each wire type — bools, durations, hex,
MACs, ranges, special words — as the API, REST and the CLI write it, against WinBox native's binary M2 encoding), and
one folder per transport. A public type in a folder keeps the `tik4net` namespace (`Connection/TikRawCommandExtensions.cs`),
so moving a file never changes a public name.

**Every transport class is internal** — `ApiConnection`, `CliConnectionBase` and the transports derived from it, `RestConnection`,
the WinBox native pair, and `SshConnection` in `tik4net.ssh`. A caller holds the typed interface the setup returns, so
what a caller needs to read about a transport (its thread safety, `UseGuiNames`, `CatalogHandlerCount`) is documented
on that interface, not on the class. A per-type fact without a connection is `TikConnectionTypeExtensions`
(`DefaultPort()`). The two public classes in the hierarchy, `TikConnectionBase` and `TikCommandConnectionBase`, are the
extension point for a transport of your own; `TransportVisibilityTests` fails if a concrete transport becomes public.

### The contract

`ITikConnection` (`tik4net/ITikConnection.cs`) covers lifecycle (`Open`/`OpenAsync` ×4, `Close`,
`Dispose`), configuration (`Encoding`, timeouts), diagnostic events, and command factories — what
every transport has. What a transport can reasonably lack goes on a facet interface, and there are
**two kinds of facet**, which is what decides whether a capability flag comes with it:

- **A feature some transports cannot perform** gets a facet **and** a flag. The flag exists because a
  caller holding a connection chosen at run time has to be able to ask before casting. There are three,
  listed under *The three feature facets* below.

- **A setting that is meaningless elsewhere** gets a facet and **no flag** — `ITikTlsConnection`,
  `ITikMacLayerConnection`, `ITikCancellationModeConnection`. There is no operation to attempt and so
  nothing to ask about: either the connection has somewhere to put the value or it does not, and that
  is answered by whether the cast succeeds.

The inverse also holds and is not an oversight: `Crud`, `Listen`, `Streaming`, `AsyncCommands` and
`CancelInFlight` are flags with **no** facet, because their members are on `ITikConnection` /
`ITikCommand` for everyone and a transport that cannot honour one fails at run time with
`TikConnectionCapabilityNotSupportedException`. A facet moves a failure to compile time; a flag
describes one that cannot be moved there.

The three feature facets:

- `ITikRawSentenceConnection` (`tik4net/ITikRawSentenceConnection.cs`) — `CallCommandSync`, both
  overloads (`RawCommand`). The contract is a command **in the connection's own language**, sent
  unchanged: API sentence words on the binary API, RouterOS CLI text on the five CLI transports. It is the
  low-level half of what `CreateRawCommand` offers at the `ITikCommand` level, and `CreateRawCommand` is an
  extension on this facet (`TikRawCommandExtensions`), so both levels compile on the same types — a transport
  either has a writable command language or has neither level. Like `CallCommandSync`, it trusts the facet and
  checks no flag. `Api`/`ApiSsl` and the CLI family
  do; REST and WinBox native have a request shape rather than a language, so `TikCommandConnectionBase`
  deliberately does not implement the interface and `CliConnectionBase` does. Both levels raise a trap when
  the router reports an error, rather than handing the error text back as a value.
- `ITikSafeModeConnection` (`tik4net/ITikSafeModeConnection.cs`) — `SafeModeTake`/`Release`/`Unroll`/`Get`
  (`SafeMode`). ApiConnection, `CliConnectionBase` (so all five CLI transports incl. SSH) and
  WinboxNativeConnection implement it; RestConnection does not.
- `ITikTaggedConnection` (`tik4net/ITikTaggedConnection.cs`) — `SendTagWithSyncCommand` (`Tagging`).
  Binary API only; the other transports have no meaningful implementation of it.

`ITikCliCompletion` (`tik4net/Cli/ITikCliCompletion.cs`) — `CompleteCli`/`CompleteCliRaw` — is a feature
facet too, since completion is an operation, but it deliberately has no flag of its own. It is part of
`ITikCliConnection`, so "can this connection complete?" is the same question as "is this a terminal
connection?", and the cast to `ITikCliConnection` (or to `ITikCliCompletion`) already answers it. A flag
would be a second name for the transport family, not a capability.

`CallCommandAsync` (both overloads, each taking a `CancellationToken`) sits beside `CallCommandSync` on
`ITikRawSentenceConnection`: the low level is where the long commands live (`/export`, a script), so it is
awaitable like the levels above it. On the CLI
family the async form is the implementation and the synchronous one blocks on it, so there is one code path
rather than two that can drift. `ITikCommand.ExecuteWithCallbackAsync` is the monitor: a row callback, a
`CancellationToken` that stops the run, and a `Task` that ends with it — see its own docs.

**There are no convenience shims on `ITikConnection`.** An extension that kept `connection.CallCommandSync(...)`
or `connection.SafeModeTake()` compiling on any connection, by casting and throwing when the transport lacks the
interface, would trade a compile error for a runtime one, on a call that cannot work on most transports.
`TypedConnectionTests` fails if anything of that shape appears: it checks the facet calls' names, and reads the IL
of every public extension on `ITikConnection` for a call to `Require`. The one allowed is `DescribeMenu`, whose
facet is internal and whose answer depends on the router's version.

Reach a facet one of two ways, depending on whether the transport is known when the code is written:

- **Known** — use the transport's own factory, which returns a type that already has it:
  `setup.CreateApiConnection()` gives an `ITikApiConnection`, so `CallCommandSync`, `SafeModeTake` and
  `SendTagWithSyncCommand` are members. See below.
- **Chosen at runtime** — `Create(TikConnectionType)` returns `ITikConnection`; pattern-match for what you
  need (`if (conn is ITikSafeModeConnection safe)`). The integration suite does this, because its transport
  comes from a runsettings file; `TestBase` wraps it once in `RawConnection` / `SafeModeConnection`, which
  report Inconclusive rather than throwing.

### Typed connections

Each transport has a composite interface listing exactly its facets (`tik4net/ITikTypedConnections.cs`),
and the per-transport factories return it:

| Interface | Transports | Adds to `ITikConnection` |
|---|---|---|
| `ITikApiConnection` | `Api`, `ApiSsl` | raw sentences, Safe Mode, tagging, TLS |
| `ITikRestConnection` | `Rest`, `RestSsl` | TLS only |
| `ITikCliConnection` | `Telnet`, `Ssh`, `WinboxCli` | raw sentences, Safe Mode, cancellation mode, Tab-completion |
| `ITikMacCliConnection` | `MacTelnet`, `WinboxCliMac` | the above plus the router MAC |
| `ITikWinboxNativeConnection` | `WinboxNative` | Safe Mode |
| `ITikWinboxNativeMacConnection` | `WinboxNativeMac` | the above plus the router MAC |

`ITikRestConnection` being the thinnest is the information, not an omission: REST is stateless so there is
no session to bind Safe Mode to, and it has a request shape rather than a command language so neither raw
level exists. Those members are **absent**, so the mistake is a compile error.

**The type and `Supports()` both say what the transport implements, not what this router allows.** The
second question does not go away — Safe Mode over the API needs RouterOS 7.18+, REST needs 7.1+ — and the
call answers it, with an exception. `TypedConnectionTests` pins that the facets and the flags agree wherever the flag is a
property of the transport alone.

`ITikCommand` is ADO.NET-shaped: `ExecuteNonQuery`, `ExecuteScalar`, `ExecuteSingleRow`,
`ExecuteList`, `ExecuteListWithDuration`, `ExecuteListUntilDone`, `ExecuteWithCallbackAsync`. Every public member of
`ITikCommand` and `ITikCommandAsync` lives once, on `TikCommandBase`, as a non-virtual forward to one `private protected`
`*Internal` (or `*InternalAsync`) method the command classes implement; no public member calls another. Parameters are `ITikCommandParameter`
with a `TikCommandParameterFormat` of `Filter` (`?name=value`) or `NameValue` (`=name=value`).

`ExecuteWithCallbackAsync` ends every run through one class, `TikCallbackRun`, on every transport (`ApiCommand`,
`TikGenericCommand`, `TikFakeCommand`): each command starts the run on its engine and hands back how to stop it; the
task completes (own end, caller's `Close()`), is cancelled (the token), or faults (classified trap, `TikCommandFatalException`
for a lost connection, the row callback's own exception), and only once the command no longer runs. **Caller code never
throws into a transport**: a row callback's exception is caught on the transport's thread and the run is stopped there;
a token's stop is sent on the thread pool, so `Cancel()` is safe from any thread, the callback included.

On `net10.0`, `ITikStreamingCommand` (`tik4net/ITikStreamingCommand.cs`) adds
`ExecuteListWithDurationAsync`/`ExecuteListUntilDoneAsync` returning `IAsyncEnumerable<ITikReSentence>` —
rows reach the caller as the router sends them, rather than in a list handed over once the read ends.
Reached from a plain `ITikCommand` via `TikCommandStreamingExtensions`, which checks `Streaming` first —
except `ExecuteListUntilDoneAsync`, which off a streaming transport needs only `AsyncCommands` and yields the awaited
`ExecuteListAsync` list (the synchronous `ExecuteListUntilDone` there is the print, its timeout a deadline on the async
path).
Implemented by `ApiCommand` only, the same transport that implements the synchronous
`ExecuteListWithDuration`/`ExecuteListUntilDone`. It is compiled only under `NET8_0_OR_GREATER` — on
`netstandard2.0`, `IAsyncEnumerable<T>` would mean every consumer taking a dependency on
`Microsoft.Bcl.AsyncInterfaces`, including the ones who never call it.

Response sentences: `ITikReSentence` (`!re`), `ITikDoneSentence` (`!done`),
`ITikTrapSentence` (`!trap`). A `!fatal` has no interface: it ends the session and surfaces as
`TikCommandFatalException`. On the binary API a `!fatal` is connection-wide whatever tag it carries — the
router sends it untagged when it ends the session itself (the answer to `/quit`) — so it ends every
command in flight with the router's reason; the EOF that follows does not replace it.

### Capabilities — the key cross-transport pattern

Transports differ in what they can physically do, so features are gated by
`TikConnectionCapability` flags (`tik4net/TikConnectionCapability.cs`):

`Crud`, `Listen`, `Streaming`, `Tagging`, `SafeMode`, `RawCommand`, `AsyncCommands`,
`CancelInFlight`, and three that describe how a transport handles fields rather than what it can run:

- `FieldLabels` — the transport resolves entity fields through their WinBox labels, which the O/R mapper hands
  over in the command's transport hints (WinBox native only).
- `MenuSchema` — the transport can describe a menu from the router's own grammar (`DescribeMenu`):
  `/console/inspect` on the API, REST and the CLI family, Tab completion on the CLI family on RouterOS 6, the
  `.jg` catalog on WinBox native.
- `StructuredWrites` — the transport writes every part of a field's value in one structured write rather than as
  the router's text `set`, which matters where a text `set` is not exact (`tcp-flags`).

The per-transport matrix — which transport declares which flag, and what the emulated and
protocol-native variants of a flag mean — is in [README.md](README.md#connection-types). Read it there
rather than restating it; it is the one place kept in sync with the enum.

A connection declares its set via `ITikConnectionCapabilities.Capabilities`. Consumers check
`connection.Supports(cap)`; feature entry points call `connection.Require(cap, "feature")`, which
throws `TikConnectionCapabilityNotSupportedException`.

**Fail-closed:** a connection that does not implement `ITikConnectionCapabilities` supports
*nothing*. When adding a transport or a feature, declare the flag explicitly — never assume.

### Transports

`TikConnectionType` (`tik4net/TikConnectionType.cs`) — 11 values, one per transport:

| Type | Transport | Folder | Notes |
|---|---|---|---|
| `Api` / `ApiSsl` | TCP 8728 / 8729, binary sentences | `Api/` | Reference impl; legacy + v6.43 challenge-response login; the only transport with `Streaming` and `Tagging` |
| `Rest` / `RestSsl` | HTTP 80 / HTTPS 443, JSON | `Rest/` | RouterOS 7.1+. `Crud` only — stateless, so no Safe Mode |
| `Telnet` | TCP 23, PTY CLI | `Telnet/`, `Cli/` | `print as-value` driven |
| `Ssh` | TCP 22, PTY CLI | `tik4net.ssh/` | Satellite package; the registry loads it by name (`Tik4NetSsh.Register()`) the first time `Ssh` is asked for |
| `MacTelnet` | UDP 20561, MAC layer | `MacTelnet/` | EC-SRP5 auth; router MAC found via MNDP unless preset. Like both MAC siblings, reaches a router that has **no IP address** — address the setup with `TikRouterAddress.FromMac(...)` |
| `WinboxCli` / `WinboxCliMac` | TCP 8291 / UDP 20561 | `WinboxCli/`, `WinboxCliMac/` | Encrypted WinBox channel driving the `mepty` terminal |
| `WinboxNative` / `WinboxNativeMac` | TCP 8291 / UDP 20561 | `WinboxNative/`, `WinboxNativeMac/` | Structured M2 `getall`/`get-one`/`set`/`add`/`remove`/`move`; numeric field keys mapped to API names via a version-matched `.jg` catalog |

### WinBox native — how a name becomes a number

The M2 protocol addresses everything numerically: a window is a handler pair like `[20,0]`, a field
is a key like `0xFF0001`. Those numbers are **version-specific** and appear nowhere in the RouterOS
API or in the GUI. What a user *can* see is text — the WinBox menu breadcrumb and the field captions
in the window — so the mapper's whole job is to bridge stable text to volatile numbers, and every
extension point it offers is written in that text.

```mermaid
flowchart TB
    subgraph what["What you can see"]
        gui["<b>WinBox GUI</b><br/>menu: PPP ▸ Secrets<br/>window: PPP Secret<br/>caption: MAC Address"]
        api["<b>RouterOS API / CLI</b><br/>path: /ppp/secret<br/>field: mac-address"]
    end
    subgraph wire["What the wire needs"]
        m2["<b>WinBox M2</b><br/>handler: [20,12]<br/>key: 0xFF0001"]
    end

    api -->|"label normalizer<br/>lower-case, spaces→'-', drop '.'"| gui
    gui -->|"router's version-matched .jg catalog<br/>(menu tree → handler/key)"| m2

    api -.->|"PathAlias / UseGuiNames<br/>(text, survives upgrades)"| gui
    api -.->|"PathOverride / FieldOverride<br/>(numbers, re-verify per version)"| m2
```

Resolution order, highest first (`WinboxHandlerMap` for paths, `WinboxFieldResolver` for fields):

1. **session numeric override** — `PathOverride` / `FieldOverride`; taken at face value, bypasses
   subtype filtering;
2. **direct `.jg` hit** — the menu label already equals the API leaf (`/ip/firewall/connection`);
3. **session text alias** — `PathAlias("/ppp/secret", "/ppp/secrets/ppp-secret")`, resolved against
   the live `.jg` map;
4. **shipped text alias** — the irregular leaves the library knows about (`/ip/dns/static` →
   `/ip/dns/dns-static-entry`, the whole bridge family, …);
5. **GUI-name retry** — only when `UseGuiNames = true`: the name is pushed through the label
   normalizer and steps 1–4 are retried, so `"MAC Address"`, `"Dst. Address"` and `/IP/Firewall_Filter`
   resolve. Off by default; a name that resolves verbatim is never re-normalized.

`WinboxFieldResolver` is the only place a field name is resolved. `WinboxDecodePlan` is the one recipe a row is decoded
by (key to name, key to field, what the path leaves out), and `WinboxReferenceTables` is the one service for a
reference's name to its id and back.

The split is deliberate: **only text is ever shipped or pinned by the user; every number is read live
from the router.** Prefer `PathAlias` over `PathOverride` for that reason. Decoded output always comes
back in canonical API names regardless of how the request was addressed.

So **an open needs the catalog** (`WinboxJgCatalog.EnsureUsable`). The seed table still maps most paths, but which
windows are singletons, which fields are counters and how a monitor streams come from the catalog alone, and without it
they read wrong values rather than fail. A catalog that cannot be had — no plugin list and none remembered, nothing that
parses, or a channel that stopped answering mid-fetch — fails the open (`WinboxCatalogUnavailableException` inside
`TikConnectionLoginException`), after `TikOpenRetry.IsTransientNativeOpenFailure` has tried a new session. A plugin
that arrives and does not parse is only left out: that is deterministic, and costs that plugin's windows alone.

The shipped alias table is an explicit list rather than a rule, and deliberately so: tried against the
live 7.23.2 catalog, a leaf-matching normalizer resolved `/routing/rule` to the routing *filter* rule
window (both labels end in "rule") — a wrong table, confidently, where the table answers "no mapping".
Coverage is therefore verified against the binary API instead of reasoned about:
`TransportPathMapAuditTest` (integration, `[Ignore]`d) reads every O/R-mapper entity path over both
transports and compares row counts and field vocabularies.

Two structures inside the catalog decide whether a path is reachable at all, and both are per-WINDOW,
not per-handler (`Docs/jg-catalog-format.md` has the `.jg` shapes):

- **interface subtypes** (`/interface/eoip`, `/interface/l2tp-client`, `/interface/wireless`, …) are the
  generic interface table `[20,0]` filtered on a numeric `type`, declared through an `inherit` chain that
  can be several levels deep. Each subtype window also carries its OWN field keys — 'Remote Address' is a
  different key on EoIP, GRE and IPIP — so `WinboxFieldResolver` overlays the window's field map on the
  handler's;
- **singleton vs list** is a property of the window (`type:'item'` vs `'map'`), and one handler hosts both
  (`[28,0]` = UPnP settings *and* the UPnP interface list), so asking the handler returns one record where
  the router has many.

### `TikConnectionBase` and `TikCommandConnectionBase`

`TikConnectionBase` (`tik4net/Connection/`) is what every transport, the binary API included, shares: the open
flag (volatile — the API's reader thread clears it), the timeouts, encoding, `OnReadRow`/`OnWriteRow` with
`FireReadRow`/`FireWriteRow`, the safe-mode flag, the per-open menu-schema cache, `EnsureOpened`, the lifecycle (`Open`,
`OpenAsync`, `Close` and `Dispose`, each a forward to the protected `OpenInternal`, `OpenInternalAsync`, `CloseInternal`
and `DisposeInternal` a transport overrides), and the seven public command-factory overloads, each a forward to the one
primitive a transport supplies
(`CreateCommandInternal`; the parameter is the same `TikCommandParameter` everywhere, and `TikCommandParameter.FromPairs`
is the one name/value pairing of `CreateCommandAndParameters` and `AddParameterAndValues`). It knows nothing about how a
command travels, and its constructor is `private protected`, so it is derived only here and in tik4net's friends:
`ApiConnection` (its own tagged sentence protocol and `ApiCommand`), `TikCommandConnectionBase`, and
`tik4net.testing`'s `TikFakeConnection`, which overrides only what is fake: the script, `Capabilities` (the binary
API's by default, read from the API transport; another transport's with `WithCapabilitiesOf`, or set by
`WithCapabilities`), `OpenInternal` and `CloseInternal`. It implements every typed interface so it can be given to any method,
and each member behind a capability flag (Safe Mode, the raw calls) refuses when the set lacks it.

Every non-API transport derives from `TikCommandConnectionBase`. It supplies the factory primitives with
`TikGenericCommand` and factors real work down to three `protected abstract` hooks:

- `RunPrint(TikCommandDescriptor)` → `IList<TikRecordSentence>`
- `RunAdd(...)` → new `.id`
- `RunNonQuery(...)`

plus five optional `protected virtual` ones — `RunRawText` and the four `Run*Async` siblings — whose
defaults throw rather than wrapping the synchronous hook in a `Task.Run` façade, so a transport that
cannot genuinely await its I/O declines `AsyncCommands` instead of pretending to have it.

**This is a real extension point.** A transport can be written outside the assembly: implement the three
hooks, declare `Capabilities`, create it with `new` and configure it with `TikConnectionSetup.ApplyTo`. The
wiki's *Writing your own transport* page walks through one. `TikCommandDescriptor` and `TikRecordSentence`
are public because they are the hooks' whole vocabulary, and `TransportExtensionPointTests` pins all of
that accessibility, since the failure mode of losing it is a confusing compiler error for whoever tries
next. `TikCommandConnectionBase` is the extension point; `CliConnectionBase` is not one — its constructor and
subclass members are `private protected`, so it is derived only inside tik4net and its friend assemblies. A CLI
leaf builds, per open attempt, a `CliTerminalOpen`: a fresh `ICliTerminal` (one of the four terminal clients, or
the MAC-layer leaves' `ReconnectingCliTerminal` around one, which rebuilds a dropped session) and the login that
makes it usable, and opens through `OpenTerminal`, which keeps the terminal until `Close`.

`ConnectionFactory.RegisterConnectionFactory` is **not** how a new transport plugs in, though it reads that
way. It is keyed by `TikConnectionType`, a closed enum whose every value but `Ssh` is built into
`TikConnectionRegistry` — so the one slot a registration can fill is `Ssh`, which is exactly what
`tik4net.ssh` does, and registering a built-in or undeclared value throws `ArgumentException`. Both
`Create` and `Register` read the same built-in list, so the refusal cannot drift from what `Create` answers. When the
`Ssh` slot is empty, `Create` loads `tik4net.Ssh.Tik4NetSsh, tik4net.ssh` once by `Type.GetType` (a constant name the
trimmer sees) and calls its `Register`; without the package the refusal is `InvalidOperationException` naming it. That satellite is a friend
assembly for *other* reasons (it reuses the internal CLI/PTY helpers), not because the hooks require it.

The registry is the factory; `TikTransportInfo` is the facts. It holds one row per `TikConnectionType` (SSH
included, without `tik4net.ssh`): the display name, the default port, whether the transport is MAC-layer and
whether it relays RoMON. Each built-in connection is constructed with its `ConnectionType` (internal; `null` for a
transport written outside), and its name in messages and its RoMON agent type are read from its row.
`TikTransportInfoTests` holds the registry and the table to the same answers.

`TikGenericCommand` cannot call a `protected` member from another class, so the base carries one internal
`InvokeRun*` shim per hook — a forwarding call and nothing else. Adding a hook means adding its shim.

`ApiCommand`, `TikGenericCommand` and `tik4net.testing`'s `TikFakeCommand` derive from `TikCommandBase`, public so that
the fake can, with a `private protected` constructor so that nothing outside tik4net and its friends can. It holds what
a command is (connection, command text, parameters, default format), the one-run-at-a-time guard, the parameter
builders and the argument checks of the public members. They
decide an answer by the same rules (`TikCommandResult`: the read verbs, an empty scalar, the single row) and resolve
an unformatted parameter by the same function (`TikParameterFormat.Resolve`); what each sends is its own.

**A command's parameter list holds only words for the router.** What tells one of tik4net's own transports *how* to
read or write an entity travels beside it, typed, from the mapper to the transport and nowhere else:
`TikTransportHints` (`Connection/`, internal) — the CLI's stats merge (`MergeStats`), its `:serialize` read and the
free-text fields re-read before 7.13 (`SerializeRead`, `FreeTextFields`), the flag fields asked for by name before 7.20
(`FlagFields`), `show-sensitive` (`ShowSensitive`), and WinBox native's labels, normalised to catalog names, with the
menu-schema cache key built from them (`WinboxLabels`, `WinboxLabelsKey`).

```
mapper   TikEntityMetadata: ReadHints (everything — loads) and LabelHints (labels only — add, set, unset,
         listen, DescribeMenu), built once per entity type; command-level loads (command.LoadList<T>()) set
         ReadHints too, unconditionally
           │  ((ITikTransportHintsCommand)command).Hints = …   — TikGenericCommand and TikFakeCommand implement it;
           │                                                     ApiCommand does not, and the API needs none
command  TikGenericCommand: every structured descriptor it builds carries them; a raw one carries None
           │
base     descriptor.Hints (internal) → CheckFilters, the menu schema (labels)
           │
hooks    REST: parameters only · CLI: CliPrintDriver / CliFlagSupplier read d.Hints, CliCommandBuilder gets
         show-sensitive as an argument · WinBox native: d.Hints.WinboxLabels → WinboxFieldResolver, the writer
         · a transport written outside tik4net: parameters only — Hints is internal and never in its view
```

A descriptor derived from another one (a retry without `detail`, the listen's poll, a `.proplist` read, a native
canonical path) is built with `descriptor.With(...)`, which keeps the hints; the internal constructor takes them with
no default, and a descriptor with no parent names `TikTransportHints.None`. A dropped hint fails silently — counters,
secrets or flags read absent — so `TransportHintsTests` covers every derivation path, and its source scan
(`EveryDescriptorBuiltWithoutAParent_SaysSo`) fails when shipping code calls the hint-less public constructor.
`TransportExtensionPointTests` holds that an outside transport is handed the command's words and nothing else. The
four 4.0 marker constants on `TikSpecialProperties` (`CliStats`, `CliFlags`, `CliJson`, `CliSensitive`) are
`[Obsolete(error: true)]`; nothing reads a parameter of those names.

The entity options that feed the hints fail silently when left out, so they are checked rather than reasoned
about: `TikEntityTransportCheck` (`tik4net.testing`) reads an entity over several live connections and names the
option a transport needs, and `EntityTransportCheckTest` runs it over every built-in entity against the binary API
(REST, Telnet, SSH, WinBox CLI, WinBox native; the MAC variants share their siblings' code). It measures its CLI
suggestion by re-reading with one hint switched on (`TikTransportHints.WithMergeStats` / `WithShowSensitive`, through
the internal `TikConnectionExtensions.LoadSentencesWithHints`), which is why `tik4net.testing` is a friend of
`tik4net.objects` as well as of core.

The one thing deliberately **not** offered here is `ITikRawSentenceConnection`: see the contract section
above for why a transport-neutral base cannot have a connection-specific format.

Supporting pieces in `Connection/`: `TikPath` (path normalization), `TikQueryStack` (filter →
transport query translation), `PollingMonitorEngine` + `TikMonitorHandle` (poll+diff emulation of
`Listen` where it isn't native), `TikRawCommandExtensions` (`CreateRawCommand` on `ITikRawSentenceConnection`),
`TikCommandModel` (normalized command/params representation).

CLI specifics live in `Cli/`: `CliCommandBuilder`, `CliVerbs` (what a verb is: which address a row, what shape a read
of each takes), `CliOutputParser`, `CliTorchParser`, `CliTableParser`, `CliDsvParser`, `CliJsonParser`, `CliErrorParser`,
`CliMonitorVerbs`, `CliSafeModeParser`, `CliStreamDecoder` (a terminal's bytes decoded as one stream, so a character split across two received chunks reads whole — every CLI carrier uses it), `VtStripper`/`Vt100State` (terminal emulation), `RouterOsCliLogin` (its RoMON relay
in `RouterOsCliLogin.Romon.cs`), `CliLoginScreen` (the one rule for the screen a login lands on), `ITikCliCompletion`.

Under the base, every console is one `ICliTerminal`, a `CliConsole` — the command prologue, the interrupt latch, the
command read, the quiet read and the drain, written once — over a carrier (`ICliConsoleCarrier`) that the console polls:
`CliPtySession` on an `ICliByteStream` for Telnet and SSH (the socket, the shell channel), `MacTelnetUdpClient` (its pump,
the datagram rules) for MAC-Telnet, `WinboxCliClient` (the mepty pull, the byte acknowledgement, the frame budget) for
both WinBox CLI transports. What differs between carriers is below the poll; the Safe Mode quit wait stays each carrier's
(`CliSafeModeQuitWait` over its own poll). The two MAC-layer leaves wrap their console in `ReconnectingCliTerminal`. Every
console ends a command's read by one rule,
`CliPromptSettle`: the command's echo seen, a completion prompt last, then either a counted read's own count line or
the settle window with the prompt still last. A cancelled read under `Cooperative` gets Ctrl-C from its read loop, which
owns the writes (`ICliTerminal.RequestInterrupt`), and then ends on the prompt alone. A write never does.

`CliConnectionBase` keeps the driver (the terminal, the guarded execute path, Safe Mode), the CRUD dispatch and
the write path. Each other concern is an internal collaborator in `Cli/` that reaches the connection through
`ICliCommandHost`, which the connection implements explicitly, so none of it shows on the connection. The host
carries only what the connection owns (the terminal and its lock, running a command, the row events, the settings,
the knowledge); the collaborators reach each other directly and are built in one direction — knowledge, the paged
reader, the flag supplier and the monitor driver, then the print driver — so none calls back into another through
the host. The reads that carry their own length are counted in one `CliCountedReads`, which the MAC-layer loss
heuristic consults:

- `CliRouterKnowledge` — what the connection has learnt about its router (`RouterFeatureSet`, `RouterMenuFacts`)
  and the per-build `CliSchemaStore` that keeps it across connections, and the DSV probe; replaced on every open.
- `CliCompletion` — Tab completion and the help key (`ITikCliCompletion`, which the connection forwards to it),
  with the settle window it learns from the link.
- `CliFlagSupplier` — the flag fields on RouterOS before 7.20, whose `print as-value` leaves them out: a second
  print by name where `proplist=` exists, the id list of each flag (`find`) on RouterOS 6.
- `CliPrintDriver` — what a read method runs: the verb's shape (`CliVerbs.ReadShapeOf`), a table read with `detail` and
  its stats and flags, `get`, the argument reads.
- `CliPagedReader` — the counted and windowed print reads: a window of rows at a time where the read may be
  windowed, else one counted command, each answer held to the router's own count, a short window halved; its `RunPrintQueryAsync` picks.
- `CliComparisonFilter` — `?<name=` and `?>name=`: the console orders no text, so it is asked for every row that may match
  and this keeps the ones that do.
- `CliMonitorDriver` — the monitor loops: a snapshot polled on a timer, a self-terminating monitor streamed once,
  torch frame by frame, and the monitor snapshot a one-shot read takes too. The connection stays `PollingMonitorEngine`'s host for the table shapes.

`WinboxNativeConnection` keeps the session (open, the idle-drop reopen, the command gate), the read dispatch and the
menu schema. Its collaborators in `WinboxNative/` reach it through `IWinboxNativeHost`, implemented explicitly the
same way:

- `WinboxNativeMonitor` — the monitors: streaming windows started, polled and cancelled over M2, the synchronous
  read of a monitor window, the snapshot monitors read from the parent record, and the polled table shapes.
- `WinboxNativeWriter` — the writes (`add`, `set`, `remove`, `move`, `unset`, …) and the field encoding the action
  and monitor paths share: name=value parameters to M2 fields, the record id, `place-before`, the singleton write.

`Mndp/` does neighbor discovery (used to resolve router MACs for the MAC-layer transports).
`Crypto/` holds `EcSrp5` and `WinboxStreamCrypto` — reverse-engineered, high-risk, treat as
load-bearing.

### Entry point

`TikConnectionSetup` is the single entry point: one options object plus `Create(TikConnectionType)` /
`Create(TikConnectionType, Action<ITikConnection> configure)` (and their `Async` and `CreateUnopened`
counterparts) apply every option and open the transport named. `ApplyTo(ITikConnection)` is the piece
that does the applying — public so a satellite transport package can configure its own connection type the
same way.

The per-transport `Create<Transport>Connection[Async]()` factories are **extension methods on
`TikConnectionSetup`, each in the namespace of the transport it creates** — `CreateApiConnection` in
`tik4net.Api`, `CreateWinboxNativeConnection` in `tik4net.WinboxNative`, and so on, one
`<Transport>ConnectionSetupExtensions` class per folder. They forward to `Create(type)`, so a new option
reaches every transport without anyone copying it.

As members of `TikConnectionSetup` they would grow one class by a method pair per transport, and a satellite
package could not add its own without changing core. The SSH transport, which lives in another assembly, has
no choice but the extension shape, and the ten built-in transports have the same one. The cost is that they
need a `using tik4net.<Transport>;` to be visible; the enum-driven `Create(TikConnectionType)` needs no import and stays the way to pick a
transport at runtime, from config.

Options split into two kinds:

- Universal, applied directly on `ITikConnection`: `ConnectTimeout`, `ReceiveTimeout`, `SendTimeout`,
  `Encoding`, `DebugEnabled`. (`Port` is not a property at all — it selects which `Open` overload is
  called.) *Universal* here means every transport **accepts** the option, not that every transport can
  act on it: `SendTimeout` reaches a socket only where there is a blocking write to bound, so the MAC-layer
  transports and SSH ignore it. Its XML doc carries the per-transport list; when adding an option, check
  what the value is applied to and not merely that it is read.
- The router's coordinates are a `TikRouterAddress`, not a host string: a host name / IP, a MAC, or
  both. Which of the two a transport needs is checked at `Create`, because it is a property of the
  transport — an IP transport refuses a MAC-only address, a MAC-layer transport accepts either.
  `RouterMac` set explicitly overrides the address's MAC.
- Transport-specific, applied only when the connection implements the interface that declares an
  interest in them — so a transport either receives an option or provably has no use for it, with no
  third case where a value is set and silently dropped:
  - `ITikTlsConnection` (`AllowInvalidCertificate`, `CertificateFingerprint`, `CertificateValidationCallback`) —
    API-SSL, REST-SSL. The pin is checked in `TikTlsValidation`, which both transports share.
  - `ITikSshKeyConnection` (`SshPrivateKey`, `SshPrivateKeyPassphrase`, `SshHostKeyFingerprint`) — SSH. A key set for
    any other transport is refused at `CreateUnopened`, because it is a credential; the host-key pin is a setting and
    is skipped like the TLS options.
  - `ITikMacLayerConnection` (`RouterMac`) — MAC-Telnet, WinBox CLI MAC, WinBox native MAC.
  - `ITikWinboxLegacyLoginConnection` (`AllowLegacyWinboxLogin`) — WinBox native; the TCP carrier's unencrypted
    pre-6.43 MD5 login, off unless asked for. The MAC subclass inherits it and has no legacy login to apply it to.
  - `ITikCancellationModeConnection` (`CancellationMode`) — the CLI family (Telnet, SSH, MAC-Telnet,
    WinBox CLI, WinBox CLI MAC).
  - `ITikTaggedConnection` (`SendTagWithSyncCommand`) — binary API (`Api`/`ApiSsl`) only.
  - `ITikRomonConnection` (internal; `RomonAgentSetup`) — Telnet, SSH, MAC-Telnet and the four WinBox
    transports. The first three continue from the
    agent's shell into the target through `/tool romon ssh …; /quit` (`RouterOsCliLogin.RomonSshLoginAsync`).
    Here the check is not "skip it": a RoMON setup on any other transport is **refused** at `CreateUnopened`,
    because ignoring it would open the agent and run every command there. With an agent set, `Open` dials the
    agent's coordinates (a MAC-layer connection gets the agent's MAC) and the target's credentials travel
    through the marker. The same hazard exists after open — when the relay ends the agent hands its own prompt
    back — so the trailing `/quit` ends the agent's session with it, and each relayed transport's read raises
    `TikRomonRelayEndedException` on the agent's `Welcome back!`. The four WinBox transports relay through the
    agent's WinBox relay instead: `WinboxRomonChannel` is an `IWinboxM2Channel` decorator over the carrier
    session to the agent, which opens a link (`SYS_TO [2]`, command 2001) and then adds `[2, link]` to every
    outgoing `SYS_TO` and strips it from every incoming `SYS_FROM`, so native M2 and the mepty terminal run on
    it unchanged. The agent's logout push for the link raises `TikRomonRelayEndedException` from the channel;
    the multiplexer fails every waiter with it and the connection closes. `Docs/findings-romon.md`.

A unit-test matrix (`tik4net.unittests/Connection/TikConnectionSetupOptionMatrixTests.cs`) enforces that
every option reaches every transport that can honour it.

`ConnectionFactory` is a shorter front for the same machinery rather than a parallel one: every overload
that opens a connection builds a `TikConnectionSetup` and hands it the work, so the two routes cannot
drift into applying different defaults. The short overloads
(`OpenConnection(TikConnectionType, host, [port,] user, pass)`) take no options and therefore leave the
transport defaults in place; `OpenConnection(TikConnectionType, TikConnectionSetup)` and
`CreateConnection(TikConnectionType, TikConnectionSetup)` take a setup and apply it in full, so
`ConnectionFactory` code can state an option without being restructured. `RegisterConnectionFactory` is
also here — it is how the SSH satellite plugs itself in. Every member except `RegisterConnectionFactory` is
`[Obsolete]` as a warning whose message names the `TikConnectionSetup` call that replaces it, so new code
finds one entry point.
`CreateConnection(TikConnectionType)` is the one member that cannot route through a setup, because a setup
is built around the router address and that overload is not told one.

## Layer 2 — `tik4net.objects`

Entities are plain classes driven entirely by attributes:

- `[TikEntity("/ip/firewall/filter")]` — API path plus behaviour flags (`IsSingleton`,
  `IsOrdered`, `SupportedOperations`, …).
- `[TikProperty("src-address")]` — field mapping, with `IsReadOnly`, `DefaultValue`, `AlternateNames`,
  `WinboxLabel`, … (`IsMandatory` only on the `.id`).

Every mapped property except `.id` is a **`TikField<T?>`** (a **`TikNegatableField<T?>`** for a matcher RouterOS
negates with `!`) — the entity value model. It records whether the
router printed the field: `Absent` (not printed — another version's field, a kind of row the field does not
apply to), `Present`, or `Unparsed` (printed, but `T` cannot hold the word; `RawValue` keeps it and a save writes
it back). Consequences the rest of the layer relies on:

- **An add sends exactly what was assigned.** `DefaultValue` on a `TikField<T>` property documents the router's
  default and has no runtime effect; `IsMandatory` is refused on one (metadata build), and assigning `null` unsets
  the field.
- **Change detection is by canonical snapshot** (`TikChangeTracker`): the wire form a loaded value would write,
  compared with the one taken at load. The wire form of `Absent` and of an assigned `null` is the same `null`, so
  the update rules ask the field's state as well: `Absent` is never sent (and keeps its snapshot value across a
  save), an assigned `null` is an unset unless the load read the field as not printed — also without a snapshot
  and outside a partial `.proplist` — and an assigned field outside that list is a change. The merge, whose rule
  is that an `Absent` expected value unsets, writes it onto a row that holds a value as an assigned `null`.
- **Merge** compares wrapped fields by wire form, treats "no value" states alike, and takes a per-field rule
  (`Field(x => x.F, (expected, current) => …)`, helpers `IfAbsent` / `IfPrintedIn`).

The same holds for a caller's own entity: anything else is refused at metadata build, naming the form to write.
`[Flags]` enums and `TimeSpan` are refused as a field's value.

**One table of wire types** (`TikWireTypes`): how each type the mapper converts is spelled, whether it travels through
JSON as the router's string, and whether the empty word is one of its values. `TikWireConverter` picks its parse and
format from it once, adding enums, `TikNegatableValue<T>` and registered converters; the JSON converters read the same
table. **An empty word** on a type with no empty value reads `Absent`; a presence flag reads `true`, and a `bool` not
declared one reads `Unparsed("")`. The `!` rules live in `TikNegation`. On the value types `TryParse` answers whether
`Parse` would throw, and both refuse a word the type's `*Special` table does not name.

`SupportedOperations` is a `[Flags]` `TikEntityOperations` (`Add`/`Set`/`Remove`/`Move`, default `All`),
because RouterOS decides verbs **per menu**: `/ppp/active` has `remove` and no `add`/`set`,
`/routing/ospf/neighbor` has `set` and neither of the others. The mapper checks it before building a
command and throws naming the verb and the path. Two derived readings matter and are not the same
question — `metadata.Supports(Remove)` (may `Delete` drop a row?) and `metadata.AreFieldsReadOnly` (no
`add` and no `set`, so nothing can be written), the latter being the half that makes a property read-only
by inheritance. `EntityOperationMatrixTest` measures every narrowed declaration against a live router.
The entity-level `IsReadOnly` bool is `[Obsolete(error: true)]` on both the attribute and the metadata:
one bool cannot separate "fields cannot be written" from "rows cannot be removed" (issue #84), and an
error rather than a warning because its getter still compiles and now answers `false` for `/ppp/active`.
- `[TikEnumAttribute("wire-value")]` on enum members.

Metadata is reflected once and cached in `TikEntityMetadataCache` → `TikEntityMetadata` →
`TikEntityPropertyAccessor` (conversion lives here).

**That reflection is why this assembly is not trimmable and `tik4net` is.** `tik4net.csproj` sets
`IsAotCompatible`, which stamps `IsTrimmable` into the assembly *and* turns on the trim/AOT/single-file
analyzers — core reflects over nothing a caller supplies, and the analyzers keep it that way. Here the
mapper reads the caller's types, so the surface is annotated with `[RequiresUnreferencedCode]` /
`[RequiresDynamicCode]` (one wording, `TikTrimming` in `Compat/`) and the assembly is deliberately *not*
marked. The same analyzers are on all the same: without them a new reflection call would compile clean and
the assembly would keep implying, by the absence of a warning, that the unsafety is confined to the members
that admit it. `Compat/TrimmingAttributes.cs` declares the two attributes internally for the
`netstandard2.0` leg, which has neither in its framework and no trimmer to consume them.

The annotation propagates: a method calling an annotated one must carry the attribute too, which is why it
reaches `TikConnectionExtensions`, the `…ConnectionExtensions` helper classes and the static `GetSnapshot` /
`Execute` shortcuts on the monitor entities. Adding a mapper entry point means annotating it; the build says
so.

CRUD via `TikConnectionExtensions`, one partial class in files by concern (`TikConnectionExtensions.cs` for
the loads and the change tracker, then `.Save`, `.ListSync`, `.Delete`, `.Move`, `.Merge`, `.Execute`); the async
twin is split the same way (`.Save`, `.ListAndMove`, `.Streaming`). As on the command classes, no public member calls
a public sibling. Overloads and composed verbs (`LoadAll`, `Save`'s re-read, `SaveListDifferences`, `DeleteAll`)
forward to one internal `*Internal` / `*InternalAsync`. An async twin keeps its argument check inside the async body,
so a bad argument faults the task; a load that takes a typed filter or chosen fields reads them at the call, so a refused
lambda throws there in every overload. `PublicForwardsToInternalTests` holds every public type of the four shipping
assemblies to the rule, not only the mapper. It exempts what the .NET idiom wants routed through the named member: an
operator or conversion (`==` → `Equals`, `implicit` from `string` → `Parse`), `Equals(object)` → `Equals(T)` and the other
`object` overrides, a property read, and an `[Obsolete]` redirect.

- Load: `LoadAll<T>`, `LoadList<T>`, `LoadSingle<T>`, `LoadSingleOrDefault<T>`, `LoadById<T>`,
  `LoadByName<T>`, `LoadWithDuration<T>`
- Typed filter: `LoadList` / `LoadSingle` / `LoadSingleOrDefault` (and the async twins) take an
  `Expression<Func<T, bool>>`, which `TikFilterTranslator` turns into the same query words the parameter overloads send:
  a part that does not read the row is evaluated and folded first, anything with no query form throws
  `ArgumentException` before a word is sent, and the analyzer TIK005 mirrors that refusal at compile time. Refused as well
  is what the transports would answer differently: any filter on a singleton or a command entity (`LoadCommand = ""`), whose
  read RouterOS does not filter, and an ordering of a text, bool, enum or rate pair. `TikWireOrder` is the router's order of two
  printed values, for a query evaluated here (`TikQueryStack`: WinBox native) and in the fake.
- Chosen fields: `LoadAll(params fields)` / `LoadList(filter, params fields)` (and the async twins) take
  `Expression<Func<T, object?>>` selectors, which `TikFieldSelection` turns into a `.proplist` with `.id` **last**: RouterOS 6
  stops the list at the first name it does not know, so a row without its `.id` means a cut list, and the load reads the
  rows again whole and trims them. An entity without `.id` is always read whole. TIK006 mirrors the refusal of a selector
  that is not a mapped property. An async twin comes with and without the token, which stands before the fields, so a caller
  writes it only to pass one; the price is that a literal `default` alone is ambiguous (CS0121).
- Monitor: `LoadWithCallbackAsync<T>`, `LoadListenWithCallbackAsync<T>` (`Listen`-gated): a callback on a background
  thread, a token that stops the load, a `Task` that ends with it. Their 3.x names (`LoadAsync` / `LoadListenAsync`)
  and 4.x names (`LoadWithCallback` / `LoadListenWithCallback`) are `[Obsolete(error: true)]` redirects
  (`TikCallbackLoadObsoleteExtensions`).
- Create if missing: `LoadOrCreate(filter, create)` and its async twin are `LoadSingleOrDefault` and then `Save`, two
  commands and no transaction. A collision with another client is the router's refusal or a second row; nothing is caught
  or retried. A menu without `add` and a `create` that returns a row with an `.id` are refused.
- Write: `Save<T>`, `Delete<T>`, `DeleteAll<T>`, `Move<T>`, `MoveToEnd<T>`
- Bulk: `SaveListDifferences<T>` and `CreateMerge<T>` (`TikListMerge`) — two shapes of "make the router
  match this list", and which one fits is decided by **whether you are holding the router's own rows**:
  - `SaveListDifferences(modified, unmodified)` is the **round trip**. You loaded a list, cloned it
    (`CloneEntityList`), edited the clone, and hand back both. Rows pair by `.id`, every mapped field is
    compared, and on an `IsOrdered` entity the list order is applied — so reordering a firewall chain is a
    change like any other.
  - `CreateMerge(expected, original)` is **declarative reconciliation**. The expected rows were built in
    code and carry no `.id`, so the pairing key is yours (`WithKey`) and the compared fields are an
    explicit subset (`Field`, plus `JustForInsertField`). It adds what the round trip has no place for:
    `WithOperationFilter`, the DML and move log callbacks, `Simulate` — a dry run returning the
    insert/update/delete/move counts without touching the router — and `CreatePlan`.

  The merge decides and `TikMergePlan` sends: `Save`, `SaveAsync`, `Simulate` and `CreatePlan` all build the same plan,
  and `Save` applies it at once. A plan holds the values it was made with (an insert goes out from a copy), an update
  sends only the fields that differ, and a plan is applied once. `Apply(verifyUnchanged: true)` reads the touched rows again
  and throws `TikMergeConflictException` before the first command when a touched row or the order differs.

  Neither subsumes the other: `SaveListDifferences` cannot pair rows that have no `.id` yet, and
  `CreateMerge` cannot diff a field you did not name. Both are kept.

  Both order through one pure planner, `TikListSyncPlanner`, and one executor, `TikListSync`: the rows whose
  current positions form the longest increasing subsequence stay put, every other row is moved once, and a
  new row is created in place with `add place-before=` (on WinBox native: the M2 add carrying the anchor as
  its next-id). RouterOS only places a row in FRONT of another, and the list may be a filtered part of the
  table, so nothing is ever placed after the list's current last row — finding what follows it would mean
  reading the whole table. That makes the plan the fewest moves that never append: at most one more than an
  unrestricted reorder, only when the list's last row changes, and nothing is read. Dynamic rows
  (`dynamic=true`) are never deleted, moved or used as an anchor; RouterOS refuses all three. Every plan is
  replayed on `TikOrderTracker` and must reproduce the desired order before a command is sent.
- Raw: `ExecuteNonQuery`, `ExecuteScalar`

Task-based CRUD is a separate class, `TikConnectionAsyncExtensions` — `LoadAllAsync`, `LoadListAsync`,
`LoadSingleAsync`, `LoadSingleOrDefaultAsync`, `LoadByIdAsync`, `LoadByNameAsync`, `SaveAsync`,
`DeleteAsync`, `MoveAsync`, `MoveToEndAsync`, and the list writers `SaveListDifferencesAsync`,
`DeleteAllAsync` and `TikListMerge.SaveAsync` — each taking a `CancellationToken` and gated on
`AsyncCommands`. The rules that are not "wait for the router" live once in `TikConnectionExtensions` (and,
for the list writers, in their shared plan) and are called from both halves. A list write has no
transaction: the token is checked between commands, a failure part-way leaves what was sent applied, and
the documented recovery is to reload and run it again, which continues from wherever the router is.

`Tracking/` (`TikChangeTracker`, `TikSnapshot`) attaches proplist-aware snapshots to loaded
entities via `ConditionalWeakTable`, so `Save` can send only changed fields. Lifetime semantics
are deliberate — read the class before touching it.

Helpers: `TikEntityObjectsExtensions` (`Clone<T>`, `EntityDescription`, `EntityDifference`),
`Ipv4Address`/`MacAddress`/`Ipv4AddressWithSubnet` value types, `TikDefaults`.

### TikLink — `tik4net.objects/Link/`

The menu tree over the mapper: `connection.Link.Ip.Firewall.Filter.LoadAll()` is `connection.LoadAll<FirewallFilter>()`.
TikLink adds no behaviour of its own; every verb is one call of the mapper verb or helper of the same name, with the
same parameters.

- **Nodes** (`Link/`, namespace `tik4net.Link`) hold only their connection (`InnerConnection`) and cost nothing to make.
  `TikLinkReadOnlyList<T>` ⊂ `TikLinkDeletableList<T>` ⊂ `TikLinkList<T>` ⊂ `TikLinkOrderedList<T>`;
  `TikLinkReadOnlyList<T>` ⊂ `TikLinkSettableList<T>` (update-only `Save`, no `Delete`);
  `TikLinkReadOnlySingleton<T>` ⊂ `TikLinkSingleton<T>`; `TikLinkCommand<T>` for a command with result rows;
  `TikLinkMenu` for a menu with no rows of its own. A node is not `IEnumerable<T>` on purpose, so `.Where(…)` cannot
  silently download a whole table; a filter goes to the router through `LoadList(x => …)`.
- **A node's type comes from the entity's attributes** (rule 13 below), so `IsOrdered`, `IsSingleton`,
  `SupportedOperations` and `LoadCommand` decide public return types. A menu with `set` alone is a
  `TikLinkSettableList<T>`; one with `set` and `remove` but no `add` (`/interface/lte`) is a `TikLinkList<T>`, and the
  mapper's fail-closed check refuses the insert at run time.
- **The tree** (`Link/Tree/TikLink<Top>Extensions.cs`, one per top-level menu) is C# 14 extension members: an
  `extension(Parent p)` block per parent, a property per child, and a menu that has rows and children (`/interface`,
  `/ip/dhcp-server`) gets its children on the closed node type (`extension(TikLinkSettableList<Interface> …)`). It
  mirrors the latest RouterOS 7. An entity with no place in it (the caller's own, or one only RouterOS 6 has) is
  reached through `connection.Link.OfList<T>()`, `OfOrderedList<T>()` or `OfSingle<T>()`, each of which refuses an
  entity of another shape (`IsSingleton`, `IsOrdered`) when called.
  `Tool.Ping` sends `/ping` (RouterOS 6 has no `/tool/ping`); it is the one alias, listed in `LinkTreeTests`.
- **Command verbs** are extension methods on the closed `TikLinkCommand<T>`, in the same tree file: `Execute` /
  `ExecuteAsync` / `StreamAsync` forward to the entity's `*ConnectionExtensions` helper (`Ping`, `PingAsync`,
  `PingStreamAsync`). A `…StreamAsync` helper (net10.0) runs the command as a monitor through
  `TikConnectionAsyncExtensions.LoadMonitorAsync`, which needs `Listen`. A missing helper is added to the mapper first.
  Every command that streams also has `MonitorAsync` (`PingMonitorAsync`, `InterfaceMonitorTrafficAsync`), the callback form
  for both targets, over the internal `LoadMonitorWithCallbackAsync`. A command with inputs beyond
  its subject takes them as an options class whose constructor requires the subject (`ToolTorchOptions(interfaceName)`,
  `ToolPingOptions(address)`, `ToolTracerouteOptions(address)`; how long it runs stays an argument of the verb),
  not as a typed filter: the inputs are not the row's fields, and the router ignores a query on such a command.
- **Export** is a verb of the menu, not a node: `Link.Ip.Firewall.ExportToFile("fw")`. The nodes whose menus have `export` on
  the router (the root, `TikLinkMenu`, `TikLinkList<T>`, `TikLinkSettableList<T>`, `TikLinkSingleton<T>`) implement
  `ITikLinkExportable`; a menu class passes its router path to the base constructor.
- **Compilers.** The library builds on `netstandard2.0`. A consumer needs C# 14 for the property syntax. An older
  compiler, down to the C# 5 `csc.exe` of .NET Framework, sees a property as a static call
  (`TikLinkExtensions.get_Link(c)`) and a block's method as an ordinary extension method.
- **Held by tests:** `LinkTreeTests` checks the tree against the attributes, checks that no child hides a member of
  its parent, and keeps `Docs/link-tree.md` (`TIK4NET_UPDATE_DOCS=1`) as the record of every node type.
  `TikLinkNodeTests` / `TikLinkCommandTests` check that a node sends what the mapper sends. The integration test
  `TikLinkTest` covers each node type on every transport.

### Adding an entity

1. Class in `tik4net.objects/<Domain>/` (`Ip/`, `Interface/`, `TikSystem/`, `Tool/`, …), namespace
   `tik4net.Objects.<Domain>` matching the folder. `/system` is `TikSystem`: a `System` namespace inside
   `tik4net.Objects` would hide .NET's `System` from every `tik4net.Objects.*` namespace.
2. `[TikEntity("/<api/path>")]` + `[TikProperty]` per field.
3. `Id` is always `public string? Id { get; private set; }` with `[TikProperty(".id", IsReadOnly = true,
   IsMandatory = true)]` — except on a `IsSingleton` entity, whose menu returns no `.id` at all.
4. **Every other mapped property is `TikField<T?>`** — `TikField<string?>`, `TikField<bool?>`,
   `TikField<long?>`, `TikField<TheEnum?>`, `TikField<TikDuration?>`. A record carries only the fields the router
   sent (a partial `.proplist` load fewer still), and the value records which. No `IsMandatory` on
   them; an unknown word of an enum reads `Unparsed`; enum
   members need `TikEnumAttribute` when the wire value isn't the lowercased member name.
5. **`DefaultValue` is the router's default in its wire spelling** (`"yes"`/`"no"` for a bool) — documentation,
   checked against the router's WinBox catalog and a freshly created row (`EntityJgCatalogProbe`,
   `EntityDefaultValueProbe`, both `[Ignore]`d probes). **`WinboxLabel`** is the field's label in that catalog,
   generated by `EntityJgCatalogProbe`; the WinBox-native transport resolves the field through it.
6. **A duration field is `TikField<TikDuration?>`, never a string.** The router writes the same duration two ways
   depending on who asked — `10s` / `200ms` / `1d` over the API, REST and native WinBox, `00:00:10` /
   `00:00:00.200` / `1d00:00:00` over the CLI transports, which read `print as-value`. A `string?`
   property hands that difference to the caller, so the same field compares unequal to itself across
   transports and `Save` sees a default-valued field as changed. `TikDuration` reads both forms, writes
   the compact one, and keeps the words the router uses in place of a duration (`none`, `disabled`,
   `auto`) instead of flattening them to zero — which a `TimeSpan` cannot do.
   Not every field whose name ends in `-time` is a duration: `build-time` and `last-link-up-time` are
   timestamps, firewall `ttl` is a hop count, and a tunnel's `keepalive` is an interval and a retry count
   in one field. Those stay as they are. Nor is a **paired** field one — `/queue/simple burst-time` is
   `10s/10s`, an upload/download pair, and stays a string, while `/queue/tree burst-time` is a single
   duration and is a `TikDuration`. Check the actual value on a live router before typing a field.
7. **A paired rate field is `TikField<TikRatePair?>`.** The same problem one notation over: `/queue/simple
   max-limit` reads `1000000/2000000` over the API and `1M/2M` over the CLI, while the single-valued
   `/queue/tree max-limit` reads the same on both and stays a `long`. `TikDataRate` is the single-value
   form of it, for a field that is one rate rather than a pair. The suffixes are decimal — `500k` is
   500 000.
8. **A field of several values is `TikField<TikValueList<T>?>`**, never a comma-joined string or a `[Flags]` enum
   (a `[Flags]` enum inside a `TikField` is refused at metadata build). `T` is the item: an enum, `string`,
   `TikPortRange` for ports, `TikNumberRange` for number ranges (`vlan-ids`). Each item is a `TikValue<T>` — a value
   or the router's word, which keeps whatever the router printed (`!newflag` included). The `!`s the router takes are
   the property's type, never an attribute: a list whose members carry their own `!` (`hotspot`, `tcp-flags`, logging
   `topics`) has `TikNegatableValue<T>` items — `TikValueList<TikNegatableValue<FirewallTcpFlag>>` — and a whole-list
   `!` is a `TikNegatableField<…>` (rule 10). A plain list's `!` is part of an item, so `TikWireConverter` reads and
   writes a member's `!` only for a `TikNegatableValue<T>`, and the whole-list spelling (`!,syn` against `!22`) follows
   the item type too. Where a text `set` does not leave the list exactly as sent, `[TikProperty(SetBehaviour = …)]`
   says what it keeps — one `TikListSetBehaviour`, so a field has exactly one: `Exact` (the default),
   `KeepsUnnamedHalf` (a `set` replaces only the half it names: `tcp-flags`; a write that would keep a half is refused
   on a text transport) or `KeepsUnnamedMembers` (a `set` keeps every member it does not name: `UserGroup.Policy`; an
   update sends the left-out members denied). Both need `TikNegatableValue<T>` items. The router's behaviour is in
   [Docs/findings-value-lists.md](Docs/findings-value-lists.md); the catalog's VALUES section
   (`EntityJgCatalogProbe`) lists every multi-value or negatable field with its UI type.
9. **A menu or field not in every lab release carries the measured bound** — `MinRouterOs` / `MaxRouterOs` on
   `[TikEntity]` / `[TikProperty]` (`"7"`: in 7.x, not in 6.49; `MaxRouterOs = "6"`: gone in 7). Measured on the three
   lab routers by `VersionPresenceProbe`, never guessed; documentation and test gating only
   (`TikRouterOsRange`, `EnsureRouterOsHas<T>` in the integration tests).
10. **A matcher RouterOS negates with a leading `!` is `TikNegatableField<T?>`**, not `TikField<T?>` — the
    firewall filter/NAT/mangle/raw matchers, bridge filter and NAT, hotspot walled garden, proxy access. The `!` reads
    as `IsNegated`, and a `string?` assigned with a leading `!` is the negation (the router has no literal `!` there).
    Negatability is in the type rather than an attribute so that a negation assigned to any other field does not
    compile; both types share `TikFieldCore<T>`, which holds the field's `!` beside its `TikValue<T>`, and the internal
    `ITikField` the mapper, tracker and merge use. `TikValueList<T>.Not(…)` builds a negated list field.
11. **A compile-error shim (`[Obsolete(…, true)]`) stays through the next major after the one that added it**, then
    goes: one added in 4.x is removed in 6.0. An entity `[Obsolete]` as a warning because it exists only on
    RouterOS 6 (`MaxRouterOs = "6"`) is not a shim; it goes when tik4net drops RouterOS 6.
12. **A domain verb is an extension on `ITikConnection`, spelled like CRUD** (`connection.Save(entity)`,
    `connection.Delete(entity)`, `connection.Move(…)`). A verb on one row takes the row:
    `connection.<Verb>(entity)` — `connection.Enable(package)`, `connection.Renew(client)`. A verb on a menu names
    the menu: `connection.<Verb><Noun>()` — `connection.FlushDnsCache()`, `connection.Ping(address, count)`. Both
    live in `<Entity>ConnectionExtensions` beside the entity (`EntityCatalogTests` holds the name, so the verbs reach
    the catalog). The entity class carries no verbs, static or instance; the 3.x-era ones on `Log`, `DnsCache`,
    `ToolPing`, `ToolTraceroute`, `IpDhcpClient`, `DhcpServerLease`, `DhcpServerAlert` and `IpDhcpRelay` are
    `[Obsolete(…, false)]` forwarders naming the extension, and `DomainVerbConventionTests` refuses a new one. A verb
    that waits for the router's answer has a `…Async` twin returning `Task<…>` with a `CancellationToken`
    (`PingAsync`); a fire-and-forget verb does not.
13. **A RouterOS 7 entity gets its node in the TikLink tree** — one extension property in
    `tik4net.objects/Link/Tree/TikLink<TopMenu>Extensions.cs`, on the node of its parent menu, named for the last
    path segment in PascalCase and returning the type its attributes give (`LoadCommand == ""` a command;
    `IsSingleton` a singleton, read-only without `Set`; no Add/Set/Remove a read-only list, Remove alone a deletable
    list, Set alone a settable list, `IsOrdered` an ordered list, else a list). A missing parent menu is a sealed `TikLink<Path>Menu : TikLinkMenu`
    in the same file. `LinkTreeTests` holds all of it, and `Docs/link-tree.md` is regenerated with
    `TIK4NET_UPDATE_DOCS=1`. The node type is public API, so the attributes are measured before the entity ships.

Most of these conventions are **enforced in CI**, not just documented — they run over every `[TikEntity]` on
every push, so a new entity that breaks one fails the build rather than the first person to load that menu:

| Test | Covers | Shape |
|---|---|---|
| `EntityStructureConventionTests` | `.id`, every other property a `TikField<T?>`, paths, enums, read-only counters | pass/fail |
| `EntityDefaultValueConventionTests` | the `DefaultValue` spelling (point 5) | pass/fail |
| `EntityRouterOsRangeTests` | rule 9 — every bound against the measured table, and no bound without a measurement | pass/fail |
| `LinkTreeTests` | rule 13 — every RouterOS 7 entity in the TikLink tree at its path, with its node type; `Docs/link-tree.md` | pass/fail |
| `EntityDurationConventionTests` | rule 6 — a duration is `TikDuration?`, never `string?` | **ratchet** |
| `EntityRatePairConventionTests` | rule 7 — a paired rate is `TikRatePair?`, never `string?` | **ratchet, at zero** |

The duration rule is a ratchet rather than pass/fail because it was documented for a long time before
anything checked it: 108 fields were `string?` against 24 converted when the test was written, and 14 remain.
Most of the backlog was cleared by **configuring the lab router**, not by reading documentation — the menus
were not empty, they simply had no rows, and RouterOS does not report a field that is unset. Two things that
exercise settled are worth carrying forward: the clock-form spelling is **per field, not per transport**
(`/tool/netwatch interval` is `1d00:00:00` over the CLI while `/interface/eoip arp-timeout` is `25s` on both),
and it has to be read from the **raw** CLI, because this library normalises clock form back to compact on the
way in — probing through our own command path shows compact everywhere and proves nothing. The test carries that backlog
as an explicit list: a field on the list is tolerated, anything else fails, and converting one means deleting
its line. It cannot grow, and a stale entry fails too. Alongside it sits a second list of fields whose names
read temporal but which are **not** durations — `/system/clock`'s `time` and `gmt-offset`, a firewall `time`
match (a time-of-day range plus weekdays), wireless `ht-guard-interval` (an enum), `add-lifetime` (a
soft/hard pair) — because that distinction is the part no rule gets right on its own.

Rule 7 is a ratchet too, but a short one, and for a reason worth knowing: **neither the field's name nor
the shape of its value identifies a rate pair.** One `/queue/simple` row carries eight fields written `a/b`
and only four are rates — `queue=default-small/default-small` is a pair of queue-type names, `priority=8/8`
a pair of small integers, `bucket-size=0.1/0.1` a pair of decimals `TikDataRate` would truncate, and
`burst-time=0s/0s` a pair of durations. Read the other way, most rate-sounding names are not pairs at all:
`/interface/ethernet/monitor rate` is `1Gbps`, whose unit `TikDataRate` rejects outright (the suffixes are
`k M G T`), `/ip/settings icmp-rate-mask` is the bitmask `0x1818`, `rate-set` and `rate-selection` are enums,
and a PPP or Hotspot `rate-limit` packs up to six pairs into one string. So the test classifies all 46
candidates by hand into `NotRatePairs` and a backlog — which is now **empty**, and the ratchet holds it
there. The three that were on it (`/interface/ethernet bandwidth`, `/queue/simple` `rate` and
`packet-rate`) were blocked on the same two gaps in `TikDataRate`, both closed: the type reads the `bps`
unit the CLI writes, and it keeps a word it cannot read as a `Token` the way `TikDuration` keeps `none`,
which is what `bandwidth`'s `unlimited/unlimited` default needs.

That second one is what made the conversions safe rather than merely possible. The old cost of guessing was
that an unrecognised spelling threw a `FormatException` failing the load of the **whole entity** rather than
the one field — so `packet-rate`, whose non-zero CLI form has never been read (a simple queue counts
forwarded traffic only, and the lab CHR forwards none), was not worth the risk. A spelling the type does not
recognise is now a `Token`: the property degrades, the entity loads, and the value survives verbatim. The
classification itself stays measured rather than reasoned — `/queue/simple` is declared `IncludeCliStats`,
so the CLI does fetch the statistics in a second `print stats` query and the divergent value does arrive.

The `entity-generator` skill scaffolds these from a live router. It replaced two WinForms
generators (`tik4net.entitygenerator`, `tik4net.entityWikiImporter`), deleted in 4.0 — the skill reads
the router over every transport, not just the plain API, and applies the conventions above.

## Tests

Tests are split by whether they need hardware.

### `tik4net.unittests/` — router-free

MSTest, **net10.0** on Linux and Windows plus **net48** on Windows (it executes the `netstandard2.0` build), gated by CI on every push and PR. Everything that
can be tested without a router belongs here: the sentence/word codecs, `CliOutputParser`,
`VtStripper`/`Vt100State`, `EcSrp5`, `M2Message`, property/enum conversion,
change-tracker diffing, and `TikFakeConnection`-based consumer scenarios.

Internals of `tik4net` are visible to it (`InternalsVisibleTo`, see `tik4net/Properties/AssemblyInfo.cs`),
so codec-level types can be tested directly without widening the public API.

### `tik4net.integrationtests/` — live router required

MSTest, **net48 only**, ~980 test methods, nearly all requiring a live router. Not run by CI.

- Router coordinates and topology assumptions: `App.config` (`host`, `user`, `pass`, `routerMac`,
  `testInterface`, …) and `TestConstants.cs`.
- Transport selection: `*.runsettings` files (one per transport) set `tik.connectionType`;
  falls back to the `connectionType` app setting. The suite is meant to be run once per transport.
- `TestBase` caches one connection per run (`ReuseConnectionAcrossTests`) and self-heals it on
  failure. Every transport reuses it; only lifecycle-sensitive classes (`SafeModeTest`) opt out.
- Capability-gated tests call `EnsureCapability` and report **Inconclusive** rather than failing on
  transports that can't do the thing.

### `tik4net.benchmarks/` — the mapper's per-row cost

BenchmarkDotNet, net10.0, no router and no CI. It exists so a performance claim about the O/R mapper is
a measurement with a matched baseline rather than an argument — run it before the change as well as
after. `MapperBenchmarks` is what a caller pays (a 1000-row `LoadAll`, and serialization back out);
`AccessorBenchmarks` is where that cost sits, per property shape. See its
[README](tik4net.benchmarks/README.md), which carries the current numbers.
### CI

`.github/workflows/build.yml` — Windows builds the full solution (including the net48 projects),
Linux builds the cross-platform ones, both run `tik4net.unittests`, and a pack job validates the
NuGet outputs. Warnings are errors in CI only; `.editorconfig` raises the doc warnings — missing
(CS1591), mismatched (CS1573) and malformed (CS1574) — so an undocumented public member fails CI.

## Where the risk is

- `Crypto/`, `WinboxNative*/`, `MacTelnet/` are reverse-engineered protocol implementations with
  no deterministic test coverage. Change them only with live-router verification.
- Inside `Crypto/`, `someArray.Reverse()` binds to `MemoryExtensions.Reverse` (a `Span` extension that
  reverses in place and returns `void`) rather than `Enumerable.Reverse`, under the solution's current
  `LangVersion`. `EcSrp5.cs` and `WinboxStreamCrypto.cs` spell it out as `Enumerable.Reverse(x)` for this
  reason — a discarded return value there would corrupt a buffer silently instead of failing to compile.
- `ApiConnection`'s reader/tag multiplexing (`ApiSentenceDispatcher`, `TagSequence`) is the most subtle
  code in the repo. Its reader states — per-caller deadlines, a lost peer, a `!fatal` with or without a tag,
  a socket closed mid-sentence, read-stall attribution — are covered against `FakeRouterServer` in
  `tik4net.unittests/Api/`; a change there starts as a red test in that folder and still needs live
  verification.
- `TikChangeTracker` and the `Save` default-vs-unset rules encode non-obvious semantics; a
  "cleanup" there will change observable behaviour.
