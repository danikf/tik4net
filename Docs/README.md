# tik4net developer documentation

Protocol ground truth for the transports tik4net implements — what the router actually does on the
wire, established by live probing and by reading MikroTik's own clients. The source cites these
files from XML docs and comments; when the code and a document disagree, re-verify against a router
rather than assuming either is right.

This is **not** end-user documentation — that lives in the
[wiki](https://github.com/danikf/tik4net/wiki). Roadmaps, phase plans and work logs are not kept
here either; they are the author's local working notes.

These documents are written in the **present tense**: they describe what the router does now.

Narrative about the past lives in two places, and only these two:

- [`HISTORY.md`](HISTORY.md) — **the index, and where to start.** It carries the transferable
  *lessons* — the reasoning failures worth recognising again — plus incidents and pinned measurements.
- `<doc>-history.md` — the full end-to-end account for one document's subject, named after it so the
  pair sits together. Reached from `HISTORY.md` or from the document itself.

Each fact lives in exactly **one** history file, in the subject area where it belongs; the others
cross-link rather than restate it. When a wrong diagnosis spans two subjects, it goes in the one whose
code was actually wrong.

## Transport findings

| Document | Covers |
|---|---|
| [`findings-cli.md`](findings-cli.md) | RouterOS terminal/PTY layer and the shared CLI stack: how an `ITikCommand` becomes a command line, `print as-value`, DSV/JSON reads, `:put` framing, `detail`, `print stats`, VT100 negotiation, where-quoting, and why a settled prompt is not proof the router is answering *your* command |
| [`findings-rest-api.md`](findings-rest-api.md) | REST endpoint shapes, verb mapping, error responses, and why the router's own `listen` cannot be used (§12) |
| [`findings-mactelnet.md`](findings-mactelnet.md) | MAC-Telnet session behaviour, the shared MAC layer's cumulative ACK / retransmission rules, and the login the router refuses *after* reporting the handshake successful |
| [`mactelnet-protocol.md`](mactelnet-protocol.md) | The MAC-layer wire protocol shared by MAC-Telnet and WinBox over MAC (framing, the counter/ACK rule, control packets, logins), and the WinBox M2 wire format every WinBox transport uses (handshake, stream keys, chunked frames, TLV types) |
| [`findings-mepty-byte-ack.md`](findings-mepty-byte-ack.md) | WinBox `mepty` counter is a cumulative **byte** ACK, not a message counter — a wrong value caps a session at ~8 KB ([history](findings-mepty-byte-ack-history.md)) |
| [`findings-winbox.md`](findings-winbox.md) | WinBox transport/session layer: EC-SRP5 login, stream cipher, M2 framing, error codes — incl. §13, the numbers RouterOS hashes without their leading zero bytes |
| [`findings-winbox-terminal.md`](findings-winbox-terminal.md) | WinBox CLI (terminal-over-M2) behaviour |
| [`findings-romon.md`](findings-romon.md) | RoMON: the agent model, discover/ping per transport, the agent's `[127,x]` M2 handlers and `SYS_ROMON`, and the `/tool romon ssh` relay — its failure screens, what the target requires, and the security shape |

## WinBox native (structured M2)

| Document | Covers |
|---|---|
| [`winbox-native-m2-protocol.md`](winbox-native-m2-protocol.md) | Handler/command model, native CRUD as decoded from webfig `master.js`, streaming monitor protocol; the `.jg` catalog as a source of field applicability, defaults and version differences (§34) |
| [`jg-catalog-format.md`](jg-catalog-format.md) | The `.jg` catalog format (JS object literal): handlers, windows, field keys and wire types |
| [`findings-winbox-catalog.md`](findings-winbox-catalog.md) | How the `.jg` catalog is fetched over mproxy `[2,2]`: the plugin list, the `unique` name, caching and failure (cross-version drift is in `winbox-native-m2-protocol.md` §34) |
| [`winbox-m2-multiplexing-design.md`](winbox-m2-multiplexing-design.md) | Request/reply correlation and the channel model the async work is built on |

## Cross-transport

| Document | Covers |
|---|---|
| [`protocol-coverage.md`](protocol-coverage.md) | Which capabilities each transport actually supports, and where the gaps are |
| [`findings-routeros-6.md`](findings-routeros-6.md) | RouterOS 6 against every transport: no `proplist=` (flags read as id lists), no REST, WinBox windows under other labels — and the numbered list of problems still open there |
| [`findings-value-lists.md`](findings-value-lists.md) | Multi-value fields: the text form of a list and of its `!`s, which fields negate the whole list or each member, order and duplicates, `tcp-flags` set replacing only the half it names, the M2 keys |
| [`findings-files-and-export.md`](findings-files-and-export.md) | Moving a file's content and an `/export` over the management connection: what `/file/read` and `/file/add` take, the piece size of each transport, a script's failure being its output |
| [`findings-router-throughput-ceiling.md`](findings-router-throughput-ceiling.md) | Sustained load hits an **aggregate** ceiling — ~1 ms round trips clamp to ~20 ms after a shared burst budget, on every transport and across all connections at once; and one large API read stalling mid-answer for 30 s+ |
| [`entity-catalog.md`](entity-catalog.md) | **Generated** — every mapped `[TikEntity]` with its path, class and behaviour markers. Do not edit by hand: `EntityCatalogTests` fails when it drifts from the code. Regenerate with `TIK4NET_UPDATE_DOCS=1`, then paste the block into the wiki's *Entity reference* page |
| [`link-tree.md`](link-tree.md) | **Generated** — every node of the TikLink tree under `connection.Link`: router path, property, node type. Do not edit by hand: `LinkTreeTests` fails when it drifts from the code. Regenerate with `TIK4NET_UPDATE_DOCS=1`; a changed node type is a changed return type |

## History

| Document | Covers |
|---|---|
| [`HISTORY.md`](HISTORY.md) | **Start here.** The transferable lessons, incidents, and measurements pinned to a moment |
| [`findings-cli-history.md`](findings-cli-history.md) | CLI / PTY transports |
| [`findings-winbox-history.md`](findings-winbox-history.md) | WinBox transport and session layer |
| [`findings-rest-api-history.md`](findings-rest-api-history.md) | REST transport |
| [`winbox-native-m2-protocol-history.md`](winbox-native-m2-protocol-history.md) | WinBox native M2 protocol and field vocabulary |
| [`winbox-m2-multiplexing-design-history.md`](winbox-m2-multiplexing-design-history.md) | M2 channel and request/reply correlation |
| [`findings-mepty-byte-ack-history.md`](findings-mepty-byte-ack-history.md) | WinBox CLI `mepty` byte-acknowledgement |

Related tooling: [`../Tools/probes/`](../Tools/probes/README.md) holds the standalone Telnet probe, the
`.jg` analyzer used to produce much of the above, and the integration-test harness scripts.
