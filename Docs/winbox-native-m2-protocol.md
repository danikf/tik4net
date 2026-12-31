# WinBox native M2 — protocol reference

Durable protocol facts for the `WinboxNative` transport, verified against a live RouterOS router
and/or read out of the webfig client. The C# implementation (`tik4net/Winbox/`,
`tik4net/WinboxNative/`) cites these sections by number, so the section numbers below are stable —
do not renumber a heading without checking who cites it.

Companion documents: [`jg-catalog-format.md`](jg-catalog-format.md) for the `.jg` catalog encoding,
[`findings-winbox.md`](findings-winbox.md) for the transport/session layer, and
[`winbox-m2-multiplexing-design.md`](winbox-m2-multiplexing-design.md) for the channel model. Dated
incidents and superseded diagnoses from this area live in [`HISTORY.md`](HISTORY.md).

> Superseded diagnoses, incidents and pinned measurements for this area are in
> [`winbox-native-m2-protocol-history.md`](winbox-native-m2-protocol-history.md); this document describes current behaviour only.

---

## 0. `.jg` files are plain-text JS object literals

`.jg` files are **not** binary or gzip on the wire once decompressed — they are **plain-text
JavaScript object literals** (pseudo-JSON), 100% printable ASCII. Example (`advtool.jg`):

```js
[{name:'IP Scan',title:'IP Scan',group:'Tools',c:[{title:'IP Scan',type:'query',
  path:[ 101,1 ],autorefresh:1000,cancelcmd:2,request:[...],startcmd:1,c:[
  {name:'Address',type:'ipaddr',id:'u1',width:90},
  {name:'MAC Address',type:'macaddr',id:'r2',opt:1,width:120}, ... ]}]}]
```

### `.jg` → M2 protocol mapping

| `.jg` construct | M2 meaning |
|---|---|
| `path:[ 20,0 ]` | **SYS_TO** handler array (`0xFF0001`). `[20,0]`=/interface, `[13,4]`=sysinfo, `[2,2]`=mproxy, `[101,1]`=ip-scan, `[51,1]`=netwatch |
| `cmd:N`, `startcmd:N`, `pollcmd:N`, `cancelcmd:N` | **SYS_CMD** (`0xFF0007`) command number. Small numbers (1,2,3) = per-handler subcmd; large ones (`16646160`=`0xFE0010`) = system base `0xFE0000` |
| `id:'u1'` | field **key=0x1**, **type=u32** (`u`) |
| `id:'s10006'` | field **key=0x10006**, **type=string** (`s`) |
| `id:'b3'` | field **key=0x3**, **type=bool** (`b`) |
| `id:'r2'` | field **key=0x2**, **type=raw**/mac (`r`) |
| `id:'ma'` | field **key=0xa**, **type=addr** (`m`) |
| `id:'S11'` | field **key=0x11**, **type=string-array** (uppercase `S`) |
| `id:'U3d'` | field **key=0x3d**, **type=u32-array** (uppercase `U`) |
| `type:'map'/'query'/'item'/'doit'/'action'` | window kind → implies default commands (list/get/set/add/remove) |

Uppercase letter = array variant of the same type. The hex suffix reads as a hexadecimal number
(`fe0010` → 0xFE0010), covering both the system namespace (`0xFExxxx`) and the user namespace.

The `.jg` prefix letter only tells you the field's *shape* (scalar vs. array, roughly which
family). The exact TLV type byte on the wire is derived from `ftype` and size flags, not from the
prefix letter — see §23.2 for the authoritative table.

---

## 6. System field keys and error codes

Authoritative field constants, transcribed from tenable/routeros `common/winbox_message.cpp`:

| name | key | | error code | meaning |
|---|---|---|---|---|
| `k_sys_to` | `0xFF0001` | | `0xFE0002` | k_not_implemented |
| `k_from` | `0xFF0002` | | `0xFE0004` | k_obj_nonexistant |
| `k_reply_expected` | `0xFF0005` | | `0xFE0009` | k_not_permitted |
| `k_request_id` | `0xFF0006` | | `0xFE000D` | k_timeout |
| `k_command` | `0xFF0007` | | `0xFE0012` | k_busy |
| `k_error_code` | `0xFF0008` | | | |
| `k_error_string` | `0xFF0009` | | | |
| `k_session_id` = **`.id`** | `0xFE0001` | | | |

Builtin commands `0xFE0000–0xFE0016` are **system-level** (`0xFE0001`=cmdGetPolicies), and — as
§10 establishes from the webfig source — a large subset of them double as the generic CRUD verbs
(getall, get-one, set, add, remove, …), not a separate "system-only" range.

`0xFE0003` is a second "not implemented" (webfig `getErrorDescription`). On `add`, `remove` or `move` either code
means the menu has no such verb — RouterOS 6's single-item `/interface/ovpn-server/server` answers `add` with
`0xFE0003` — and the connection raises `TikNoSuchCommandException`, as the binary API's *no such command* does. On
a read it is not translated: there it means the client sent the wrong command for the window kind
(`WinboxNativeConnection.TranslateM2Error`).

---

## 10. Native CRUD command catalog (from webfig `master.js`)

**Source of truth = the webfig client script** `master-<hash>.js`, served by the router at
`/webfig/` (the hash changes per RouterOS build, so fetch it from the router under test rather than
reusing a saved filename; the `winbox-native-dev` skill has the routes). It is the only non-crypto
webfig script, and it implements the M2 protocol in JS over HTTP `/jsproxy`. Functions
`msg2buffer`/`buffer2msg` (serialization), `ObjectMap.getall/fetch/setObject` (CRUD), `subscribe`
(push model) are the relevant entry points.

### Complete command catalog (`uff0007`, from webfig)
| cmd | constant | meaning | request fields | reply |
|---|---|---|---|---|
| `0xfe0004` | getallcmd | **list all** | `ufe000c`=flags, `ufe0018`=maxobjs (a cap, §29), paging `ufe0003` **and/or** `mfe0015` (echoed back as received) | `Mfe0002` records, `ufe0019` count, `ufe0003` and/or `mfe0015` cont. token |
| `0xfe0002` | — | **get one** | `ufe0001`=.id | record (in `Mfe0002` or top-level) |
| `0xfe0003` | setcmd(map) | **set/change** | `ufe0001`=.id + changed fields | status |
| `0xfe0005` | — | **add** | fields (no .id); optional `ufe0005`=next-id places the row before that record (API `place-before`) | `ufe0001`=new .id |
| `0xfe0006` | — | **remove** | `ufe0001`=.id | status |
| `0xfe0007` | — | **move** (ordered) | `ufe0001`=.id, `ufe0005`=next-id | |
| `0xfe000d` | getcmd | get singleton | `ufe000c`=flags | record |
| `0xfe000e` | setcmd(holder) | set singleton | fields | |
| `0xfe0008` | — | setup/wizard step | `mfe000f`=obj, `ufe000e`=page | |
| `0xfe0012` | — | **subscribe** (push) | path in `Uff0001` | async push key `Uff0002`=path |
| `0xfe0013` | — | unsubscribe | | |

**`add` in place.** Webfig's add never carries a position (`ObjectMap.setObject` sends the fields only). The
router nonetheless honours the next-id key on an add: `ufe0005`=*N creates the row immediately before *N, exactly as the API's
`add place-before=*N` does (7.24, `/ip/firewall/mangle` and `/filter`). That is how the native transport
maps `place-before`; an anchor that does not resolve is refused as `no such item` rather than appended. A
dynamic row as the anchor is accepted by the add but refused by a move (`0xFE0006 'cannot move builtin'`),
the same inconsistency the API shows. A `move` of several rows (`numbers=*a,*b`) is one move request per row
(§25.5).

`.jg` doesn't list these commands for a `type:'map'` window because they are the **generic
defaults** — the numbers only show up in `.jg` when a window overrides one of them.

### Key system fields (writeId: 3B key LE + 1B type in the top byte)
- `Uff0001` (u32[]) = **SYS_TO** = path `[20,0]`. **Uppercase U = array!**
- `uff0007` (u32) = **SYS_CMD**.  `Sff001c` = trace (webfig, can be omitted).
- `Uff0002` (u32[]) = SYS_FROM (in a push notification = which subscription).
- `uff0008` = error code, `sff0009` = error string.
- `ufe0001` = **.id** (record handle).  `ufe000c` = getall/get **flags**: webfig sends `0x10000005` (without it
  the handler returns no rows) OR-ed with the window's `refetchonopen` and `refreshfilter`, on getall and
  get-singleton alike. The window's bits decide which fields the read carries (§35.1).
- `ufe0018` = maxobjs — a row **cap**, not a page size; the router picks the page size and ignores
  this for it (§29).  `ufe0003` = getall continuation token.  `ufe0019` = count.
- `Mfe0002` = **records** (message-array, wire type `0xA8`).  `ufe0005` = next-id (ordered).
- `ufe0013` = removed flag.  `mfe001d` = default config (`setDefaultConf` cmd `0xfe0004`+`ufe000c=0x20000000`).

### Field-key convention (from `.jg` id + webfig)
- **comment = `sfe0009`** = string key **`0xFE0009`** (webfig `types.comment.get/put`). Confirmed live.
- Name = `s10006` (0x10006).  .id = `ufe0001` (0xFE0001).  type = `u10001`.
- Type-byte = `(ftype<<3)|sizeFlags`; ftype 5=message, 21=message[]; flags short=0x01 long=0x02;
  length/count: short=1B, normal=2B, long=4B (webfig `readLen`). Full ftype table: §23.2.

### Wire-format detail (from `msg2buffer`)
- An M2 message = `'M2'` + fields. A sub-message (message/message-array element) ALSO carries an `'M2'` prefix.
- Field header (4B): `[key_lo][key_mid][key_hi][typeByte]` — 24-bit LE key, type+flags in the top byte.
- message-array (0xA8): `[2B count][ (2B elemLen + M2-submsg) × count ]`.

### Edit = "modify everything, save"
webfig's `setObject` sends the ENTIRE object (`update(req,obj._exportObj||obj)`) + cmd `0xfe0003` +
`ufe0001`=.id. In practice, sending .id plus only the changed fields is enough (verified live: setting only `sfe0009`).

### Live verification (router 7.21.4, `WinboxNativeGetallTest.cs`)
- `Native_GetAllInterfaces` — `[20,0]` getall → names **match the API** (`CollectionAssert`).
- `Native_GetAllIpAddresses` — `[20,1]` getall → 1 record (generic across tables).
- `Native_SetAndRestoreEther1Comment` — get-one ether1 (.id=2, `sfe0009`="My comment" = API),
  set `sfe0009`="native-m2-ok" → API confirms the change → restore → API confirms. `status=0`.

---

## 20. Streaming monitors are client-side polling, not a server push

A `.jg` window of `type:'query'` (torch, ip-scan, ping, traceroute, profile) or `type:'action'`
with a `pollcmd` (bandwidth-test, cable-test, ping actions) drives **continuous/streamed
monitoring**: instead of one getall, the caller repeatedly asks the router for the next batch of
rows. Ground truth is webfig `master.js` (`ObjectQuery`, `ObjectAction`, `ObjectMap.getall`): the
**client re-polls on a timer** over the normal synchronous request/reply channel — the router never
pushes a monitor row unsolicited. No async server-push reader or dispatch on subscription-id is
needed; a worker thread doing start → poll → cancel over the existing M2 session is sufficient.
(`subscribe`/`0xFE0012`, described in §10, is a real but separate mechanism for config-table
change push — not used for monitor windows.)

### `.jg` window → cmd triple (all SYS_CMD `uff0007` on `Uff0001`=path)
| `.jg` field | meaning | example |
|---|---|---|
| `startcmd:N` | starts the monitor → reply carries **`ufe0001`=id** (session handle) | Torch [45,5] `startcmd:1`, IP Scan [101,1] `startcmd:1` |
| `getallcmd:N` (query) / `pollcmd:N` (action) | one poll pass; default getall = `0xfe0004` | Monitor Slaves `getallcmd:0xFE0010`, Bandwidth Test `pollcmd:1` |
| `cancelcmd:N` | stops the monitor (`ufe0001`=id) | Torch `cancelcmd:2`, system-level `0xFE0011`=16646161 |
| `autorefresh:ms` | re-poll interval (typically 1000) | |
| `request:[…]` | input parameters (Interface enm, Address Range network, …) | |
| `c:[…]` | result columns (rows decode like a normal getall — `Mfe0002`) | |

The system-level monitor triple (windows without their own numbers): `0xFE000F`=start, `0xFE0010`=poll/getall,
`0xFE0011`=cancel. Sentinel `0xFFFFFFFF` = "no cmd" (`startcmd==0xffffffff && autorefresh==null`
⇒ the window is actually just a one-shot getall, not a stream).

### Model A — `ObjectQuery` (`type:'query'`: torch, ip-scan, ping, traceroute, profile)
1. **start**: `post({…request, Uff0001=path, uff0007=startcmd})` → reply `ufe0001` = **id**.
2. **poll loop**: `map.getall(id)` = `post({Uff0001=path, uff0007=getallcmd||0xfe0004, ufe000c=0x10000005,
   ufe0018=maxobjs, ufe0001=id})`. Rows in `rep.Mfe0002` (same decoding as an ordinary getall!), keyed by
   `obj.ufe0001`. **Pagination within a pass**: `rep.ufe0003` (continuation token) / `rep.mfe0015` → re-post
   with that token. **End of pass**: `rep.uff0008===0xfe0004` (ObjectNonexistent). Once a pass completes, a
   timer waits `autorefresh` ms → next pass.
3. **stop**: `post({Uff0001=path, uff0007=cancelcmd, ufe0001=id})`.

### Model B — `ObjectAction` (`type:'action'` + `pollcmd`: bandwidth-test, cable-test, ping actions)
1. **start**: `post({…request, Uff0001=path, uff0007=startcmd})` → reply `ufe0001`=id, `started=true`.
2. **fetch (poll)**: `post({Uff0001=path, uff0007=pollcmd, ufe0001=id})` → reply = **a single status record**
   (`update(rep)`, not a row map). Timer `autorefresh` → next fetch.
3. **stop**: `post({Uff0001=path, uff0007=cancelcmd, ufe0001=id})`.

Difference A↔B: A returns a **row map** (Mfe0002) per pass; B returns **one status** per poll.

### Shared stop conditions
- **`bfe000b`** (key `0xFE000B`, bool) = "**finished/done**" → ends the stream (the router signals completion,
  e.g. traceroute reached its target). webfig: `if(rep.bfe000b){this.stop();return;}`.
- The caller unsubscribes (unlisten) → cancel. An error (other than the `0xFE0004` terminator) → stop.

### Implementation model
```
id = Post(startcmd, requestFields).ufe0001
while (!cancelled):
    do:  rep = Post(pollOrGetallCmd, id, continuationToken?)
         emit rows(rep.Mfe0002)         // Model A; Model B = emit single rep
         token = rep.ufe0003            // pagination within pass
    while (token != null && rep.uff0008 != 0xFE0004)
    if (rep.bfe000b) break
    sleep(autorefresh)
Post(cancelcmd, id)
```
This maps 1:1 onto tik4net's `ExecuteWithCallbackAsync(onRow, cancellationToken)` — the cancel command is what
cancelling the token sends, and the task ends once it has been answered — and the
`TikConnectionCapability.Listen` capability.

### Runtime architecture
`RunMonitorAsync` dispatches by verb:
- `listen` → **poll+diff** (`ListenLoop`): getall every 1s, diff by `.id` using a signature over
  **config fields only** (`RowSignature` skips ro:1 counters — `ReadOnlyFieldNames` from `.jg`), a
  deleted `.id` becomes a synthetic `.dead=true` record (O/R `LoadListenWithCallbackAsync` → onDeleted). webfig
  does the same thing (it polls config tables).
- `print`/`getall` → **async list** (`AsyncListOnce`): runs `RunPrint` off-thread, emits rows, done.
- otherwise → **streaming monitor** (`MonitorLoop`): the spec comes from `WinboxJgCatalog.GetMonitorByHandler`,
  start/poll/cancel via `WinboxNativeM2Operations.{Start,Poll,Cancel}Monitor` (poll is
  `PollMonitorRound`, one request/reply round per call — see §21 for why a pass is not bounded by a
  fixed round count). Request fields are encoded **in the worker** (not synchronously) → a resolve
  failure (e.g. a nonexistent interface) faults the run's task like the API does, rather than throwing
  synchronously.
- **Close/Cancel during a monitor is graceful**: `MonitorStopping` (`CancelRequested || !IsOpened`) swallows the error.

Monitor id is **uint** everywhere — a session handle can exceed `int.MaxValue` (Profile echoes
`0xFFFFFFFD`) — carried via `M2Message.SessionIdField(uint)`. Monitor support is opt-in
(`ITikMonitorTransport`, `tik4net/Connection/TikMonitorHandle.cs`) rather than living in the
neutral `TikCommandConnectionBase`; `TikGenericCommand`'s callback execute routes through
`is ITikMonitorTransport` and reports `NotSupported` otherwise. `WinboxNativeConnection` implements
it (`Capabilities = Crud | Listen`); the CLI transports do not.

`RunPrint` evaluates the native query-stack filters — the `?#|`/`?#&`/`?#!` postfix stack plus
`?<`/`?>` — rather than a naive AND.

**Field aliases**: `WinboxFieldResolver` (`ApiToJg`/`JgToApi`/`KeyToApi`/`KeyUiType`, keyed by
apiPath) ships stable text/key aliases the same way `WinboxHandlerMap.ShippedAlias` ships path
aliases. Only stable text/keys are shipped — types still come live from `.jg`.

**Ping** (`/ping` and `/tool/ping`→[22], query, start `0xFE000F`/cancel `0xFE0011`/poll `0xFE0004`):
- aliases: address→`ping-to`, count→`packet-count`, size→`packet-size`, min/avg/max-rtt; the reply's
  **host = key 0x1** (u32 ipaddr, unnamed in `.jg` → resolved via `KeyToApi`+`KeyUiType`).
- the running counts are keys the window does not name, paired against the API's rows (7.25): `0x69` sent,
  `0x6A` received, `0x67` packet-loss (the statusbar's unnamed percentage). A reply also carries its row index at
  `0xFE0001`, a bool at `0x10` (the key of RouterOS 6's 'Routing Table') and a number at `0x4`; the API prints none of
  them on 7.x, so none is decoded. On RouterOS 6 `0x4` is `Time`, in milliseconds (`time=1ms`).
- the responder is at `0x1` (IPv4), `0xE` (IPv6, FT_ADDR6) or `0x8` (a MAC: the reply to an ARP or MAC ping). An ARP reply
  has both `0x1`, the address pinged, and `0x8`, the MAC that answered, and the API's `host` is the MAC
  (`FieldAliasSet.PreferredKeys`). `0xE` is also the status text, and an unanswered IPv6 echo carries **both on the one
  key**: the parser files the second under a key qualified by its kind (`TypedKey.Address6`, `TypedKey.Text`). Measured on 6.49.21, 7.21.5
  and 7.25.3.
- `time` (`0x7`) and min/avg/max (`0x64`–`0x66`) are microseconds on the wire, and the API prints them as a
  compact duration down to the microsecond: `135` is `135us`, `105488` is `105ms488us` (7.25). Min/Avg/Max are
  `fixedpoint scale:1000 postfix:'ms'`; `Time` is an `enm` (`4294967295` = `timeout`) whose element child is that
  fixedpoint, so its scale comes from the child (`WinboxJgField.ElementScale`). A timed-out echo carries no `0x7`
  and reads `status=timeout`, as on the API.
- the request's inputs under the API's names: `do-not-fragment` → `dont-fragment` (`b4`); `interval` is `u2`, which
  RouterOS 6's window labels `Timeout`. RouterOS 7's Ping and Traceroute windows have no Interface and no VRF: their
  target allows both (`46viDm` / `46viD` on 7.21.5, `46v%Dm` for ping on 7.25.3), so `interface=ether1 vrf=main` is
  written into it as `192.0.2.1%ether1@main` (`WinboxNativeMonitor.WithQualifiedTarget`); the API takes that spelling
  too on 7.x and refuses it on 6.x. RouterOS 6's windows have an Interface and a Routing Table of their own. No
  version's Traceroute window has `do-not-fragment`, so it is refused there as an unknown parameter.
- on RouterOS 7 the address rides as the `addr` composite described in §23.1 (nested message under key `0x16`,
  IPv4 on sub-key `0xFEFF20`). RouterOS 6's target is a `union` with a key per family (`u1`, `ae`, `r8`); it takes no host
  name, which WinBox resolves itself (`resolvaddr:1`), so a name is refused there. Request fields go through even for `ro:1` (`allowReadOnly`).

**Traceroute** (`/tool/traceroute`→[26], query, the same command triple): the window's output columns reuse the ids
of its request inputs — `Sent` is `uf` (`Count`), `Avg.` `u10` (`Max Hops`), `Last` `u3` (`Timeout`), and `Std. Dev.`
`u13` sits on the key of `Traceroute To` (`m13`) — so a hop is decoded through `KeyToApi` + synthetic fields to the
API's `sent`, `last`, `avg`, `std-dev`; the request still encodes `count`, `max-hops`, `timeout`. The readings are
tenths of a millisecond (`fixedpoint scale:10`), which the API prints as a bare decimal (`last=0.1`); `Last` is an
`enm` (`4294967295` = `timeout`) over that fixedpoint, `Avg.`–`Std. Dev.` sit under an `opt` flag at `0x14` (7.25).
The hop's row index (`0xFE0001`) is not printed. The trace's error is at `0x16`, which the window does not name: the
API prints `error=Too many hops` on every hop once the trace knows it and nothing before, and `0x16` is there exactly
then (a udp trace with `max-hops=2`: round 1 none, round 2 on both hops); `0x17`, the statusbar's `s17`, carries the
same text but is on every round, `""` before, so it is not decoded. The API's `.section` (the round) has no key. Both
transports send the last round twice, the second time as the command ends. The window holds the latest round of each hop, so a monitor that polls it once per autorefresh sees a round only
if a poll falls inside it: over MAC a round is now and then never sampled (`sent` 1, 2, 3, 5), where the API sends
every round.

A **`/tool/torch`** flow has GUI captions too, and shares keys with its request: protocol `0x9`, source port `0xA` (the
request's `Port`), destination port `0xB`, rates `0xE`/`0xF`, packet rates `0x10`/`0x11`. They are read as the API's
`ip-protocol`, `src-port`, `dst-port`, `tx`, `rx`, `tx-packets`, `rx-packets`; a flow without ports has neither port key.
An IPv6 flow's addresses are at `0x12`/`0x14`, the keys of `Src./Dst. Address6`, and the API has one `src-address` /
`dst-address` for both families. The window names few protocols (58 is `icmpv6` on the API and nothing there), so the API's
names are shipped. A port is read as the bare number, a `TikServicePort` with no name: the API adds the name of a port it knows (`5678 (discovery)`), but
the window's list is another one: it has `ircu` for a 6667 the API prints bare, and calls 3986 `winbox` and 3987
`winbox-tls`, which the router calls `winbox-old` and `winbox-old-tls` (`8291 (winbox)`, `3986 (winbox-old)`,
`3987 (winbox-old-tls)` in an API torch of connections to each). Those two members are renamed by number
(`EnumMembersByNumber`), so a `port=winbox` filter is 8291 as on the API.

RouterOS 6.49's Torch window has no `opt` wrappers: a *Collect* grid holds one bool per column, labelled with a trailing
space (`Src. Address `, `b64`), and each filter field is shown only while its bool is on (`on:'src'`, a condition on that
bool). The keys are 7.x's present flags. Both labels normalize to the same name, so the loader takes the bool as the
field's present flag (`PairCollectCheckboxes`), exactly as an `opt` is on 7.x; read as a field of its own it took the name,
and no filter but `ip-protocol` reached its key. No other window of the 6.49.21 or 7.x catalogs has that shape. The statusbar's totals (`0x18`-`0x1B`) arrive on the last flow of every poll and are not read: the API prints none (7.25.3).

**Interface `type` label**: `.jg` type is a number (`0x10001`); the API string ("ether"/"loopback")
lives in the record at **`0x1001E`** (verified live + cross-checked against the API). `/interface`
alias: `0x1001E`→`type`, `0x10001`→`type-id`. On an enslaved interface `0x1001E` holds the master's id instead,
and the row is named by its type id: every row carrying both keys pairs an id with its name
(`WinboxJgField.KindIdKey`), learned over the whole answer before any row is decoded — ether2 in a bridge carries
`0x1001E=1840` beside `0x10001=1`, and ether1's `0x10001=1` beside `"ether"` names it (7.24.4). A type id no
row has named stays unnamed: the API's word (`ether`, `bond`, `wg`) is not the subtype window's title, so it is
never guessed.

**Two `M2Message` classes exist** in the solution: the library one
(`tik4net/Winbox/M2Message.cs`, which has `MessageSys`) and a separate one in the integration test
project (`tik4net.integrationtests/Protocols/_Shared/M2Message.cs`, which does not) — don't confuse
them when tracing.

---

## 21. A query-window poll returns one record and blocks until the next exists

A `type:'query'` window **has no `pollcmd`** (verified across the entire catalog: 18 plugins / 805
windows — no query window carries a pollcmd, only `action` windows have one). So a poll is just an
ordinary `getall` on the monitor id, and its reply shape is:

> The router replies with **one record plus a continuation token** (`ufe0003`), and requesting the
> next continuation **BLOCKS until another record exists**. The final reply carries `bfe000b`
> (Finished) and no further token.

Measured live, `/ping` = handler `[22]`, `count=30`:

```
REQ  cmd=0xFE000F (start)  0x16={0xFEFF20=127.0.0.1}  0x11=30      → reply ufe0001=2  (monitor id)
REQ  cmd=0xFE0004 (getall) ufe0001=2 ufe000c=flags                → 1 record (seq 0) + ufe0003=1
REQ  cmd=0xFE0004          ufe0001=2 ufe000c=flags ufe0003=1      → …+1000 ms… 1 record (seq 1) + ufe0003=2
…
count=3: the third reply carries bfe000b=True and no further token → end
```

`PollMonitorRound` therefore does a single request/reply round; the pass itself is driven by
`MonitorLoop`, which owns the cancel handle and the emit. `continuation != null` ⇒ go straight to
the next round (no sleep), `Finished` ⇒ done, end of pass without `Finished` ⇒ wait `autorefresh`
and start a new pass (that's the model for snapshot windows like Torch/Scan). There is no time or
round cap on a pass — a pass ends only on what the router says, or on cancel. The gate is held
**per round**, not per pass, so a 30-second monitor doesn't block CRUD.

A fixed round or time budget on the poll loop reproduces a specific silent failure: on a long pass
the budget expires before the router does, the continuation cursor is discarded, and the next poll
sends a token-less `getall` — to which the router replies `uff0008=0xFE0004` (ObjectNonexistent,
its normal "no more rows" signal). The monitor then ends quietly with a handful of rows and no
error, indistinguishable from a short command that finished on its own.

**Two shapes of query window** — both are `type:'query'` and only distinguishable at runtime:
- **stream** (ping, traceroute, profile): the pass runs for a long time, ending in `Finished`.
- **snapshot** (torch, scan, ip-scan): the pass completes immediately, `Finished` never arrives, and it
  repeats every `autorefresh`.

`action` windows (`pollcmd`) remain unchanged: one reply = one status record, and continuation is
deliberately not tracked for them (webfig's `ObjectAction` doesn't either).

---

## 22. A monitor window has rows only during a monitor cycle, not from a plain getall

A monitor window (`.jg` `type:'query'`, or `action`+`pollcmd`) **is not a table**: its rows only
come into existence once a client runs the start → poll → cancel cycle. A synchronous read
therefore cannot be answered with an ordinary getall on the window's handler — the router replies
with no records and no error, which reads as an empty result rather than a wrong request.
`RunMonitorWindowSync` runs the cycle on the calling thread and returns whatever it produced:

- **until the router sets Finished** — for a self-terminating command (`ping count=N`, see §23.4),
- **or until the first pass ends** — for a continuous window, whose pass *is* a single snapshot.

This is the same rule CLI transports get from the `once`/`count=1` modifier, and it matches what the
binary API returns for the same command.

**`once` is never sent over M2.** RouterOS needs it because a monitor otherwise runs forever both over
the API and in the terminal. A WinBox window has no such input — "a single reading" is decided by the
client — and attempting to encode it results in a `WinboxFieldResolutionException` on a field the
caller never meant as data (`IsMonitorSnapshotModifier`).

A read of a continuous window (`/tool/torch`, `ExecuteList`) is its first pass, the snapshot. Under
`ExecuteListUntilDone(timeout)` the window is polled pass after pass until the caller's timeout cancels it
(`TikCommandAbortException`, the window closed with its `cancelcmd`), as the binary API reads a torch until the
timeout ends it. A self-terminating command with no bound (`/ping` without `count`) runs until something stops it;
a plain synchronous read is bounded by `ReceiveTimeout` and ends in a `TikConnectionReceiveTimeoutException`
instead of holding the thread forever.

## 23. `addr` is a compound field, and IPv6 rides as its own ftype

### 23.1 `addr` is a compound — each address shape has its own sub-key

`master*.js` (`types.addr.fromstr`) tries the shapes in this order, gated by the `allow` mask from `.jg`. The encoder tries
a MAC written in full before the DNS name, which would take any text: ping's mask has both (`46v%Dm`), and a MAC sent as a
name is answered `resolve failed` (7.25.3).

| shape | sub-key | wire | `allow` |
|---|---|---|---|
| IPv4 | `0xFEFF20` | u32 (octet-LSB) | `4` |
| IPv6 | `0xFEFF21` | **FT_ADDR6** | `6` |
| DNS name | `0xFEFF26` | string (the **entire** input, not just the part before a separator) | `D` |
| route distinguisher | `0xFEFF27` | string | `R` |
| MAC | `0xFEFF2F` | raw 6 B | `m` |
| `/len` | `0xFEFF25` | u32 | `/` |
| `%iface` / `@vrf` | `0xFEFF22` / `0xFEFF23` | u32 (id from the dropdown) | `i` / `v` |

Sending anything other than IPv4 as a bare string on the field's own key is silently ignored by the
router — the field behaves as if it never arrived, which surfaces as a router complaint about the
*value* ("no address was specified") rather than about the shape of the request. `%iface`/`@vrf` are
rejected loudly by the codec (`WinboxFieldResolutionException`) rather than guessed — there is
currently no way to tell a DNS name apart from a dropdown selection, and dropping the qualifier
would address something else entirely.

### 23.1a Reading an `addr`: `%iface` can be the whole value, and `0xFEFF1F` is only a tag

A record's `addr` carries `0xFEFF1F` alongside the shape sub-keys — a numeric tag for which shape is in
force (`1` = IPv4, `2` = IPv6, `9` = an interface and nothing else). It is not a value; the sub-keys are.
A decoder that falls through to "render the nested message" therefore prints the tag: on 7.24 a connected
route's gateway came back as the literal `9`.

The `%iface` qualifier is not only a suffix. A field whose value is `{0xFEFF22=2, 0xFEFF1F=9}` has no
address at all — it IS the interface, which is what RouterOS prints for a connected route
(`gateway=ether1`). Where an address is also present the qualifier is a suffix as expected:
`{0xFEFF22=2, 0xFEFF1F=1, 0xFEFF20=…}` is `192.168.88.236%ether1`. Either way the id names a row of the
generic interface table `[20,0]` and resolves through the same reference cache a dynamic `enm` uses.

### 23.2 The IPv6 field is `FT_ADDR6` (type byte `0x18`), not `raw`

The ftype table from `master*.js` (`msg2buffer`), where the type byte = `ftype << 3 | size-flags`:

| ftype | 0 | 1 | 2 | **3** | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| scalar | bool `0x00` | u32 `0x08` | u64 `0x10` | **addr6 `0x18`** | string `0x20` | message `0x28` | raw `0x30` |
| array (+16) | `0x80` | `0x88` | `0x90` | `0x98` | `0xA0` | `0xA8` | `0xB0` |

`FT_ADDR6` is **16 bytes with no length prefix** — the only variable-width-looking type that lacks one.
Sending IPv6 as `raw` puts a length byte where the address's first byte belongs, so the router ignores
the field.

**Every ftype must have a case in the walker (`M2Message.Walk`, through `SkipTypeBytes`' length rule).** A
type byte no ftype covers has an unknown length, so the walk stops there and nothing after it is reported —
stepping over it as if it had no value would read the value's bytes as the next key+type and scramble the rest
of the message into nonsense keys, silently. An empty-looking `0x1=[{}]` on traceroute was exactly this: a hop
is `union{ip6addr a1 allowipv4, string s2}` inside a `multi`, and its 16 bytes were skipped as zero.

**`ParseAllFields` decodes by the same rule**: by ftype, with every length and count read under the type's size
flags (short = 1 byte, normal = 2, long = 4). So every type byte the walker steps over is decoded — every size
class of a string, raw and array, and `bool[]` — and a raw longer than 255 bytes (the RSA key blob at key `0x2`
of `/user/ssh-keys`, 279 bytes for a 2048-bit key on 7.25) is its hex like any other raw.

### 23.3 `/interface/monitor-traffic` is live fields on the interface list window, not a monitor window

Across the entire catalog (18 plugins) there is no monitor window for traffic at all. WinBox shows
throughput as live columns on the interface list, which a normal `getall` with the stats bit
returns directly:

| API name | key | `.jg` label | ftype |
|---|---|---|---|
| `rx-bits-per-second` | `0x100D3` | `Rx` | bigbitrate |
| `tx-bits-per-second` | `0x100D4` | `Tx` | bigbitrate |
| `rx-packets-per-second` | `0x100CB` | `Rx Packet` | decimal p/s |
| `tx-packets-per-second` | `0x100CD` | `Tx Packet` | decimal p/s |
| `rx-byte` | `0x100FC` | `Rx Bytes` | bigbytes |
| `rx-packet` | `0x100FE` | `Rx Packets` | bigdecimal |

Two different `.jg` labels ("Rx" the live rate, "Rx Bytes" the counter) collide under a label-based
lookup, so the entire traffic block is mapped **by key**
(`ShippedFieldAliases["/interface"].KeyToApi`), and the alias set is inherited by subpaths
(`/interface/ethernet`, `/interface/monitor-traffic`) that read the same handler.

Verified: at the same moment, both API and native report **matching** `rx-bits/s=3584, rx-pkt/s=3`.

### 23.4 A self-terminating monitor must wait for Finished

A pass that ends without `Finished` means "this is a snapshot" for a continuous window, but means
"still working" for `ping`/`traceroute`. A traceroute to an unreachable address publishes a longer
table each second: the first pass = 1 hop. So for self-terminating commands
(`TikMonitorVerbs.SelfTerminating`), a synchronous read keeps polling until the router says Finished —
20 rows in 5.2 s, the same shape as over the API — bounded by `ReceiveTimeout`.

## 24. A `range:1` network field stores start+end, and an `opt` field needs its flag

### 24.1 The sibling key is the range END, not a netmask

Every firewall address field is declared in `roteros.jg` as an `opt` → `not` → `network` with
`range:1`:

```js
{name:'Src. Address',type:'opt',id:'b1a2',c:[
  {type:'not',id:'bc8',c:[{type:'network',id:'u32',maskid:'u33',range:1}]}]}
```

`range:1` means the `maskid` sibling carries the **last address of the range**, not a netmask. Read
live from the router (`0x32` = start, `0x33` = end):

| stored value | `0x32` | `0x33` | what the API prints |
|---|---|---|---|
| `192.0.2.74` | 192.0.2.74 | 192.0.2.74 | `192.0.2.74` |
| `192.0.2.0/24` | 192.0.2.0 | 192.0.2.255 | `192.0.2.0/24` |
| `192.0.2.10-192.0.2.20` | 192.0.2.10 | 192.0.2.20 | `192.0.2.10-192.0.2.20` |
| `192.0.2.0-192.0.2.3` | 192.0.2.0 | 192.0.2.3 | **`192.0.2.0/30`** |

So RouterOS picks the rendering from the **span**, not from how the value was entered: `start == end`
is a bare host (never `/32`), an aligned power-of-two block is CIDR, anything else is `a-b`. That rule
is `WinboxValueFormat.FormatV4Range` / `TryParseV4Range`, and matching it exactly is what makes the
record read identically over native and over every other transport.

A value that is not IPv4 is refused before anything is sent ("invalid value for argument src-address", a
`TikCommandTrapException` as over the API), on this field and on every `ipaddr` / `network` field with no other
address family. The router does not refuse it: text on the `u32` key is stored, and the rule then prints
`src-address=""` (7.25). A `union` field gives its other families their turn instead.

### 24.2 The catalog must copy `range` when it flattens `opt`/`not`

`WinboxJgCatalog.AddOptionField` — which drills through `opt`/`not` wrappers to the value leaf —
copies `ro`, `maskid`, `allow` and the enum map from the wrapped field, and must also copy `range`.
Without it `IsRange` is false and the end address goes through the netmask path instead
(`MaskToPrefix`, which counts set bits) — silently producing the wrong prefix for any wrapped range
field, since the catalog has two places that build a field and any attribute the wrapped path
forgets is absent only for wrapped fields, not for unwrapped ones.

### 24.3 An `opt` field is ignored unless its flag is sent — and cleared by the same flag

`EncodeField` must emit the `opt`/`not` bools **before** the typed switch, not after: `network`,
`ipaddr`, `macaddr` and `addr` all `return` from inside the switch, so a flag emitted afterward never
goes out. Without the flag the router discards the field entirely — `/ip/firewall/filter/add
src-address=203.0.113.5` sent without the `opt` bool creates a rule with no `src-address` at all,
one that matches every source address, and the write reports success.

The same bool clears the field: an empty value emits `opt=false`. It has to travel **alongside** the
cleared value rather than replacing it — a string field is cleared by writing it empty, and sending
only the flag makes `unset` report a success that changed nothing. For a typed field whose branch
sends nothing for an empty value, that bool is the whole write, and without it a mapper-level `unset`
of an optional field produces an empty M2 message that `unset` refuses as naming no field.

**Coverage:** `VerbMatrixTest.CrossTransport_AddressValues_MatchTheBinaryApi` compares all three forms
against the binary API on whatever transport is under test; the rendering rule and the flattening are
pinned router-free by `WinboxAddressRangeTests` and `WinboxJgFieldFlagTests`.

---

## 25. An action's arguments are attributed to the action, not just its handler

### 25.1 An action invocation must send the caller's fields

`DispatchActionVerb` invokes the `.jg` SYS_CMD with the caller's fields, not `fields: null`. An
argument-less request is not a no-op: the router applies its own defaults for every field the caller
didn't send. On the wire (7.23.2), a `generate-key name=X key-size=2048` request that reached the
router without arguments got back a reply row carrying `0x1=1024` — the router's default key size —
while still reporting success.

### 25.2 An action's arguments are resolved against the action, not the handler's record map

`secure.jg` declares the IPsec 'Keys' window `[85,5]` as a record list **and** three global `doit`s
on the same handler:

```js
{name:'IPsec Key',title:'Keys',type:'map',path:[ 85,5 ],c:[
  {name:'Name',type:'string',id:'sfe0010',min:1},
  {name:'Key Size',type:'number',id:'u1',ro:1},                       // list COLUMN, read-only
  {name:'Generate Key',type:'doit',cmd:1,global:1,c:[
    {name:'Name',type:'string',id:'sfe0010',min:1},
    {name:'Key Size',type:'enm',id:'u1',                              // ARGUMENT, writable
     values:{type:'static',map:{1024:'1024',2048:'2048',4096:'4096'}}}]}]}
```

Both are labelled 'Key Size'. A handler-wide field map keyed by label can only keep one of them —
first label wins — so a read-only column shadows a writable argument sharing its name, and because
`EncodeField` refuses read-only fields, the argument cannot be sent even once 25.1 is fixed.

An action's fields are therefore attributed to the **action** as well as to its handler
(`WinboxJgCatalog.GetActionFields`), and an invocation resolves against handler → window → action,
the action having the last word (`WinboxFieldResolver`, `WinboxNativeConnection.MakeResolver` with the action label).
The handler map keeps exactly the content it had — that map is what a `getall` row decodes against,
where the column really is the right answer, and it is also the only map a standalone action window
(Wake on LAN `[82]`, whose handler backs no list) ever had.

**Coverage:** `IpsecKeyTest.GenerateAndDeleteIpsecKeyWillNotFail` asserts the name and the 2048-bit
size on whatever transport is under test; the catalog scoping and the encode are pinned router-free by
`WinboxJgActionFieldTests`.

### 25.3 Reboot and shutdown answer before the router goes down

`/system/reboot` and `/system/shutdown` are actions on the system handler `[24]`, cmd 5 and cmd 6
(`WinboxHandlerMap`). The router answers the request with a reply frame before it closes the socket, so the
command reads as a success like any other action:

```
>> M2 0xFF0001=u32[]:[24] 0xFF0002=u32[]:[0,8] 0xFF0005=bool:True 0xFF0006=u8:1 0xFF0007=u32:5
<< M2 0xFF0001=u32[]:[0,8] 0xFF0002=u32[]:[24] 0xFF001C=str[]:[msg-proxy-7.25.3] 0xFF0003=u8:2 0xFF0006=u8:1
```

Measured on 7.25.3 (2026-12-13), the reboot through the library: the reply came at once, the router was unreachable a
second later and answered again after about 20 s.

### 25.3b Backup save is the Files window's doit

`/system/backup/save` has no window of its own. WinBox saves a backup from Files ▸ Backup, a hidden `doit` in the Files
group on handler `[67]`: cmd 1, titled `Backup Config` on 7.x and `Backup` on 6.49.21, beside `Restore` (cmd 2) on the
same handler. Its arguments are labelled with the API's names — `Name` `s1`, `Password` `s2` (secret), `Encryption`
`u5` (enum `aes-sha256`, `rc4`), `Don't Encrypt` `b3` — so they resolve without a field alias. The catalog derives the
label path `/files/backup-config` (`/files/backup` on 6.49) and registers the action under its title.

Neither the path nor the verb names it, so both are shipped: `WinboxHandlerMap.ShippedAlias` maps `/system/backup` to
`/files/backup-config`, with `OlderCatalogAlias` falling back to `/files/backup`, and `WinboxHandlerMap.ActionVerbAlias`
maps `/system/backup/save` to the action labels `backup-config`, `backup`. `load` has no alias: it would be `Restore`,
which restores and reboots, so it stays refused rather than reached by a near miss. Measured 2026-12-15: a save with a
name, and with a name and a password, writes `<name>.backup` on 7.25.3 and on 6.49.21 alike (the API's own file sizes);
`WinboxBackupSaveTests` pins the request router-free on both catalogs.

### 25.4 The record an action runs on is the request's `.id`, named by `number` or `numbers`

An action on a record (`Run Script`, cmd 1 on `/system/script` `[48,101]`) carries its target as the request's
`.id` (`0xFE0001`), beside the action's arguments. M2 has no other way to name the row: the router answers a
`number` field with `unknown parameter number`, because it is not a field of the window or of the action.

The binary API names the target with a parameter whose spelling is per command: `number` on a command that takes
one row (`/system/script/run`), `numbers` on one that takes several (`/interface/ethernet/reset-counters`). Each
refuses the other's spelling (`unknown parameter numbers` / `unknown parameter number`). Measured on 7.25.3, the
value is read as:

| Value | Names | API, `run number=…` with rows `*2 "1"`, `*3 "t4n"` |
|---|---|---|
| `*HEX` | that handle | `*2` → runs `*2` |
| decimal | the row at that position in print order, counted from 0 — even when another row is **named** that number | `1` → runs `*3`, not the row named `1` |
| anything else | the row of that name | `t4n` → runs `*3` |
| a position past the end, an unknown name | nothing — trap `no such item` | `5`, `nosuch` |

`numbers` reads the same way: `/system/script/remove numbers=1` over the same two rows removes `*3`.

The native transport resolves the selector client-side the same way and sends the result as the `.id`
(`WinboxNativeConnection.ResolveRecordTargetsAsync`); `.id` itself is used when no selector is given. A position
counts the rows this connection prints for the path, so a subtype path (`/interface/ethernet`) counts its own
rows. A selector that names no row is refused as `no such item` and no action is sent. A name the action declares
as its own field stays an argument. A list of rows is §25.5.

**Coverage:** `WinboxActionTargetSelectorTests` pins the reading router-free; `SystemScriptTest.RunByNumberParameterRunsTheScript`
runs `number=<name>` on whatever transport is under test.

### 25.5 `number` names one row, `numbers` a list, and M2 sends one request per row

**The rule.** `number` is the selector of a **single-item** command, one where several rows make no sense — `get`,
`edit`, `run`, `copy`, `scan`, … — and the API refuses a list under it. `numbers` is the selector of a **multi-select**
command — `set`, `remove`, `enable`/`disable`, `move`, `reset-counters`, … — and it takes a list.

**Where it can be read.** Only from the router's own grammar: `/console/inspect request=child path=<menu>,<command>`
lists the command's arguments, `number` or `numbers` among them, and CLI Tab completion offers the same name. Neither
the `.jg` catalog nor webfig marks it (below), which is why the native transport cannot apply it per command. A sweep of
every command on 7.25.3 (2026-12-14, 5149 commands, 2854 with a selector) bears the rule out:

| Spelling | Commands (count on 7.25.3) | A list |
|---|---|---|
| `number` | `get` (421), `edit` (331), and 49 other commands that can only work on one row: `/system/script/run`, `/file/copy`, `/file/head`, `/certificate/sign`, `/container/shell`, the wireless/wifi `scan`/`sniffer`/`spectral-*`, `/interface/wireguard/wg-export` … | refused — the router reads the whole value as one item: one that starts with `*` (`*1,*2`, `*1,*1`, `*1,name`) is `invalid internal item number`, any other (`a,b`, `0,1`, `a,*2`) is `no such item` |
| `numbers` | `set` (326), `remove` (320), `reset` (335), `comment` (253), `enable`/`disable` (242), `unset` (146), `move` (50), `monitor` (33), `reset-counters` (29), and the multi-row actions: `/ip/dhcp-client/renew`, `/interface/ethernet/blink`, `/container/start`, `/disk/format`, `/routing/bgp/session/clear` … | taken |

Three commands use the other spelling from their siblings with the same verb (`/container/restart`, `/update`, `/kill`
take `number`, `/app/restart`, `/app/update`, `/routing/stats/process/kill` take `numbers`), and
`/system/keymat-provider/qkd-get-key` takes both. `request=syntax` on the selector gives `ItemName` for both spellings,
so it says nothing more; CLI completion agrees with `inspect` (`run ` completes to `number=`, `reset-counters ` lists
`numbers` beside the row names).

**No `.jg` key predicts it.** `Run Script` (`number`) and `Renew`/`Release`/`Reset Counters` (`numbers`) are the same
`{name:…,type:'doit',cmd:N}` node; `global`, `nonglobal` and `icon` vary independently of the spelling, and webfig never
reads either word — it has no use for them, because it addresses a row by its `ufe0001` only. A native client therefore
cannot tell from the catalog whether an action takes one row or several.

**What the API does with a selector (7.25.3, rows the probe created).** `.id` is an alias of the command's own selector
— `run .id=*9` runs the script, `set .id=1` writes the row at position 1 — and when a command gives `.id` and `numbers`
the last one given wins. The value is one element or a comma-separated list, each element read as §25.4 reads a single
value (`numbers=0,t4n-q2,*7` writes all three). Every element is resolved first: one that names no row (`t4n-q0,nosuch`,
a position past the end) traps `no such item` and no row changes. A row named twice is written once. A range (`0-1`) is
`no such item`; an empty `numbers=` is accepted and changes nothing. `move numbers=m3,m1 destination=m0` moves each row,
in the given order, to just before the destination (`m3,m1,m0`); without a destination each goes to the end in turn.
A move stops at the first row the router refuses (`can not move object before itself`), leaving the rows before it moved.

**M2 has no request that names several rows.** A command over several rows is one M2 request per row, as webfig
sends it. webfig's list buttons loop over the selected rows and send one request each — Enable and Disable a `set`
(`0xfe0003`) of `bfe000a`, Remove a `remove` (`0xfe0006`), Move one `move` (`0xfe0007`) per row sorted by print order,
all with the row's own `ufe0001`; an action button sits on a record's form and invokes the doit with that one record's
`ufe0001`. Asked directly (7.25.3, `/ip/firewall/address-list` `[20,35]`, `/system/script` `[48,101]`):

| Request | Answer |
|---|---|
| `set` with `.id` as `u32[]` `[a,b]` (webfig's `Ufe0001` spelling), and with a one-element `u32[]` | `0xFE0004` object doesn't exist; nothing written |
| `set` with `.id` as the string `"*a,*b"` | `0xFE0004`; nothing written |
| `set` with two `u32` `.id` fields | success, **only `b` written** — the last field wins |
| `remove` with `.id` as `u32[]` `[b,c]` | `0xFE0004`; nothing removed |
| Run Script (cmd 1) with `.id` as `u32[]` `[a]` | `0xFE0004`; the script did not run |

webfig's own multi-row move (the Move button turns on a move mode; a drop on a row moves the selection) sorts the
selected rows by print order and sends each a `move` whose next-id is the row after the drop target — so the rows land
in **table order**, where the API's `move numbers=…` keeps the **caller's** order. That is read from the JS, not
watched on the wire; the transport follows the API. `Ufe0001` appears in webfig only as an alternative id form
`copyIdTags` carries through for records whose id is an array; it is not a selection. Only webfig's source has been
read: the WinBox desktop client's frames for a multi-row command have not been captured.

**The native transport** reads the selector the API's way (`WinboxRecordSelector`,
`WinboxNativeConnection.ResolveRecordTargetsAsync`): `.id`, `number` or `numbers`, the last one given; each element a
handle, a print position or a name; every element resolved before anything is sent, one that names no row refused as
`no such item` with nothing sent; duplicates dropped. It then sends one request per row
in the caller's order — `set`, `remove`, `enable`, `disable`, `comment`, `unset` (`WinboxNativeWriter.RunVerbAsync`)
and actions (`DispatchActionVerbAsync`, the arguments encoded once) — and `move` sends each row's move with the same
next-id, which gives the API's order. A failure stops the list there, as the API's move does. Measured on 7.25.3 with
five disabled rules in a chain of the probe's own, the same five moves over the API, WinboxNative and WinboxNativeMac
leave the same order after every step — `numbers=m3,m1 destination=m0` → `m3,m1,m0,m2,m4`; `numbers=m4,m0` →
`…,m4,m0` at the end; `.id=m0,m4 destination=m2` → `m3,m1,m0,m4,m2`; and `numbers=m1,m3 destination=m3` moves `m1`
before the router refuses `m3` (`can not move object before itself`, `0xFE0006` on native), on all three. A singleton window's
`.id` keeps its own meaning (§10, the holder id).

The caller's own spelling carries the rule, so native applies it without asking the router:

- **`number=<list>`** is refused before anything is sent, as the API refuses it, with the API's split: a value that
  starts with `*` is a `TikCommandTrapException` (`invalid internal item number`), any other a `TikNoSuchItemException`.
- **`numbers=<list>`** is one request per row.
- **`.id=<list>`** is one request per row too, on every command. Over the API `.id` is the command's own selector, so a
  single-item command refuses the list (`run .id=*a,*b` → `invalid internal item number`) — but which commands are
  single-item can only be read from the router's grammar, which native does not have. Native accepts the list rather
  than refuse it on the multi-select actions as well; on a single-item action (`run`) it runs each row where the API
  refuses. `numbers` on a single-item action is accepted the same way (§25.4), where the API answers `unknown parameter
  numbers`.

**Still unknown.** Whether a router-side failure in the middle of a `set`/`remove` list leaves the rows before it
written over the API, as `move` does — the probes failed only on resolution, which the router checks before it writes.

**Coverage:** `WinboxRecordSelectorListTests` pins the selector reading and the per-row requests router-free;
`SystemScriptTest.SetAndRemoveSeveralScriptsInOneCommand` writes and removes two scripts with one command each on
whatever transport is under test; the CLI transports send the list as a quoted `numbers=` (`findings-cli.md`,
*Naming the rows a command runs on*).

### 25.6 No window runs script text: `/execute`

WinBox native refuses `/execute` as an unmapped path (`TikPathNotMappedException`), so `ExecuteScript` and
`StartScript` do not run on it (7.25.3 and 6.49.21).

`/execute` takes script text and runs it, returning its output with `as-string` or a job id without. No window of the
7.25.3 or the 6.49.21 catalog takes script text to run: every `type:'script'` field in them (13 on 7.25.3, 9 on 6.49.21
— a script's `Source`, a scheduler's or a VRRP's `On Event`, a layer-7 `Regexp`, the `Note`, the console `History`) is
a stored setting of a record, never the argument of an action, and the one action that runs a script is the Scripts
window's `Run Script` (cmd 1 on `[48,101]`), by the stored script's `.id`. WinBox's terminal is the CLI transport
(`WinboxCli`), not an M2 window. A stored script can still be run natively, but its output is not returned on any
transport, so there is no way to the answer `/execute as-string` gives.

### 25.7 A file's `.id` is its name on RouterOS 7.21+

From 7.21 (changelog: "console - changed file id format") the API and the CLI print a `/file` row's `.id` as `**`
followed by base62 (`0-9A-Za-z`, most significant digit first) of the bytes of an M2 string field: the Name key
`0xFE0010` (`sfe0010`), its type byte and the name. The type is `0x21` with a one-byte length for a name up to 255
bytes, `0x20` with a two-byte little-endian length beyond.

```
autosupout.rif  →  10 00 FE 21 0E 61 75 74 6F … 66   →  **YHreAtYW0Rzfws6wJ5xXOmqd4
```

The M2 record still carries its numeric handle (`*8020015`), and neither id finds the other's row: the API answers
`?.id=*8020015` with nothing, and a name id is not a handle. RouterOS 6.49.21 prints the M2 handle on both. Measured
on 7.25.3 and 7.21.5 over 29 files, names of 5 to 301 bytes, in both directions (2026-12-22). No other path of the
entity catalog prints a `**` id on 7.25.3.

So the native transport reports a file's `.id` as the API does — the name id on 7.21+, the handle before
(`WinboxRecordId.IdIsTheName`) — and its `add` answers with the same id. A `**` id given to it (`.id`, `numbers`,
`number`, a move destination) is read back to the name it carries and resolved as a row name; a `*HEX` handle still
addresses the row.

**A rename goes to another window.** On 7.21+ a `set` on `[72]` that carries a new name (`s1`) is answered with success
and changes nothing. The window that takes it is `[72,5]` (`file2` in the catalog, used by webfig when the router
declares `supportmsgid`), which addresses a row by a message id instead of the handle: `set` with `mfe0026` =
`{ sfe0010: <current name> }` and `s1` = the new name. Measured on 7.25.3 and 7.21.5 (2026-12-30).
`WinboxNativeWriter` sends a `/file/set` that carries `name` there from 7.21 on (`WinboxRecordId.FilesByName`), after
a `get-one` for the current name. RouterOS 6 cannot rename a file at all: the console's `/file set` takes only
`contents`, the API answers *unknown parameter*, and `[72]` answers success and changes nothing (6.49.21), so the writer
refuses it there.

**Coverage:** `WinboxFileNameIdTests` pins the encoding, the version gate, the read, a filter, a remove and an add
router-free, `WinboxFileTransferTests` the rename; `SystemBackupSaveTest` deletes its backups by `.id` on whatever
transport is under test, and `FileTransferTest` renames a file there.

### 25.8 Downloading and uploading a file: mproxy `[2,2]`

The Files window's Download and Upload are not an M2 action on `[72]`; the bytes go through the file proxy `[2,2]`, the
handler the `.jg` catalog is fetched from ([findings-winbox-catalog.md](findings-winbox-catalog.md) §1). WinBox does it
over its own session; webfig over HTTP. Measured on 7.25.3, 7.21.5 and 6.49.21 (2026-12-30):

| Step | Command | Fields | Reply |
|---|---|---|---|
| open for reading | `3` | `s1` = name | `SESSION_ID`, `u2` = size |
| read | `4` | `SESSION_ID`, `u2` = maximum bytes (32768) | `r3` = the bytes |
| create | `1` | `s1` = name | `SESSION_ID` |
| write | `2` | `SESSION_ID`, `r3` = the bytes; on the **last** one `b4` = true | — |
| cancel | `5` | `SESSION_ID` | the unfinished file is deleted |

- **`b4` completes the upload.** Without it RouterOS 7 leaves the file as `<name>.tmp`; 6.49 writes under the final name
  either way. An empty file is one empty write with `b4`. An existing file is replaced.
- The size of the open is the only end of file to go by: a chunk shorter than expected is a failure, not the end.
- A missing file is refused with `0xFE0006` *cannot open source file*. A write whose bytes are not under key 3 is
  refused with `0xFE0005` *cannot write - no data chunk*.

`WinboxMproxyClient.DownloadAsync` / `UploadAsync` implement it, behind the internal `ITikFileTransferConnection`; the
mapper's `DownloadFile` / `UploadFile` take that path on both native transports and a script everywhere else
([findings-files-and-export.md](findings-files-and-export.md)). `WinboxFileTransferTests` pins the requests.

### 25.9 No window exports the configuration

No window or action of the 7.25.3 or 6.49.21 catalog is `/export`; in WinBox it is a terminal command. `Export` and
`ExportToFile` throw `TikPathNotMappedException` there and send nothing.

---

## 26. Enum maps can nest under wrappers, and "not set" is an absent field

Each rule below was settled by asking the router what it prints for the same record, not by reading
webfig alone:

| path | field | native (wire form) | the API says |
|---|---|---|---|
| `/ip/proxy` | `port` | `[8080]` | `8080` |
| `/ip/ssh` | `ciphers` | `[0]` | `auto` |
| `/ip/ipsec/proposal` | `pfs-group` | `2` | `modp1024` |
| `/system/logging/action` | `syslog-severity` | `4294967295` | *(field absent)* |
| `/ip/proxy/access` | `method` | `''` | *(field absent)* |
| `/certificate` (unsigned) | `digest-algorithm` | `0` | *(field absent)* |

### 26.1 The static map is not always the first thing under `values`

RouterOS wraps a value list in `enumfilter` (which members this board offers), `defenum` (a sentinel
id/name in front of the real list) and `pair` (a static sentinel list beside a dynamic table) — and
nests them. An IPsec proposal's PFS group is `enumfilter → defenum → static`:

```js
{name:'PFS Group',type:'enm',id:'u4',values:{type:'enumfilter',filters:[{id:0},{id:2},…],
  values:{type:'defenum',defid:0,defname:'none',values:{type:'static',
    map:{1:'modp768 (1)',2:'modp1024 (2)',5:'modp1536 (5)',…}}}}}
```

Reading only the top level leaves the field with no map at all, in both directions: the value
decodes as the bare number and `pfs-group=modp1024` cannot be encoded either. The chain must be
followed all the way down, and the `defenum`'s own `defid`/`defname` joins the map as a member. The
runtime-computed wrappers (`queryenum`, `offsetenum`, `slotenum`, `remapenum`) are deliberately
**not** followed — their members come from a live query or from another field's value, so there is
no static map to read.

The labels also spell the numeric value out: WinBox shows `modp1024 (2)` where the API says `modp1024`.
The suffix is stripped only when the number in it IS the key, so a label that genuinely ends in a
parenthesised number is left alone. Twelve labels in the 7.23.2 catalog carry it, all DH groups.

### 26.2 A `multinumber` list of literals

`{name:'Port',type:'multinumber',id:'U2',c:[{type:'number'}]}` and
`{name:'Ciphers',type:'multinumber',id:'Ub',c:[{type:'enm',values:{type:'static',map:{0:'Auto',…}}}]}`
are u32 arrays whose elements are a plain number and a static enum, decoded independently of the
*reference* flavour of the same shape (the log's `topics`). Each renders one element per value,
comma-joined, each through the element's map when it has one. An element the map does not name stays
numeric rather than being dropped — a shorter list would read as "the router has fewer of these".

### 26.2b The list family is one family, and the ELEMENT decides how it reads

`multinumber` is not a special case, it is the one member of the family that had a decoder. `master*.js`
says so outright:

```js
types.multiipaddr = types.multiip6addr = types.multistring = types.multiraw
    = inherit(types.multinumber);              // which inherits types.multi
types.multi.tostr = function(attrs,val){ … ftype(attrs.c[0]).tostr(attrs.c[0], v) … }
```

So the list's own type name says nothing about how an element reads — the unnamed element child
(`c:[{type:'ipaddr'}]`) does, and `types.multi.tostr` hands every element to that type's own `tostr`.
Three consequences, each measured against the API on 7.23.2:

| path | field | native was | the API says |
|---|---|---|---|
| `/ppp/profile`, `/ip/hotspot/user/profile` | `address-list` | `[]` | *(empty)* |
| `/tool/romon`, `/tool/romon/port` | `secrets` | `[]` | *(empty)* |
| `/system/ntp/server` | `broadcast-addresses` | `[]` | *(empty)* |
| `/ip/dns` | `dynamic-servers` | `22587584,3445500682,…` | `192.168.88.1,10.43.94.205,…` |

The last one is a plain `multi` whose child is `addr`, so each element is a compound submessage and
renders through `types.addr.tostr` — the generic "first member of the submessage" fallback gave the raw
u32 instead.

One thing the family does **not** share: a `multistring` element's `values:{type:'dynamic',path:[…]}` is
the dropdown's SOURCE, not its wire form. The element already carries text, so it must not go through
the id→name reference resolution that a `multinumber` of ids (the log's `topics`) needs. `multibits` is
also excluded — it inherits `types.multi` directly and is a bitmask, not a list.

### 26.2c A `macaddr` arrives as hex text, not as bytes

`M2Message` renders an `FT_RAW` value as unseparated uppercase hex (`AABBCCDDEEFF`), never as a byte
array — so the `macaddr` decoder, which only handled `byte[]`, had a case no live value ever reached and
every MAC fell through to its raw text. `/interface/ethernet`, `/ip/arp`, `/ip/neighbor` and `/tool/romon`
all reported one 12-digit run where RouterOS prints `AA:BB:CC:DD:EE:FF`. The `.jg` types all four
`macaddr` correctly; the catalog was never the problem, which is why this looked like four separate path
defects in the audit and was one decoder.

A value that is not six bytes — as a `byte[]`, twelve hex digits, or already colon-separated — is not a MAC,
and the field is not reported. The generic `/interface` window's 'MAC Address' key (`0x3E9`) is shared by every
interface type, and a type without a MAC puts something else there: a WireGuard interface its public key, a GRE
or IPIP tunnel a u32 `0` (7.24.4). The API prints no `mac-address` on those rows; decoding the key anyway
reported the public key as the interface's MAC.

### 26.2d An `interval` is a duration, and it may be scaled — an `age` is not a duration at all

```js
types.interval.tostr = function(attrs,val){
    val ??= attrs.def||0;
    return enum2string(attrs.values,val) || interval2string(val, attrs.scale||1); };
```

So an `interval` is a count of **1/`scale`-second** units, and a value the field NAMES wins before any
formatting happens. Both halves mattered: `/system/watchdog`'s 'Ping Start After Boot' declares
`scale:100`, so its 30000 is 300 s — read as raw seconds it would have said `8h20m`, a plausible-looking
wrong answer rather than an obviously raw one.

What we render is the **API's** duration text (`1w`, `5m`, `2d17h30m3s`, `0s` — non-zero units only,
largest first, no separators), not webfig's `interval2string`, which produces `1d 02:03:04` for the UI.
Zero is `0s` and not the empty string: the field has a value, and empty would read as "not set".

Closed by this: `cache-max-ttl`, `interim-update` (three paths), `group-key-update`,
`ping-start-after-boot`, and `/ip/ipsec/proposal` `lifetime` (`1800` → `30m`).

**Writing one needs the inverse, and did not have it.** `WinboxFieldResolver.EncodeField` had no
`interval` case, so a duration fell through to the generic `u32` branch, failed `long.TryParse` on "5m",
and went out as the **string** `"5m"` on a numeric key — which the router accepts, answers with status 0,
and ignores. A write that reported success and changed nothing, on every interval field. The encoder now
mirrors this section: a named value first, then the duration, times `scale`.

RouterOS spells a duration three ways and accepts all three, so all three are read back in: the unit form
(`5m`, `1w2d3h`, `500ms`), the **clock form** (`00:05:00`, `1:00:00`, with an optional `1d ` prefix and a
`.500` fraction) — which is what `/system/scheduler` prints for `interval` and `/ip/hotspot/user` for
`limit-uptime`, so an encoder that only knew the unit form would refuse the router's own spelling — and a
bare number, meaning seconds and scaled like anything else. Anything else raises
`WinboxFieldResolutionException` rather than being sent as text; a two-part clock (`05:00`) is refused
too, because five minutes and five hours are equally plausible readings of it.

Measured live: `/ip/hotspot/profile` `radius-interim-update=7m` over `WinboxNative` goes out as
`0x8F=u32:420` (was `0x8F=str:7m`) and the API reads back `7m`.

**`type:'age'` is a different thing wearing the same clothes** and is NOT decoded yet:

```js
types.age.tostr = function(attrs,val){ … var uptime = getUptime();
    if (val > 0x7fffffff) val = uptime + Math.abs(val-0xffffffff);
    else                  val = Math.abs(val - uptime);
    return interval2string(val,1); };
```

An `age` value is a timestamp on the router's **uptime clock**, so rendering it needs the router's
current uptime — it is not a duration that can be formatted from the record alone. Measured before the
JS was read and agreeing with it exactly: `/certificate` `expires-after` and `/ip/dhcp-client`
`expires-after` both read **89828 s** higher than the API on the same audit run, while uptime at that
moment was 89828 s. Two paths still carry this in `KnownValueGaps`.

### 26.2e Sentinels: three different reasons one number read raw

The audit filed six paths under "sentinel". They were three unrelated defects and one genuine table.

**A u32 enum member above `int.MaxValue` was unreachable.** `0xFFFFFFFF` is a real member on several maps
(`passthrough` on `eap-methods`, `all` on traffic-flow `interfaces`). The catalog held it — the parser
reads the key as a `long` and casts unchecked — but the LIST lookup parsed the wire element with
`int.TryParse`, which `4294967295` fails, so the lookup never ran. The scalar path had always done it
correctly; only the list path disagreed with itself.

**A map four wrappers deep was cut off by the depth guard.** `/ip/traffic-flow` 'Interfaces' is
`enm → pair → pair → static`, and each wrapper costs two levels (the node, then the list under its `c`) —
nine levels down. The guard stopped at 5, so the field had no map at all. It is 10 now; it exists to stop
a pathological catalog, not to bound legitimate nesting.

**A `union` node's `opt` never reached the field.** `/system/watchdog` 'Watch Address' carries `opt:1` on
the union, and `AddUnionField` read `ro`/`maskid`/`range`/`allow` from it but not `opt`, so the field
looked mandatory and none of the "not set" rules could fire on it.

**And a small table of words RouterOS spells and the `.jg` does not.** `MRRU` declares `min:1500` with
`def:0`, so its zero is outside its own domain: there is no member to map and no sentinel `def` to
recognise, yet the API prints `mrru=disabled`. Four fields need this, and every word is the router's own —
three come from its tab completion, which completes each to exactly one value:

```
/interface/l2tp-server/server set mrru=          →  mrru=disabled
/interface/l2tp-server/server set max-sessions=  →  max-sessions=unlimited
/ip/cloud set ddns-update-interval=              →  ddns-update-interval=none
```

`watch-address` completes to nothing (it is a free-form address), so its word comes from the API's own
print of the row the wire carries as `0.0.0.0`. The table is keyed by FIELD NAME, not by path — an `mrru`
means the same thing on all four PPP server menus — and is gated on the field being `opt` and the value
being exactly zero, so a real count is never rewritten.

### 26.2f Epochs and offsets — and why the set ORDER is not fixable the same way

`dateandtime` and `clockdate` are Unix epoch seconds in **UTC**, not local time: webfig's `date2string` is
`new Date(val*1000).toISOString().substring(0,10)`, and the live values agree with the API to the second
(a certificate's `1784975092` **is** `2026-07-25 10:24:52`). `clockdate` is the same value printed as a
date alone. The 6.x catalog calls the same type `date` (6.49.13: a certificate's `1789921669` is the API's
`sep/20/2026 16:27:49`). A write goes the other way: a `clockdate` is sent as the epoch seconds of the date's
midnight — the text the API takes (`2026-11-21`, `nov/21/2026`) on a u32 key is answered OK and ignored
(`/system/scheduler` `start-date`, 7.24.5 and 6.49.13). `timezone` is a signed second offset rendered `±HH:MM` — the wire carries it unsigned, so a
negative offset arrives wrapped and must be unwrapped before the sign is taken.

**An absolute `dateandtime` at the epoch is "never", and it arrives as the router's timezone offset.** An
unsigned certificate template sends `invalid-before` and `invalid-after` as `3600` on a router at +01:00
(7.21.5 and 7.25.3), where the API prints neither field. webfig has no special case and would show 1970. The
decoder drops a non-`relative` `dateandtime` / `date` whose value is a possible offset — within ±14 h, a whole
number of quarter hours, a negative one wrapped below 2^32 — so the field reads absent, as over the API
(`WinboxRecordCodec.IsNeverMoment`). A `clockdate` is not dropped: a router whose clock was never set reads
`1970-01-01` as its date.

**A declaration carrying `relative:1` is a third time shape, and the wire type does not say so.** Such a
field is an absolute moment measured on the router's UPTIME clock, in `scale` units — not on the epoch —
so reading it as epoch seconds lands it in 1970. webfig `types.dateandtime.tostr` spells the arithmetic
out: `getNow()-getUptime()+sysres.GMToffset+Math.floor(val/100)` — boot, in the router's own timezone,
plus the value's distance from boot.

**The origin is taken from the router, not from webfig's recipe**, which reads the browser's clock and a
whole-second uptime. Two singletons, both read once per connection, both already read for other reasons:

| value | where | why not webfig's |
|---|---|---|
| the router's current time | clock `[24,0]` key `0x7` — epoch seconds, already in the router's timezone | webfig uses the BROWSER's clock plus the GMT offset (`0x1b`); a client whose clock is wrong would date every such field by its own error |
| the distance from boot | resources `[24,2]` key `0x2e` (`jiffies`, nonpublic) — hundredths | `u1` is the same counter in whole SECONDS, and the discarded fraction is exactly what decides which second the answer falls in |

`jiffies` is `u1` at a hundred times the resolution, measured on 7.24: 1137 units in 11.367 s, and
`u1 = jiffies/100` to the unit. It is also the very clock a `relative` value is expressed on. The two
singletons are one round trip apart, so the local clock is trusted for that ELAPSED interval and never for
the absolute time. With either unreadable the field keeps its raw value, as an `age` does: a date computed
from a guessed origin is indistinguishable from one the router meant.

**Neither side of this is stable to the second, and the router is the one that moves.** RouterOS re-derives
the wall-clock time from the same counter on every print: two API reads fifteen minutes apart answered
`2026-08-25 21:43:13` and `21:43:12` for one link that had not moved. Reading the clock to the second
leaves half a second of error here (the midpoint of the second the router named), which is inside that
wobble — so the live test asserts agreement within a second rather than equality.

The 7.24 catalog declares `relative` on three fields — `/interface`'s 'Last Link Up Time' and 'Last Link
Down Time' (`scale:100`, so hundredths) and wave2's 'First Beacon'. Sweeping every entity path over the
native transport, 1055 decoded timestamps across 157 paths carry no year before 2000; the two that do are
`/system/clock`'s `dst-start`/`dst-end`, which the wire sends as a literal zero and the API does not
report at all.

Note the sibling shape it is NOT: an `age` is also a moment on the uptime clock, but rendered as its
DISTANCE from now, which is what the API prints for those fields. Same clock, different rendering, and
the declaration is the only thing that tells them apart.

**The `set` ORDER is per field, and measured.** A bitmask decodes here by ascending bit index, and
RouterOS prints its own order — which for two fields is exactly the reverse:

| field | `.jg` bit map | the API prints |
|---|---|---|
| `authentication` (3 PPP server menus) | 1 mschap2, 2 mschap1, 3 chap, 4 pap | `pap,chap,mschap1,mschap2` |
| `dh-group` (`/ip/ipsec/profile`) | 1 modp768, 2 modp1024, 14 modp2048, 19 ecp256, 22 x25519 | `x25519,ecp256,modp2048,modp1024,modp768` |

Two questions had to be answered before anything could be done about it.

*Is the order even information the wire carries?* Yes: writing `authentication=mschap2,pap` reads back as
`pap,mschap2`, so RouterOS **normalises** rather than echoing insertion order. Had it echoed, a bitmask
could not have carried the order at all and nothing would have been recoverable.

*Is "the API prints descending" the rule?* No, and this is the trap. A firewall rule written as
`connection-state=new,untracked,invalid,related,established` prints back `invalid,established,related,new,untracked`
— bits 0,1,2,3,8, strictly **ascending**, which is also webfig's own order (`types.set.tostr` loops
`i = 0..31`). Flipping every set field would have broken every one that already agreed.

Nor is the direction derivable. WinBox and RouterOS simply number these two fields in opposite directions
(WinBox lists the strongest first, RouterOS the weakest), and nothing in the `.jg`, in `master*.js` or in tab
completion says which — completion answers `chap mschap1 mschap2 pap`, alphabetical, matching neither.

So the direction is a two-entry table measured against the router, one field at a time, and a field that is
not listed keeps ascending. A wrong entry can only affect the field it names, and the path-map audit compares
every one of them against the API on every run.

**A side effect worth its own note.** The parenthesised suffix in a DH group label is the **DH group
number**, which merely *coincides* with the bit key for the classic MODP groups. The suffix is therefore
always dropped, never only when the number equals the key: `x25519 (31)` sits at bit 22, and a
key-equality rule would leave it reading as `x25519-(31)`. A sweep of the whole 7.23.2 catalog finds
exactly twelve labels of this shape and every one is a DH group, so no narrower rule is needed.

### 26.2g An `age` is a timestamp on the uptime clock

```js
types.age.tostr = function(attrs,val){ … var uptime = getUptime();
    if (val > 0x7fffffff) val = uptime + Math.abs(val-0xffffffff);
    else                  val = Math.abs(val - uptime);
    return interval2string(val,1); };
function getUptime(){ return getNow() + sysres.uptimediff; }
```

So an `age` is not a duration but a point on the router's uptime clock, and the duration is its distance from
now. Measured before the JS was read and agreeing with it exactly: `/certificate` and `/ip/dhcp-client`
`expires-after` both read **89828 s** higher than the API on one audit run, with uptime 89828 s at that moment.

The uptime itself comes from where webfig gets it — `fetchBoardInfo` posts a get-singleton to handler
**`[24,2]`** and reads **`u1`** — and is cached per connection and advanced by the local clock, which is
`sysres.uptimediff` under another name. That is not an optimisation: an `age` appears on many rows of one
table, and a round trip per row would make a certificate list N+1 requests. When the singleton cannot be read
the field keeps its raw value; a duration computed from a guessed origin would look entirely plausible and be
wrong by the router's uptime.

`/ip/dhcp-client` `expires-after` now agrees with the API **to within one second** — the gap between the two
reads — so it joins the counters in the audit's volatile list rather than the gap table.

### 26.2h Which numbers are signed — and it is not "all of them"

The wire is unsigned u32 throughout. Two UI types reinterpret the top half as negative, and webfig names
them precisely:

```js
function num2int(v){ return v >= 0x80000000 ? v - 0x100000000 : v; }
types.integer.get      = function(attrs,obj){ … return num2int(val); };
types.fixedpoint.tostr = function(attrs,val){ var scale = attrs.scale||1; val = num2int(…); … };
```

So `integer` is signed and the plain `number` it inherits from is **not** — widening the rule to every
number would turn a legitimately large u32 negative. `fixedpoint` is `integer` plus a `scale`, printed as
`floor(|v|/scale)` `.` the remainder padded to the scale's digit count (`fraction2string`).

`/system/ntp/client` `freq-drift` (`scale:1000`) read as `4294925573` and is `-41.723`, which is the API's
value exactly. Its neighbour `system-offset` is an `integer` of whole milliseconds, so it now reads `-21`
where the API says `-21.508`: the sign is right and the fraction is simply not on the wire — an information
difference rather than a decode gap, on a value that drifts continuously anyway.

`bigdecimal` (a 64-bit `q` key) is signed too: `types.bigdecimal.tostr` prints `val<0?'-':''`. RouterOS 6's
`/system/ntp/client` `last-adjustment` is one with `postfix:'us'`, so `18446744073709506350` is -45266 µs and reads
`-45ms266us`, the API's spelling. 7.x catalogs have no `us` `bigdecimal`; a `bigdecimal` without a time postfix
(the interface counters) stays a plain number.

### 26.3 "Not set" is an absent field, not an empty one

Three ways the router says a field is not set, and in all of them the API answers by leaving the field
**out of the row**:

- an **`opt`-wrapped** field whose flag bool is `false`. Verified live: a `/ip/proxy/access` rule
  created with only `dst-host` and `action` comes back over the API with no `method`, `src-address`,
  `dst-port` or `path`, while the M2 record carries all of those keys with the flags down.
- the **u32 unset marker** `0xFFFFFFFF` on a field that declares it as its `def`
  (`{name:'Syslog Severity',type:'number',id:'ue',def:4294967295,max:7,…}` — its real domain is 0–7).
- a **static enum carrying a value its own map has no member for**, on a field with the `opt`
  ATTRIBUTE. This is the one webfig states outright, at the end of `types.enm.tostr`:

  ```js
  let str = enum2string(attrs.values, val); if (str != null) return str;
  …
  if (attrs.opt) return '';        // not set
  return 'unknown';                // the catalog and the router disagree
  ```

  So `opt` is what separates "not set" from "we have no name for this". Live on 7.23.2, an **unsigned**
  `/certificate` row carries `Digest Algorithm` (`{type:'enm',id:'u85',opt:1,values:{type:'static',
  map:{4:'md5',64:'sha1',672:'sha256',…}}}`) as `0`, and the API prints no `digest-algorithm` for that
  row; a signed one carries `672` and the API prints `sha256`. Its neighbour `Key Type` is `opt:1` too
  and carries `1` on the same row — mapped, so an ordinary value.

Note that this `opt` is the **attribute**, not the `type:'opt'` **wrapper** of the first rule: an
attribute-optional field has no flag key at all, which is why the two are carried separately
(`WinboxJgField.IsOptional` vs `OptKey`).

Only the marker is treated this way, never "the value equals its default": an IPsec proposal declares
`def:1800` for its lifetime and the API prints `lifetime=30m` for a row carrying exactly that. And a
`def` of `0xFFFFFFFF` that the catalog NAMES stays a value — `/ip/proxy` `max-cache-size=unlimited` is
that number on the wire. Symmetrically, an unmapped enum value on a field that is **not** `opt` keeps
its raw text and is traced on `wbx.codec` rather than dropped: dropping it would hide a stale cached
`.jg` after a RouterOS upgrade.

**Coverage:** `IpProxyTest`, `IpSshTest`, `IpsecProposalTest`, `SystemLoggingActionTest` and
`CertificateTest` on whatever transport is under test; the rules are pinned router-free by
`WinboxEnumAndUnsetDecodeTests`.

---

## 27. A `deck` pane is a kind of record; RouterOS flattens every kind into one record

WinBox shows one window per table and hides the settings that do not apply to the record you selected, in a
`type:'deck'` whose panes are chosen by another field (`selon`). RouterOS has no panes: it puts every
kind's parameters in one flat record and tells them apart by **prefixing the kind**.

```js
{name:'Kind',type:'enm',id:'u15',values:{type:'static',map:['','bfifo','pfifo','red','sfq','pcq',…]}},
{type:'deck',selon:'Kind',panes:[
  {vals:[ 3 ],c:[{name:'RED Queue Size',title:'Queue Size',id:'u12d'},{name:'Burst',id:'u130'},…]},
  {vals:[ 5 ],c:[{name:'Rate',id:'u1f5'},{name:'Queue Size',id:'u1f6'},…]},
  {vals:[ 8 ],c:[{name:'Limit',id:'u2bd'},{name:'Interval',id:'u2be'},…]},     // codel
  {vals:[ 9 ],c:[{name:'Limit',id:'u321'},{name:'Interval',id:'u322'},…]}]}    // fq codel
```

### 27.1 A pane field is filed under both its plain label and its kind-prefixed label

A catalog keyed by label alone can only keep one pane's field under a shared label — the first one
registered. Every later pane's same-named field (codel's and fq-codel's `Limit`, disk's and memory's
`Stop on Full`, …) would then be unreachable, for reading and for writing.

A pane field is therefore filed under **both** its plain label and `<kind>-<label>`, the kind coming
live from the selector's own enum map. The prefix is not doubled when the label already carries it:
WinBox writes 'Remote Port' inside the remote pane and 'PFIFO Queue Size' inside the pfifo one, where
the API says `remote-port` and `pfifo-limit`. Writes work for every pane, everywhere in the catalog,
with no shipped data at all.

### 27.2 Which spelling a READ reports is a per-path table, not derivable from the catalog

`/queue/type` prefixes every pane without exception (`pcq-rate`, `red-burst`, `codel-limit`,
`fq-codel-limit`), but `/system/logging/action` prefixes memory, disk and email and leaves the remote, echo
and script panes alone — the API calls those `src-address`, `syslog-facility`, `remember`, `script`. Both
lists were read off the router with tab completion (`/queue/type add ?`,
`/system/logging/action add ?`); nothing in the `.jg` distinguishes the two cases.

So the reported spelling is a shipped per-path table (`WinboxFieldResolver.PanePrefixedPaths`), defaulting
to "leave the name alone". An unlisted path decodes exactly as it always has — the 7.23.2 catalog has
~70 deck windows and ground truth exists for two. The leaves whose text the API spells differently ride
in the existing per-path alias set — `pcq-limit` ↔ WinBox 'Queue Size', `red-avg-packet` ↔
'Avg. Packet Size', `remember` ↔ the echo pane's 'Save'.

An alias is only shipped when the NAME **and** the VALUE match what the router prints. The remote pane's
'Timestamp Format' is the API's `syslog-time-format` on both counts only with two more pieces: its condition
(`on:'timestamp'` — reported for the syslog and CEF formats only, §27.4) and its members, which the window
captions `BSD`/`ISO8601` where the router says `bsd-syslog`/`iso8601` (`EnumMemberAliases`, as for the format's
own `BSD syslog` = `syslog`). Without the condition the alias would hand the mapper a field the API had not
reported; without the member rename, a value it could not convert.

### 27.3 A record only carries the fields of its own kind

The router sends **every** pane's keys on every row — a memory logging action's M2 record carries both
'Stop on Full' bools — while the API reports only the live pane's. A field whose pane does not cover the
record's selector value is dropped, which is also what makes `/ip/ipsec/identity` read correctly: its
'My ID' pane covers fqdn/user-fqdn/key-id, so on an `auto` identity neither pane applies and the API's
`my-id=auto` is what the mapper's default produces. A record that does not carry the selector at all has no
kind and shows no pane: a mangle rule with no `action` prints no `passthrough` over the API or the CLI (7.24.4),
while its M2 record carries the key. A selector that is present but not a number keeps every pane — there is no
honest way to say which one it selects.

A field one pane declares may be listed by others as `{name:'Passthrough',type:'alias'}` — the same field, shown
for those panes too. Mangle `passthrough` is declared in the mark-packet pane and aliased by the other nine
actions it applies to (IPv4 and IPv6 alike); IPsec identity aliases `certificate`, `remote-certificate`,
`username`, `password` and `secret` across its auth methods. A field's pane values are its own pane's plus those of
every pane of the same deck that aliases it; without the aliases the decoder dropped `passthrough` from every
mark-connection rule (`0x3F1` is on the wire there, and the API prints it).

### 27.4 A condition (`on:`) hides a field only where the API is measured to agree

A field may name a `type:'cond'` of its window with `on:`, and webfig's list renders no cell for it while the
condition is false (`types.def.cell`). A condition is `c:[{on:<label>, pred}]` — every clause must hold, `on`
names a field of the same window (nonpublic ones included: `autoneg`, `def`), and a value the row does not carry
reads as that field's `def`. The predicates are webfig's `pred.*.isTrue`: `bool` (`value ? !!val : !val`),
`number` (the value, or an array's first element, is one of a list), `bitmap` (`(val & mask) == value`),
`string`, `not`, `or`. The rest (`addon`, `board`, `syscap`, `quickset`, …) are about the router, not the row.

```js
{name:'Use RADIUS',type:'bool',id:'b8c'},
{name:'NAS Port Type',type:'number',id:'u90',def:19,on:'radius',values:{…}},
{name:'radius',type:'cond',c:[{on:'Use RADIUS',pred:{type:'bool',value:1}}]}
```

**The `.jg` cannot say which conditions the API honours.** `/ip/hotspot/profile` with `use-radius=no` prints
none of the fields on `on:'radius'` and prints every one — empty ones included — once it is `yes`; but
`/interface/l2tp-server/server` with `use-ipsec=no` still prints `ipsec-secret`, whose `on:'ipsec'` is a
condition of exactly the same shape. Neither `hide:1` nor `hidedynamicly:1` separates the two groups: honouring
every condition dropped fields the API prints on six paths, honouring the `hide`/`hidedynamicly` ones still on
four (a default hotspot user's `server`, traffic-flow's packet-sampling fields, a DHCP server's DNS suffix, DoH)
(7.24.4, measured with the path-map audit).

So a condition is acted on only when it is in `WinboxJgCondition.HonouredByTheApi`, keyed by its name and the
label its first clause reads, and only after it was measured both ways: the API omits the field while the M2
record carries a real value, and prints it once the condition holds. Today that is ethernet `noautoneg` (`speed`),
the hotspot profile's `radius`, `account`, `trial`, `mac` and `macauth`, and the logging action's `bsd`, `cef`,
`timestamp` and `tls`. The evaluation is three-valued and only a definite false hides a field: an unresolved `on`, a
router-level predicate or an unported one keeps it.

Two neighbouring cases stay outside this rule, on purpose:

- **An empty or zero `opt:1` field.** The API omits some (a hotspot user's `email`, `limit-uptime`) and prints
  others (`/interface/eoip` `local-address=0.0.0.0`, `/ip/hotspot/profile` `dns-name=""`, `/ppp/secret`
  `routes=""`) — dropping every one of them lost fields on twenty paths. The router decides per field.
- **A field the API never prints.** `/ip/hotspot/user/profile` stores `advertise=yes`, and neither `print`
  (even with `.proplist=advertise`) nor `get` reports it on 7.24.4; the M2 record does. Native reporting it is
  an addition, not a wrong value.

**Coverage:** `QueueTypeTest` (four methods — including a window labelled 'Type Name' whose API field is
`name`), plus `SystemLoggingActionTest`, `IpsecIdentityTest` and `IpFirewallTest.ManglePassthrough_IsReadOnEveryActionItAppliesTo`;
the pane rules, aliases included, are pinned router-free by `WinboxDeckPaneTests`, and the conditions by
`WinboxConditionDecodeTests`.

---

## 28. A window owns its field numbering, and a list field is written whole

Two rules that finish the write path for the fields RouterOS has and the catalog could not name or encode.

### 28.1 Two windows on one handler number their fields from scratch

A handler is not a table — it is a *menu entry point*, and several windows may hang off it. `[28,0]` is
both the UPnP settings singleton (`b1` 'Enabled', `b2` 'Allow To Disable External Interface') and the UPnP
interface list (`u1` 'Interface', `u2` 'Type'); `[96,1]` is the web-proxy settings item and its connections
list. Each window numbers its fields from 1, so the same key means different things depending on which
window you are addressing.

Merged into one per-handler map, both names are present — nothing overwrites anything, because
`enabled` and `interface` are different entries — but the map cannot be **inverted**. Asked "what is key
1?", it answers with whichever window the catalog parsed first, and `/ip/upnp/interfaces` read back rows
carrying `enabled` and no `interface` at all (the O/R mapper: "Missing field 'interface'").

Every window's fields are therefore also filed under the window itself, and the resolver consults
**action → window → handler**, most specific first, for both directions:

| Direction | Rule |
|---|---|
| name → field (writes) | the window's entry overwrites the handler's |
| key → name, key → type (reads) | the window's entry is enumerated first and wins |

The per-handler map keeps byte-for-byte the first-wins content it always had, so a path reached by a raw
`PathOverride` — which derives no window — resolves exactly as before. Interface subtype windows are the
one kind deliberately excluded from their handler's map: they disagree about keys under identical labels
('Remote Address' is `0x7E1` on EoIP and `0x7E5` on GRE), so merging them into `[20,0]` would hand every
subtype but the first-parsed one a key belonging to another interface kind (§ the subtype harvest).

### 28.2 A `multinumber` list is one u32[] write, element by element

`types.multinumber` stores a flat `u32[]` in the order given, and its ELEMENTS are exactly what the scalar
encoders already handle: a dynamic dropdown (bridge-vlan `tagged`/`untagged` → interface ids), a static
enum (a log rule's `topics`), or a plain number (`/ip/proxy` `port`). The decode side had read all three
since the reference-list work; the encode side refused the whole family loudly. It now encodes each element
by the same three rules, in the same order, which is what makes the round trip agree.

An element that matches none of the three is an **error**, never a dropped element — a shorter list is one
the router accepts without complaint, so `tagged=ether1,typo` would tag `ether1` alone and report success.
A shape with no encoder still refuses loudly rather than sending a wrong-typed scalar (§32.4).

### 28.3 A list carries its present-flag on the node, and a tri-state list rides on two keys

Two attributes of a `.jg` list node that nothing read, both of which decide whether the write lands at all.

**`optid`** is the present-flag, and webfig writes it from the list's LENGTH
(`types.multi.put`: `obj[attrs.optid] = val.length>0`). It is the same thing an enclosing `opt` wrapper's
bool is, spelled on the node instead — so it feeds the same `OptKey`, and the encoder that already emits
that flag needs no new case. 21 firewall/bridge match lists carry it (`dst-port`, `protocol`, `vlan-id`,
`ttl`, …); without it those writes reached the router with the option down and were ignored, silently.

**`oid`** is the second half of a `multitristatearray` — today only `/system/logging` `topics`.
`types.multitristatearray.put` splits ONE API list into two arrays by each element's negation flag: the
plain members go to `id`, the negated ones to `oid`. So `topics=info,!debug` is
`{U1:[info], U2:[debug]}`, and the API's leading `!` is a different **key**, not a value prefix — which is
what distinguishes it from the `not` flag on a scalar. Both arrays are always sent, empty included, since
that is the only way to clear the other half.

Get the split wrong and it shows immediately: measured on 7.23.2, `/system/logging` reads back
`topics = [1]` where the API prints `info`, and `/system/logging add` is refused outright.

### 28.4 A field WinBox does not have cannot be written, and that is the honest answer

Not every gap is ours. `/routing/ospf/instance` `use-dn` is a real API field (`/routing/ospf/instance add ?`
lists it) that appears in no WinBox window, so it has no M2 key and native refuses it by name. Verified the
other way round before accepting that: `ft-preserve-vlanid` and `radius-accounting` *looked* API-only and
were not — WinBox calls them 'FT Preserve VLAN ID' (one hyphen apart) and plain 'Accounting' (the RADIUS tab
drops the prefix the API spells out), and both are now aliased.

What made `use-dn` surface at all is a separate defect in the O/R mapper, not in this transport: a
non-nullable `bool` whose `DefaultValue` is `"yes"` never equals its own CLR default, so the mapper sends
`use-dn=no` on **every** add — over every transport — whether or not the caller touched it. `/routing/bgp/advertisements`
is the third shape: WinBox exposes it as the BGP session window's `dump-adv` action, not as a table, so it
stays unmapped by design (the path-map audit records it as NO-WINDOW).

**Coverage:** `IpUpnpTest`, `WifiSecurityTest`, `HotspotServerTest`, `OspfAreaTest`/`OspfInstanceTest`/
`OspfInterfaceTemplateTest`, `SystemLoggingTest` and `BridgeVlanTest`; the window-scope and list-write
rules are pinned router-free by `WinboxWindowScopeAndListWriteTests`.

---

## 29. A filtered read fetches the whole table — and a timeout has to say which end is quiet

Native has no server-side query: `RunPrintCore` reads every row the handler has and applies the `?name=value`
filters **in memory**. That is not a shortcut — webfig filters on the client too, and its own source says so
rather than its type table implying it: `Container.applyFilters()` builds one predicate per filter row
(`ftype(elem).matcher(elem, opt, value)`) into `table.matcherFilter`, `Table.prototype.shouldHide(obj)`
evaluates them against objects **already in the map** (`match.func(ftype(match.attr).get(match.attr, obj))`),
and `clearFilters()` empties the array and re-renders. Nothing on the Apply path constructs a request, and
`getall` (below) carries no predicate field — so there is no router-side filter to adopt. But in-memory
filtering has a consequence worth stating plainly:
`/ip/firewall/connection/print ?src-address=…` transfers the entire connection-tracking table over M2
before a single row is discarded, where the binary API returns only the matches.

That is the whole of the intermittent `TimeoutException` on `IpFirewallTest.ConnectionList_DirectCall_WillNotFail`
(2026-08-16): the read is proportional to the table, not to the answer, so it fails as the eighth transport of
a full matrix and passes minutes later on a rested router — which is what the shared
[throughput ceiling](findings-router-throughput-ceiling.md) predicts and what a broken path would not. The two
compound: a big table over a channel already at the ceiling.

**A timeout must carry what the other side said**, so it now reports both halves separately, because they want
opposite fixes:

- the multiplexer says what the CHANNEL has been doing, **counted in bytes off the carrier rather than in
  completed frames** — `Not one byte has arrived since this request was sent, so the router answered nothing at
  all` versus `1382 byte(s) have arrived since this request was sent, the last 250 ms ago, without completing a
  frame — so a reply is being delivered and is either huge or trickling`, each followed by the frame history
  (`no frame at all has arrived on this channel since it opened` for a dead connection, `the channel has read
  412 frame(s), the last 30 ms ago` for a live one). Frames alone cannot draw the distinction: a frame is
  counted only when it is whole, so a reader parked mid-message and a reader waiting on silence look identical
  on a frame count right up to the point the difference stops mattering — which is why
  `IWinboxM2Channel.BytesReceived` exists;
- the `getall` cursor loop adds how much of the TABLE arrived — `timed out after 30000 ms with 8400 row(s) from
  3 completed page(s)`, which separates "this table is bigger than the deadline" from "the request never got
  going".

**There is no page-size knob, and `maxObjs` is not one.** `ufe0018` reads like one and the `.jg` says
otherwise: only three windows declare `maxobjs` (routes, connections, proxy cache) and each pairs it with a
`maxobjsmsg` — "There are too many records to show them all" — so it is a **cap the router refuses past**,
not a page boundary. Asked directly (RouterOS 7.23.2, `/log` = handler `[3,4]`, ~1000 rows), values of
0/10/50/200/10000 all produced the identical five pages of 208/201/209/205/177: the router picks the page
size and ignores `ufe0018` for it. `tik4net.integrationtests/Protocols/Tests/G2MaxObjsProbeTest.cs` is the
probe.

So the read stays proportional to the table, and the only honest client-side move is to **fail rather than
truncate**. The cursor loop is bounded for the whole read (each page gets what is left of it) and throws when
the budget runs out, naming how many rows from how many completed pages are being discarded.

**The whole-read budget is four times `ReceiveTimeout`, not one.** A paged read is not one round trip and
`ReceiveTimeout` bounds one, so a budget equal to a single `ReceiveTimeout` would fail a 14-page read whose
pages are each answered well inside it. The factor covers a router that pauses mid-table and then finishes it
normally, which a starved router does for tens of seconds at a time (see below). A multiple rather than a fixed figure, so shortening
`ReceiveTimeout` to fail fast still shortens the read instead of being silently overridden
(`WinboxNativeM2Operations.PagedReadBudgetFactor`). Re-sending the stalled page is *not* part of the
mitigation and was measured not to work: the handler queues the repeats and answers all of them, none sooner
than the original would have arrived, so a bounded retry count only converts a recoverable pause into a hard
failure. Nor does the read stop at a budget of its own and return the pages that fit: a short list is
indistinguishable from a router that has that many rows, which is the one outcome worse than the timeout. For a table this size on a busy channel, raise `ReceiveTimeout` or read
it over a transport that can filter router-side.

### 29.1 Webfig never reports a failed read because it has no deadline to miss

Worth knowing before treating webfig as the standard to match: it does not survive the mid-table pause, it is
simply built so the pause is not an error. `ObjectMap.getall()` in webfig's own `master-*.js` (served by the
router under `/webfig/`) sends the same request we do — `uff0007` = `getallcmd`, `ufe000c` = `0x10000005`
OR-ed with the window's `refetchonopen`/`refreshfilter`, `ufe0018` = the window's `maxobjs`, following
`ufe0003` and `mfe0015` exactly as we follow them — and then:

- **it has no timeout of any kind.** `post(req, onreply)` waits for a reply or forever; the only failure path
  is an error status the ROUTER sends. So a minute-long pause is a table that is taking a while, not a failed read,
  and there is no message to show. A synchronous `IEnumerable` API cannot copy this — the caller is blocked on
  the call — which is why we have a budget at all, and why streaming (`IAsyncEnumerable`) is the shape that
  would make our behaviour match webfig's rather than merely tolerate the pause longer.
- **rows are rendered per page**, so a pause looks like a table that has stopped growing, not like a failure.
  We accumulate and hand back the whole list, so the same pause is either a longer wait or a discarded read.
- **its recovery is to start over, unbounded.** On error status `0xfe0004` it marks every row it holds dead,
  drops the map, and calls `getall()` again from the top. Only status `16646158` reaches the user, as
  `Failed to get all <maxobjsmsg>` — the too-many-records cap of §29, not a timeout.
- **a `getall` cannot overlap itself** (`if (this.getallinprogress || this.block) return;`), and a completed
  one re-arms after the window's `autorefresh` ms. This is the visible cycle of repeating reads, and it is also
  why a router pause looks from outside like *traffic stopping altogether*: the in-flight paged read blocks the
  next one, so nothing is sent until the stalled page answers. A filter Apply changes none of that — it sends
  nothing — so a pause observed right after Apply is the pause of §29, coinciding with it rather than caused
  by it.

Webfig also `subscribe`s to each window (`uff0007` = `0xfe0012`) and re-reads on a change notification that
carries no rows, so its traffic is autorefresh plus notifications; neither is a filter round trip.

### A page can be answered tens of seconds late when the router is not being run

A `getall` continuation is normally answered in ~120–150 ms, and the whole 1672-row mangle table over TCP
8291 is 14 pages in 2.0–4.2 s. On a **starved** router that same continuation can go unanswered for tens of
seconds and then be answered normally, or not within any budget at all. The starvation is the router's
hypervisor, not RouterOS: a CHR given more vCPUs than the host can place is not scheduled for tens of
seconds at a time, and nothing inside it runs meanwhile — including the timers that would retransmit. See
[findings-router-throughput-ceiling.md](findings-router-throughput-ceiling.md#it-was-the-lab-vms-vcpu-count),
which is where that was established across every transport; the M2 paged read is one place it surfaces.

Measured on an idle CHR 7.24.2 with **2 vCPUs**, 2026-09-07: 50 consecutive full-table reads, no stall, and
the largest gap between socket reads in any of them **712 ms**. The same probe against the same table on the
same host with 16 vCPUs stalled roughly one read in six, with pauses of 21.8 s, 52.8 s and past a 120 s
whole-read budget. Those figures and the shapes they came in are in
[winbox-native-m2-protocol-history.md](winbox-native-m2-protocol-history.md).

So a paged read that pauses is reporting on the router's scheduling, not on our request or on a poison row:
the request goes out, our reader is parked in a blocking 2-byte read at a clean frame boundary with an empty
buffer, and **not one byte arrives** for the whole pause. Two consequences for the client are permanent, and
neither depends on how the lab is provisioned:

* **The read is bounded as a whole, not per page.** A 14-page read is 14 round trips and `ReceiveTimeout`
  bounds one, so a budget equal to a single `ReceiveTimeout` would fail a read the router is completing
  normally. See the budget paragraph above.
* **Asking again does not make a page arrive sooner.** With a 2.5 s per-page deadline and the same
  continuation re-sent under a fresh request id, the router answers **every** queued request, in order, once
  it unblocks — one pause absorbed three re-sends and was then followed by three separate replies. The
  handler is blocked, not the request lost. A raw reader that takes "the next frame" as the reply therefore
  runs permanently one behind: a 1672-row table read back as 2391 and 3400 rows, reported as success.
  `WinboxM2Multiplexer` dispatches strictly by request id and drops unmatched frames, which is exactly what
  that id matching is for (and why id reuse at the 256 wrap matters).

### `wbxtcp.sock` is what attributes a stalled read

`wbxtcp.frame` cannot answer "did the router send anything?" on its own: it is emitted only once a frame is
complete, so a reader waiting for the rest of a partial frame and a reader waiting on silence look identical
on it. `wbxtcp.sock` emits a note per blocking socket read entered and a `Recv` per read that returned, so
the two separate cleanly — a trailing `read want=N` with no `Recv` after it is a router that sent nothing,
while a `Recv` short of its `want` is a frame arriving in pieces:

```
#1863   318,9ms  wbxtcp.sock   Recv    147B  got=147 147/147     <- final chunk of page 7
#1864   318,9ms  wbxtcp.frame  Recv  16722B  tag=0x06            <- page 7 complete
#1865   319,7ms  wbxtcp.sock   Note      0B  read want=2 into 0/2
#1866   321,9ms  wbxtcp.frame  Send    114B  tag=0x06            <- the request for page 8
```

The same signature at a smaller scale is the **normal** per-page cadence: each healthy page ends with a final
short chunk and then a ~100–150 ms wait in exactly that 2-byte read. Read the counts either side of it with
that in mind — a page frame is ~16.7 kB delivered in **255-byte chunks**, so one frame costs ~131 socket
reads and a whole read ~1850 of them, and a chunk arriving in two pieces is ordinary rather than a symptom.

`tik4net.integrationtests/Ip/Firewall/MangleNativeLegProbe.cs` is the probe; it needs a router carrying a few
thousand mangle rules and `TIK_PROBE=1`, and because the phenomenon it looks for is intermittent even when
present, a run of three proves nothing — use 20 or more.

**Both halves of the timeout message occur on a stalled read**, and the silent one dominates: `Not one byte
has arrived` in every stall of the 30-read sample that produced any, against a rarer `11680 byte(s) have
arrived ... without completing a frame`. That 11 680 is exactly 8 × 1460 — eight full-MSS segments — and has
come back byte-identical on separate stalls, which looks like a stopped TCP window; it has never been caught
with a socket trace on it, so it is a curiosity rather than a second mechanism.

## 30. One M2 key can carry two fields, and a list element can be a compound

Six decode rules, each read off `master*.js` or measured against the router's own API, that between them
closed the last of the value-level disagreements the path-map audit was carrying. Audit after:
`OK=148 KNOWN-GAP=7 MISMATCH=0 VALUE-DIFF=0 UNMAPPED=0`.

### One key, two fields — told apart by the wire type

`/ip/dhcp-client`'s window declares **`u12`** ('Add Default Route', a scalar enum) and **`U12`** ('DHCP
Options', a `multinumber` of references into `[43,5]`). Same M2 key `0x12`; only the TLV type separates them.

The router really does send both. A duplicate-tolerant TLV dump of one getall reply on 7.23.2:

```
0x12  u32[]  [4294967286,4294967285]      ← DHCP Options: the built-in hostname/clientid rows
0x12  u8     1                            ← Add Default Route: 'yes'
```

`M2Message.ParseAllFields` keys a record by its M2 key and was first-wins, so the second of the two was
dropped **at parse time** — `add-default-route` never reached the decoder at all, and `dhcp-options` inherited
its name. A duplicate whose ARRAYNESS differs from the one already stored is now filed under an
arrayness-qualified key (`WinboxM2Protocol.TypedKey`: bit 24 for an array, bit 25 for a scalar, above the
24-bit wire key space), and `WinboxFieldResolver` registers both spellings for exactly the keys two `.jg`
fields contest. Decode asks for the qualified key first and falls back to the plain one, so a window with no
such collision — nearly all of them — builds the map it always built, and the answer does not depend on which
of the two the router happens to send first. A duplicate of the SAME arrayness is still first-wins: that is
the catalog's own aliasing (`/system/resource` has 'freq' and 'CPU Frequency' at `u5`).

A sweep of the 7.23.2 catalog finds this shape in a handful of windows; the rest are cross-WINDOW collisions,
which the window scoping of §28 already resolves.

### A name belongs to the most specific window that claims it

`NTP Client` and `NTP Server` are two `type:'item'` windows on the SAME handler `[47,1]`, and each has an
'Enabled' — `b4` and `b6`. The singleton record carries both. Window scoping named `0x6` correctly for
`/system/ntp/server`, but the HANDLER map still named `0x4` 'enabled' too, and `DecodeRecord` takes the first
name it can use — so the answer depended on the record's field order, and `/system/ntp/server` reported
`enabled=true` where the API says `false`. `BuildKeyToApiName` is now first-wins on the NAME as well as on the
key; because it enumerates action → window → handler, the specific window wins.

### A list element can be a `union` or a `tuple`

`types.multi.tostr` renders each element through the ELEMENT type's own `tostr`, and two element types are
compounds whose parts live under keys of their own:

| Path | Field | `.jg` element | API |
|---|---|---|---|
| `/snmp/community` | `addresses` | `union{network u8/u9, network6 a16/u17}` | `::/0` |
| `/certificate` | `subject-alt-name` | `tuple sep:':' {enm u7f, union{ip6addr a7e, ipaddr u7d, string}}` | `IP:192.168.88.236` |

Both were falling through to the generic nested-message dump, which returns the first member and drops
everything else — `::` for the first, the bare `3965233344` for the second. `WinboxJgField.ElementParts` now
carries the parts, and the codec renders them webfig's way: `types.union.get` with `single:1` takes the first
member the element actually carries, `types.tuple.tostr` joins the parts with the declared `sep` and
contributes no separator for a part that renders empty.

The mask sibling means different things on the two network families, which is why they cannot share a
formatter: `types.network.tostr` runs a NETMASK through `len2netmask`, while `types.network6.tostr` is
`addr + '/' + (val[1]||0)` — the prefix LENGTH itself, and a bare address at 128.

### `multibits` is a `set` under another name

```js
types.multibits.get = function(attrs,obj){ var val=obj[attrs.id]; …
    for(var i=0;i<32;++i){ if(val&(1<<i)) a.push({0:i}); } return a; };
```

It has an `EnumMap`, so it was falling through to the SCALAR enum branch and reading the whole bitmask as one
member: `/ip/neighbor`'s `system-caps` of `0` — no bits, which the API prints as nothing — came back as
`other`, the member the map happens to hold at index 0. It now decodes exactly like `set`.

### A `postfix` is a unit the API puts in the value

webfig does not put `postfix` in `tostr`; the view paints it beside the input box. RouterOS's API has no such
split. `/ip/ipsec/profile`'s `dpd-interval` is an `enm` (`def:8`, `postfix:'s'`) whose only enum member is
`disable-dpd` at 0 and whose `c:[{type:'number'}]` child renders everything else — so 8 read as a bare `8`
where the API prints `8s`. A time postfix makes the number a duration: a value that falls through the enum map
on a `postfix:'s'` field, and a plain `number` with `postfix:'s'` or `'ms'`, render in RouterOS's compound form
(`/system/watchdog` `ping-timeout` is 60 on the wire and `1m` over the API; `/queue/tree` `burst-time` 0 is `0s`,
measured on 7.24.2; so do `/ipv6/nd` `ra-delay` `3s` and `/ip/neighbor` `age` `28s`). The declaration does not
say which seconds field the API prints bare: `/queue/type` `sfq-perturb` is `{number,postfix:'s'}` like
`ping-timeout` and prints `5`, so it is named in `WinboxRecordCodec.SecondsPrintedBare`. `'min'`, `'PPM'` and
the rest are units the API spells the same way WinBox does, and appending them would invent text the router
never prints.

A write takes the same spelling back: a duration that is not a word of the enum map goes out as the count of the
field's unit. What is smaller than the unit is cut off, as the API does (`dpd-interval=1s500ms` is stored as `1s`, and
`500ms` as 0, which is `disable-dpd`; 7.25.3).

### A `clocktime` is a time of day

`types.clocktime.tostr` is `interval2string(getTime(val))`, `getTime` being `val % 86400`, and `fromstr` is
`string2interval`: the wire carries seconds since midnight and the API prints and accepts `HH:MM:SS`
(`/system/clock` `time` 84043 is `23:20:43`). It also appears as the element of an `enm`: `/system/scheduler`'s
`start-time` is `{enm,map:{4294967295:'startup'},c:[{type:'clocktime'}]}`, where the map names the word and
every other value is a time of day — in both directions.

### A dropdown can draw from several tables

`values:{type:'pair',c:[…]}` merges sources, and `enm.pair.toString` asks each in declaration order until one
names the value. `/queue/tree`'s `parent` is `pair{pair{static global, dynamic [20,0]}, dynamic [20,12]}` —
an interface or another queue — so an id absent from the interface table is looked up in the queue table.
`WinboxJgField.RefHandlers` keeps every dynamic source in order (`RefHandler` is the first); the decode, the
reference prefetch and the name→id write lookup all walk the list.

A referenced table's row name is the field named `name` — or, where the table has none, the field its window
declares as `nameval`. `/queue/type` labels it 'Type Name', and `/queue/simple`'s `queue` resolves its queue-type
ids through it.

### Labels, members and units

* An enum MEMBER is normalized like a label but without the field-label override map: that map renames the
  interface counter labels 'Tx'/'Rx' to `tx-byte`/`rx-byte`, and a member called `tx` (`/interface/vxlan`
  `rem-csum`) keeps its own name.
* A contraction's apostrophe is dropped with the abbreviation dot: 'Don't Fragment' is `dont-fragment`.
* A `separate:1` tuple's parts are fields of their own and inherit the tuple's `postfix` when they declare
  none: `/queue/simple` 'Burst Time' `{tuple,postfix:'s'}` makes its upload/download halves durations, printed
  `burst-time=7s/9s`.

### Fields on a handler several windows share

**A path is decoded by its own window.** A handler's record carries the keys of every window on it, and the
handler's field map is all of those windows' fields: `/ip/settings`, connection tracking and neighbour discovery
share one handler, NTP client and server another, and a print decoded by the handler map returned 79 and 80 fields
the API does not print on the first two, and each NTP window's fields on the other. When the path resolves to a
window, the handler layer contributes only the keys no *other* handler-backed window of that handler declares
(`WinboxJgCatalog.GetOtherWindowKeys`); a path reached by `PathOverride` has no window and keeps the whole handler.
Interface subtype windows are not handler-backed (their fields never enter `[20,0]`'s map) and do not take part.
Measured on 7.25 by `WinboxNativeFieldScopeSweepTest`, which compares a plain `print` of every `[TikEntity]` path
with the API's on both native transports.

**A window field the API's menu does not print is left out by the path's alias set** (decode only, never the
write). Three rules, each entry measured on 7.25:

* `NotReportedTabs` — a tab of the window the API prints from another command: `/system/clock`'s Manual Time Zone
  (`/system/clock/manual`), `/ip/traffic-flow`'s IPFIX (`/ip/traffic-flow/ipfix`), `/ip/proxy`'s Status, Lookups,
  Inserts and Refreshes (`/ip/proxy/monitor`). Each field's tab is carried on `WinboxJgField.Tab`.
* `NotReportedNames` — a name the API's menu does not have, which the API's `get value-name=<name>` answers with
  "input does not match any value of value-name" (where a name it has but leaves unset answers an empty `!done`):
  `/interface`'s live rates and `type-id`, the generic Interface window's counters and the Ethernet window's link
  status on `/interface/ethernet` and `/interface/vrrp`, `/certificate`'s General Type, `/system/package`'s
  `installed` (`available` is derived from it first), `/user/group`'s flags, and `.about` on two singletons.
* `OmittedWhen` — name → the text it decodes to while unset, for a field the API leaves out until it holds
  something else: seeded rows of `/radius`, `/ip/dhcp-client`, the hotspot users and user profiles, IPsec mode
  configs and profiles, `/ppp/profile` and `/system/watchdog`, each read with the field unset and set. No rule
  of the catalog predicts it: an `opt:1` field at its zero is printed on other menus.

The rules apply to the path's own set only. `/interface/monitor-traffic` reads the interface window through
`/interface`'s set for the very rates `/interface` leaves out. For the same reason a child menu inherits an
ancestor's synthetic fields only when it resolves to the ancestor's handler: `/interface/bridge/settings`
(`[20,17]`) read the bridge's `auto-mac` key from the `/interface/bridge` set.

Measured on 7.24.2, each on a seeded row:

* **A flag key is consumed only when no other field owns it.** The decoder drops an opt/not field's flag key
  so it does not surface on its own. Two windows of one handler can disagree about that key: `/ip/upnp`'s
  interface list declares 'Forced External IP' `{opt b3, ipaddr u4}`, and the settings singleton declares
  'Show Dummy Rule' at `b3`. A flag key that another field decodes under a name of its own stays that field.
* **An interface subtype reads the base `/interface` set too.** Every subtype is a row of the generic `[20,0]`
  table, so a subtype with an alias set of its own is merged over the base set (its own entries win) and keeps
  the counter names and the `type`/`mac-address` synthetics.
* **A synthetic field shipped for an ancestor path ranks below the path's window.** `/interface/ipip`'s 'IP
  Tunnel' window declares 'Local Address' at `u3e9`, the key the base set's synthetic calls `mac-address`. A
  synthetic shipped for the path itself still outranks the catalog.
* **A bond prints every pane.** `/interface/bonding`'s 'Link Monitoring' deck puts ARP Interval / ARP IP Targets
  on the arp pane, and the API prints them on a mii bond too — unlike a logging action or a queue type, whose
  API prints only the row's own kind.
* **The state flag `0xFE0008` has two API names.** `inactive` on the routing tables (BGP connection and
  instance, filter rule, OSPF instance/area/template, routing rule), `invalid` on a VRRP interface.
* **Flags with no key of their own are derived.** `/ip/hotspot/profile`, `/user` and `/user/profile` `default` is
  the `*0` row (webfig declares the flag on the record id); `/ip/hotspot/ip-binding` `bypassed` is
  `type=bypassed`; `/ip/dhcp-server/lease` `blocked` is `block-access`, which shares its key.
* **A tuple under an option is one field named by the option.** The EoIP/GRE/IPIP 'Keepalive' is
  `{opt b7d4, c:[{tuple, sep:',', separate:1, c:[{interval u7d5},{number u7d9}]}]}`; the API prints
  `keepalive=10s,10`, and nothing while the flag is down. `separate:1` does not split it — its parts carry no
  names. A tuple whose parts are all `number`/`interval` is written by splitting on the separator (one u32 per
  part, plus the option flag); any other tuple is refused, because a part such as an IPv6 address can contain the
  separator itself.

### Two boxes, one API field: `address:port`

`/ip/hotspot/profile` has 'HTTP Proxy' (`u83`) beside 'HTTP Proxy Port' (`u84`) exactly as it has 'SMTP Server'
(`u87`) beside nothing — and the API prints `http-proxy=0.0.0.0:0` against `smtp-server=0.0.0.0`. Nothing in
the `.jg` says the two boxes are one field, so the pairing is shipped per path
(`WinboxFieldResolver.AddrPortPairs`). The port key rides in the synthetic field's `MaskKey` — the same
"my value needs a sibling" slot a `network`'s netmask uses — and is consumed, so it does not also surface as a
field the API never reports.

Where the `.jg` does say so, the type is `ipaddrandport` with the port at `portid`: RouterOS 6's Connections window
(`u7`/`u9`, `u8`/`ua`, `ub`/`ud`, `uc`/`ue`) and the sniffer's connections on 6.x and 7.x. `types.ipaddrandport.tostr`
is the address plus `:port` only when the port is non-zero — an ipencap connection, which carries no port, prints the
bare address, as the 6.49 API does. RouterOS 7's Connections window has plain `ipaddr` fields and separate port
fields instead, matching the 7.x API's `src-port`/`dst-port`.

### A firewall group is one API field

The filter, raw and mangle windows draw several matchers as a `group` of boxes the API prints as one value
(7.24.5, every value moved over the API and the record read back):

| API field | API spelling | keys |
|---|---|---|
| `limit` | `[!]rate[/period],burst:mode` — `!10,5:packet`, `7/1h,3:packet` | opt `b1a0`; rate `q87` under the not `be4`, period `u11` (seconds, `1` left out of the text), burst `u12`, mode `u86` (packet/bit = 0/1) |
| `dst-limit` | `rate[/period],burst,limit-by/expire` — `30,5,dst-address/1m` | opt `b1a4`; rate `u36`, period `u39`, burst `u37`, limit-by `u38` (dst-address/dst-address-and-port/src-address/src-and-dst-addresses/addresses-and-dst-port = 1/3/4/5/7), expire `u3b` in hundredths, always printed |
| `tos` | `[!]value[/mask]`, upper-case hex — `!0xBC/0xF0`, `0xA` | opt `b1c7`; value `u1c9` under the not `b1c8`, mask `u1ca`, left out at its default `0xFF` |
| `ipsec-policy` | `direction,policy` — `in,ipsec` | opt `b1c5`; `u84` in/out = 0/1, `u85` none/ipsec = 0/1. The window's tuple joins them with `:` |

The catalog reads each box as a field named after its label (`burst`, `mode`, `extra-burst`, `limit-by`, `expire`,
`tos-mask`), so each of the four is a synthetic field shipped for the three paths
(`WinboxFieldResolver.FirewallLimit`, …), and its other keys are consumed: a row native wrote carries the period
`u11=1` that an API write leaves out, and the window's own `limit` tuple took the name whenever the frame listed that
key first.

Raw takes `!` on `in-bridge-port`, `out-bridge-port`, both bridge-port lists, `limit` and `packet-mark` like the
filter, though the Raw window draws no box for the bridge ports or the packet mark at all. A raw rule carries them in
the filter window's keys — `in-bridge-port=!ether1` is `{b1b0, bd1=true, u54=2}`, `in-bridge-port-list=!all`
`{bbb8, b7d0=true, u44c}`, `packet-mark=!x` `{b19a, b1d=true, s1e}` — and the filter's `realm` is mangle's
undeclared `u7e` with flags `b1c2`/`be0`.

The same keys and spellings hold on 6.49.13 and 7.21.5: `limit`, `dst-limit` and `ipsec-policy` on all three menus,
and raw's `in-bridge-port` and `packet-mark`, are written over native and read back as the API prints them on every
lab router (`IpFirewallTest.TheGroupedMatchersRoundTripOnEveryVersion`). `tos` and `realm` are 7.x fields.

### Keys and words no window gives

Each pairing below was made by setting the value over the API and naming the one key that moved (7.24.2), read
with getall flags `0x10000007`:

| path | API field | key | wire |
|---|---|---|---|
| `/interface/ethernet` | `cable-settings` | `0x3F5` | short/standard/default = 0/1/2 |
| `/interface/bridge` | `auto-mac` | `0x65` | bool |
| `/interface/l2tp-server/server` | `accept-proto-version` | `0xDF` | all/l2tpv2/l2tpv3 = 0/2/3 |
| `/interface/l2tp-server/server` | `accept-pseudowire-type` | `0xDE` | all/ether/ppp = 0/5/7 |
| `/ip/settings` | `icmp-rate-mask` | `0x1C` | number, printed `0x1818` |
| `/ip/firewall/connection/tracking` | `active-ipv6` | `0x2F` | bool, read-only |
| `/ip/ipsec/peer` | `responder` | `0xE` | bool, read-only |
| `/interface/wireguard/peers` | `rx`, `tx` | `0x3F3`, `0x3F4` | u64, read-only |
| `/ip/address` | `actual-interface` | `0x5` | interface id, read-only |
| `/interface/vrrp` | `connection-tracking-mode` | `0x17` (u32, beside a bool) | passive-active/active-active = 0/1 |

Some labels the window does declare are spelled differently: wireguard peers' 'Endpoint' is `endpoint-address`, a
lease's 'DHCP Options' is `dhcp-option`, CAPsMAN provisioning's 'Slave Configuration' is `slave-configurations`,
and the Queue Tree's 'Avg. Rate' / 'Avg. Packet Rate' are `rate` / `packet-rate`. A package's `available` is webfig's
inverted flag on the Installed key.

A tuple of two unnamed parts under an `X/Y rest` label is two API fields. The IPv4 Connections window's
'Orig./Repl. Bytes' `{tuple, c:[{bigbytes q20},{bigbytes q24}]}` is `orig-bytes` and `repl-bytes`, the same holds for
its rate, packet and fasttrack pairs, and a bridge port's 'Tx/Rx BPDU's' is `tx-bpdu` and `rx-bpdu` (a trailing `'s`
is dropped). No API name contains a `/`. The same window has the 'Hw. Offload' flag on `b1f` and the original packet
count on `q1f`, and one record carries both: two fields on one key are told apart by their KIND — array, bool or
other scalar — not only by arrayness, and the parser files the second under its kind-qualified key. A connection's
`gre-key` rides the undeclared `0x15`, its 'helper used' flag is `uses-helper`, and a bridge port's status 'External
FDB' is `external-fdb-status`. That tab's 'Hw. Offload' (`bd7`) is not the API's `hw`: on a seeded ether port the API
printed `hw=true` where `bd7` read false.

An IPsec active peer's window declares 'Side' `{enm b5: initiator, responder}` and a 'Responder' flag on the same
`b5`, so `responder` is derived from `side`; its `spii` and `spir` are the undeclared strings `0x15` and `0x16`.

Three record-level spellings:

- **`comment`** is the string `0xFE0009`, present on every row and empty on a row with no comment, where the API
  prints nothing (RouterOS has no empty comment: `set comment=""` clears it). An empty one is dropped.
- **`.about`** is the string list `0xFE001C`, present on every row and empty unless the router has a note — a DHCP
  server on an interface with no address carries `[No IP address on interface]`.
- **The all-ones marker can be a value.** A field declaring `def:4294967295` normally reads that number as not set,
  but `/caps-man/manager`'s `certificate`/`ca-certificate` print it as `none` and `/certificate`'s `trust-store`
  prints it as `all`, and the same word writes it back.

`.nextid` is the API's cursor for an ordered list, not a property of a row, and no other transport prints it.

### What is left, and why it is not decode work

Three paths still disagree on a value, and on two of them the API is the side that knows less:

- **`/routing/table` `fib`** — a valueless presence flag over the API (`fib=`), which the mapper can only read
  as `false`. Native reads the router's own bool and says `true`. Making native match would be discarding a
  correct answer to reproduce a lossy one.
- **`/system/ntp/client` `system-offset`** — a whole-millisecond `integer` on the wire where the API reports
  fractions (`-23` vs `-23.622`), and it drifts constantly. `freq-drift`, which the wire carries as a
  `fixedpoint`, agrees exactly.
- **`/interface/ethernet` `auto-negotiation`** — WinBox's field is the LINK's live state
  (`not-available` on a CHR's virtual NIC), the API's is the SETTING (`true`). Two fields, one label.

API fields native does not report, and what stands in the way (7.24.2, CHR):

- **`managed`** (bridge, bridge port, bridge VLAN, logging rule and action) — WinBox has no such field: the Log
  Actions window offers no Managed column or filter while it does offer Default, and no record carries a key that
  could be it. Every row on the lab reads `managed=false`.
- **Tracking `active-ipv4`** — true with conntrack set to `no` as well as `auto`, so no key moves with it.
- **`/interface` `fp-rx-byte`, `fp-tx-byte`, `fp-rx-packet`, `fp-tx-packet`, `fp-rps-drop`** — five unnamed
  `u64` keys (`0x10100`–`0x10103`, `0x10105`) all read 0 without fast-path traffic, so their order is not measurable.
- **Bridge port `rx-tc`/`tx-tc`** (probably `0xE2`/`0xE3`, both 0), **`hw`** (not the status 'Hw. Offload';
  needs `hardware-offload` toggled on an active ether port) and **`debug-info`** (no key in the record).
- **`/file` `contents`** — not carried by a list read.

### A normalized label is right until it merges two members

Every `.jg` label is normalized — lowercased, whitespace folded to hyphens, abbreviation dots dropped — and
that is what makes a label match the API's spelling at all (`'as username'` is `as-username`, `'key 0'` is
`key-0`). A handful of enum maps distinguish their members by exactly those characters. A sweep of the whole
7.24 catalog finds three, and in all three the RAW label is what RouterOS prints and accepts:

| map | labels | normalized | why they collide |
|---|---|---|---|
| `/interface/wireless/security-profiles` 'MAC Format' | 14 | 6 | the same seven formats twice, upper then lower — and the case selects how the MAC reaches the RADIUS server |
| `/ip/hotspot/profile` 'MAC Format' | 7 | 6 | `'XX XX XX XX XX XX'` and `'XX-XX-XX-XX-XX-XX'` fold together |
| 'Rate' | 13 | 12 | `'2.5Gbps'` and `'25Gbps'` both fold to `25gbps` — the dot rule. The API prints `rate=1Gbps` |

So a map whose labels would merge keeps them raw; the detection is from the map itself, not a per-field list,
so a new such map on a later RouterOS needs no code change. On the write side an EXACT match now wins and the
case-insensitive comparison is only a fallback: matching insensitively in one pass returns whichever member
comes first, so every lowercase MAC format was written as its uppercase twin — accepted, answered, and a
different setting from the one asked for.

### A tuple is two API fields

`/interface/wireless/security-profiles`' Static Keys tab declares each key as `type:'tuple'` — `'Key 0'` …
`'Key 3'`, `'St. Private Key'` — holding an unnamed `enm` (the algorithm) and an unnamed `secret` (the key),
where RouterOS splits every one into two fields. The record carries them: with `mode=static-keys-required`
and `static-algo-0=40bit-wep` a getall answers `0x7=1` and `0xB=…`. Named per element (u7/sb, u8/sc, u9/sd,
ua/se, u10/s11), with the algorithm's map spelled the way the router spells it — the `.jg` says
`'104 bit wep'`, which normalizes to `104-bit-wep`, a value RouterOS refuses.

One is left, and it is not a decode question at all: `/routing/bgp/advertisements`. WinBox reaches
advertisements only through the BGP session window's *Dump Adv.* action —
`{title:'Dump Adv.',type:'doit',path:[44,33],cmd:9,c:[…,{name:'Save To',type:'string',id:'s2c2035'}]}` —
a command that writes a **file**. There is no window listing advertisements, so there is nothing to
`getall`. The transport says so: a path in `WinboxHandlerMap.NoWinboxWindow` raises
`TikPathNotMappedException` with "has no WinBox window … this is not a mapping gap", instead of the
"add a `PathAlias`" advice that fits a genuine mapping gap and would send a caller looking for a window
that does not exist.

`/system/health` was on that list and is not any more. Its reason said `state` and `state-after-reboot`
were "API-only fields with no WinBox equivalent"; the router sends both. A getall on `[24,14]` answers
`0x8=bool:False 0x9=bool:True` against the API's `state=disabled state-after-reboot=enabled`, and the
pairing was confirmed by setting `state-after-reboot=disabled` and watching `0x9` go True → False while
`0x8` stayed put (`0x8` is the read-only one — `/system/health set` tab-completes to `state-after-reboot`
and nothing else). Neither `[24,14]` window declares those keys — 'Settings' is fan control, 'System
Health' is the x86-gated voltages and temperatures — and the decoder drops keys nothing names, so the path
read as `caps` alone. They are supplied as SYNTHETIC fields carrying key, wire type and enum map, so they
read, resolve and write like catalogued ones. Note the two bools are spelled as words: a mapped value is
now written at the field's own wire type, because a `u32` on a bool key is a request the router accepts,
answers and ignores.

The board-gated sensor half of that window stays genuinely empty on a CHR — as it is over the API.

`/ip/route` and `/interface/wireless/sniffer` were on that list and are not any more (G3.4, G3.5). Both
were the same mistake in two costumes: the path named a window that shares a handler with the one the API
prints, so the read succeeded and answered from the wrong table. The sniffer named the running capture's
statistics rather than its settings; `/ip/route` named the hidden `All Routes` base rather than the IPv4
subtype over it, so it returned the IPv6 routes as well and carried only the columns the list view
sketches.

The routes window also lists a route a routing filter **rejected** — `contribution=filtered`, inactive — which the
API's `/ip/route print` leaves out and shows only under `/routing/route` (`filtered=true`). Measured on 7.24.4 with two
BGP routes rejected by an input filter: the API printed 2 routes, the window 4. The native read drops those rows for
`/ip/route` (`RowsTheApiHides` in `WinboxNativeConnection`); `/ipv6/route` is unmeasured and keeps them. Besides the
API's fields, native reports `belongs-to` (`dhcp` / `connected` / `bgp-IP-<peer>` …), `contribution`, `rtype` and
`afi`, which the API does not print for this path.

## 31. A field written with the wrong wire type is accepted and ignored

RouterOS reads the **type byte**, not just the value. A `u64` field written in the `u32` form
(ftype 1 instead of 2) is taken, answered with status 0, and dropped — the write reports success and
the value on the router does not move. The value fitting in 32 bits changes nothing; it is the type
that is checked.

That is what made `/queue/simple`'s rate fields look read-only. They are not: the encoder resolved
them to the right keys, produced bytes, and sent the wrong shape.

```
[encode] upload-max-limit -> key=0xD8 value='5000000' wire=u64 ui=bigunit ro=False
```

**The reach, surveyed against the live 7.24 catalog: 356 writable fields are `u64`** — every rate and
limit on `/queue/simple` and `/queue/tree`, the hotspot and PPP transfer limits, interface `speed`,
the accounting counters. None of them could be written over native.

The rest of the encode table was surveyed at the same time, and nothing else has this shape:

| Wire type | Writable fields | Encoder |
|---|---|---|
| `u32` | 7246 | u32 — correct |
| `string` | 2796 | string — correct |
| `bool` | 2461 | bool — correct |
| `u64` | 356 | **was u32; fixed** |
| `raw` / `addr` / `ip6` | 287 / 181 / 82 | typed encoders — correct |
| `u32[]`, `addr[]`, `string[]`, `raw[]`, `ip6[]` | 506 / 344 / 123 / 17 / 2 | array encoders — see §32 |
| `?` (unknown prefix) | 48 | all `multibignumber` byte/packet counters; nothing writes them |
| `dur`, `time`, `i32` | none | share the u32 branch, which no live field exercises |

The array types were the one remaining gap, and a **loud** one — a write to a list-typed field threw
`WinboxFieldResolutionException` rather than silently doing nothing, which is how `/queue/simple`'s
`target` was found. They are encodable now; §32 has the wire shapes and what still refuses.

**The test that catches a regression here has to read back over a DIFFERENT transport.** A native write
followed by a native read passes on a router that never stored the value, because the failure is in what
was sent, not in what was decoded.

## 32. The list and bitmask shapes, and what each one is on the wire

Everything RouterOS spells as a comma-separated value is one of a handful of shapes, and the `.jg` UI type
says which. They divide into two families that look alike in the API and are nothing alike on the wire.

### 32.1 The array family — one key, one array TLV

Read from `master*.js`'s own writer, not from the shape of a captured frame:

| Wire type | Type byte | Layout |
|---|---|---|
| `bool[]` | `0x80` | count(2B) + 1 byte per element |
| `u32[]` | `0x88` | count(2B) + 4 bytes per element |
| `u64[]` | `0x90` | count(2B) + 8 bytes per element |
| `ip6[]` (FT_ADDR6_ARRAY) | `0x98` | count(2B) + **16 fixed bytes**, no per-element length |
| `string[]` | `0xA0` | count(2B) + per element: length(2B) + UTF-8 |
| `addr[]` (FT_MESSAGE_ARRAY) | `0xA8` | count(2B) + per element: length(2B) + a whole `'M2'` submessage |
| `raw[]` | `0xB0` | count(2B) + per element: length(2B) + bytes |

The count and the element lengths share one width, taken from the type's size flags — 1 byte for the short
form, 2 for the normal one, 4 for the long one. (webfig's `raw[]` *writer* has the two the wrong way round;
its reader agrees with every other array, and the reader is what RouterOS agrees with.)

What an ELEMENT means is the element type's business, never the list's: `types.multistring`,
`multiipaddr`, `multiip6addr` and `multiraw` all `inherit(types.multinumber)` and differ only in what one
element is. So an `ipaddr` element is the same u32 a scalar `ipaddr` is, a `macaddr` element the same six
bytes, and an `addr` element the same nested submessage — the scalar encoders are reused rather than
re-derived, which is what keeps the allow-mask rules and the refusal of an unencodable `%iface` qualifier
in one place.

**An empty list is the empty array, not a dropped field.** A key the router is not told about keeps
whatever it already holds, so a clear that sends nothing reports success and changes nothing.

### 32.1.1 A message array's element is a whole submessage, and it has four shapes

`addr[]` in the prefix table is `FT_MESSAGE_ARRAY` — every element is its own `'M2'` message — and what
that message holds is what the `.jg` says the element type is:

| Element | Shape | Live field |
|---|---|---|
| `addr` | the `addr` compound, one sub-key per address FORM | `/ip/dns` `servers` |
| one leaf | the value at the leaf's own key | `/snmp` `trap-interfaces` (one interface id) |
| `union` | the same, with a key per FAMILY; the element carries exactly one | `/queue/simple` `target` |
| `tuple` | the parts in `.jg` order, each at its own key, joined in the text by `sep` | a switch port's `priority-to-queue`, `3:1` |

A part is encoded by the rules its scalar counterpart uses, in the same order: a static map, then a
dropdown lookup, then the wire type. A `union` tries its families in `.jg` order and takes the first that
can hold the value — the mirror of `types.union.get`, which reads back the first one present. A `tuple`
may arrive with FEWER pieces than it has parts (`types.tuple.tostr` omits a part that renders empty) but
never more.

A part's map matters as much as the field's: `/snmp`'s trap-interfaces is one dropdown per element, and
without resolving it the field read as `2` where the API prints `ether1`.

**A wrapper is not a value.** `{type:'not',id:'b1',c:[…]}` carries an id of its own, so a rule that reads
"the element has an id, that is where the value goes" writes the caller's number into the NEGATION FLAG
and drops the value — the shape of a firewall address that reached the router as a rule
matching everything. The wrapper is therefore UNWRAPPED — the inner node is the element, and the wrapper's
id is remembered as a flag key — and a single leaf is only taken as the value when its type is on a
**whitelist** of value types.

### 32.1.2 A `not`-wrapped element negates one entry, and the flag rides inside it

`types.not.tostr` renders the element as `(flag ? '!' : '') + inner.tostr(…)`, so the flag sits in the
element's own submessage beside the value. That is a third, distinct place a `!` can live, and the three
are not interchangeable:

| Shape | Where the negation is | Scope |
|---|---|---|
| a scalar's `NotKey` | a sibling bool of the field | the whole value |
| `multitristate` / `multitristatearray` | a second KEY (`maskid`) or a second ARRAY (`oid`) | one member |
| a `not`-wrapped element | a bool INSIDE the element's submessage | one element |

`/tool/sniffer`'s filters are the live family — seventeen fields, on hardware as ordinary as a CHR.
`filter-ip-address="!192.168.251.0/24,10.0.0.1/32"` is one message array of two elements carrying
`{b1=true,u2,u3}` and `{b1=false,u2,u3}`. The flag is written **both ways round, never only when true**: a
key the router is not told about keeps what it holds, so an omitted `false` leaves a stale `!` on an
element being rewritten as plain — and `false` is what the router itself sends back.

The inner leaf can be any value type, including a `macnetwork` (six address bytes at `id`, six mask bytes
at `maskid`). RouterOS prints that mask even when it is the all-ones one —
`filter-mac-address` reads back `AA:BB:CC:DD:EE:FF/FF:FF:FF:FF:FF:FF` — where webfig's own `tostr` hides
it; the API's text is what this codec answers in.

### 32.1.3 `multinetwork` is a list of PAIRS, and where the halves live is the field's business

`types.multinetwork` inherits `types.multinumberrange`, and `types.multimacnetwork` inherits it in turn:

| The field | Layout |
|---|---|
| has a `maskid` | two PARALLEL arrays, one entry each per element (`id[i]`, `maskid[i]`) |
| has none | one FLATTENED array, `[a0,b0,a1,b1,…]` |

What the second half MEANS is the ELEMENT's business, exactly as on a scalar: the range END when the
element declares `range:1`, a netmask otherwise (`types.network.tostr` reads `attrs.range`).

`/ip/pool`'s `ranges` is the flattened, ranged form. A pool of
`192.168.251.10-192.168.251.20,192.168.252.5,192.168.253.0/24` arrives as six u32s, and the last pair is
`192.168.253.0`–`192.168.253.255`: **the router expands a prefix into a range and the API re-collapses an
exactly-aligned one on the way back**, which is why the text round-trips even though the wire form does
not remember which way it was written.

The parallel mask array is not a field of its own — it holds the second half of every element of the one
list the API prints — so it is consumed by its owner rather than reported beside it.

### 32.1.4 Two fields of one window can share a label, and the tab is what tells them apart

The packet sniffer has a streaming `Port` (a number) and a filter `Port` (a list of port matches). The
catalog is first-wins per handler, so the second was reachable under **no name at all** — not a wrong key,
no key. The tab it sits under is what distinguishes them, and is what RouterOS spells the second with:
`filter-port`. The qualified name is registered only for the LOSER of a collision, so no name that resolved
before changes meaning. (This is the same rule the deck panes already use for `memory-stop-on-full` vs
`disk-stop-on-full`, one level further down the window.)

### 32.1.5 Some tabs prefix their fields, and nothing in the catalog says which

`/interface/vlan` has `loop-protect`, `loop-protect-send-interval` and `loop-protect-disable-time`; the
catalog has a tab called `Loop Protect` holding fields labelled `Loop Protect`, `Send Interval` and
`Disable Time`. `/interface/bridge` does the same with `MLAG`: `Peer Port`, `Priority` and `Heartbeat` are
`mlag-peer-port`, `mlag-priority` and `mlag-heartbeat`.

**It is not derivable.** On that same bridge window the `STP` tab is written identically —
`{name:'STP',type:'tab'}` against `{name:'MLAG',type:'tab'}`, neither carrying an attribute — and STP's
fields are *not* prefixed: the router calls them `protocol-mode` and `priority`. Across the 7.24 catalog
there are 337 tab declarations and the only attributes any of them carry are `inline`, `combine` and `on`,
none of which correlates. So the prefixing tabs are a **shipped list**
(`WinboxFieldResolver.TabPrefixed`), read off the router with tab completion, exactly like the deck-pane
list in §27.1 and for the same reason.

Unlike §32.1.4 above, this prefix is applied unconditionally rather than only to the loser of a collision:
these fields carry it whether or not anything else claims the bare name. It also *settles* a collision the
old rule could only resolve arbitrarily — the bridge labels two different fields `Priority`, one under STP
and one under MLAG, and first-wins gave the name to whichever was read first.

Missing entries surface in the transport audit as an `api-only` name with the unprefixed label reported
beside it (`loop-protect-disable-time?=disable-time`). Adding the two known tabs took the native
field-name shortfall from 113/1328 to 102/1328.

### 32.2 The bitmask family — one number, sometimes two

| UI type | Members from | Negation |
|---|---|---|
| `set` | a static `.jg` map, or a TABLE (`values:{type:'dynamic',path:[…]}`) | `maskid`, when the field has one |
| `multibits` | a static `.jg` map | none in the live catalog |
| `multitristate` | the ELEMENT type's map (`c:[{type:'tristate',values:…}]`) | `maskid`, always |
| `multitristatearray` | the element type | a second ARRAY key (`oid`) |

The bit INDEX is the member's numeric identity: the map key for a static map, and the referenced row's
`.id` for a table-backed one (webfig's `SetView` keys its checkboxes by `obj.ufe0001` and ORs `1<<id`).

A tri-state's members are declared on the element, not on the field, so a catalog that stops at the field
finds no map at all and the whole bitmask reaches the caller as a bare number — `tcp-flags` read as `2`
where the API prints `syn`.

**Order on the way out:** the router prints the plain members first and the negated ones after, each in bit
order. `tcp-flags=!fin,syn,!urg,ack` reads back `syn,ack,!fin,!urg` (7.24).

**Order on the way in — the mask is what the write DENIES, not what it omits.** Measured on 7.24, both
directions: `/user/group set policy=read,write,winbox` on a group that already had `test` keeps `test`, and
an `add` with `policy=read,test` comes out with every other member denied because the ROUTER fills the rest
in. So a write sends the members it names — grants in the value key, `!`-members in the mask — and nothing
else. WinBox's own editor always sends the complete checkbox state instead, because it always has it; doing
the same from a client turns `policy=read,write` into a rewrite of all seventeen permissions.

A table-backed set that cannot read its member table **refuses**. Every token would miss, and the field
would go out as a clean, well-formed zero — a write that reports success and leaves the group allowed
nothing.

### 32.3 A dropdown's name and a bit set's member name are different fields

A window declares which of its fields is the row's display value (`nameval`). Usually that is the field
called `Name` and the distinction never surfaces. The policy table `[13,3]` is where it does: its `Name` is
the sentence *"read router configuration"* and its `Alias` is the word the API prints, `read`. Bit-set
members are therefore read by `nameval`, kept in their own cache next to the ordinary id → name map of the
same table — six handlers in the 7.24 catalog have a `nameval` that differs from a `Name` field they also
have.

### 32.4 What has no encoder, and why each one is left

Counted by a structural walk over the whole 7.24 catalog — all eighteen plugins the lab router serves,
which is not the same thing as the files a fetch happened to write that day: the plugin cache is
content-addressed, so a plugin unchanged since the previous version keeps its old file. Read the router's
own `list` to know which files are the current set.

| Shape | Fields | Why |
|---|---|---|
| `multilinestring` | 27 | not a list: `inherit(types.string)`, overriding only the view. Encodes as the string it is |
| `stringarray` | 4 | all `ro:1`; read-only, and read as the string array they are |
| `numbertable` | 2 | a read-only table of named columns, both on radio hardware |

`multibignumber` and `multinetwork6` were on this list and are not any more — see
[§32.5](#325-the-two-that-came-off-the-list). `numbertable` is declared only in `wlan6.jg`; the router
serves that plugin whatever its hardware, but a CHR never sends a value for one. A newer wireless plugin
build adds a `gridmultinumber` (a tx-power grid) that this one does not have.

### 32.5 The two that came off the list

**`multibignumber` (the `Q` prefix).** webfig declares the whole prefix→ftype mapping in one literal —
`id2int={b:0<<27,u:1<<27,q:2<<27,a:3<<27,s:4<<27,m:5<<27,r:6<<27,B:16<<27,U:17<<27,Q:18<<27,A:19<<27,
S:20<<27,M:21<<27,R:22<<27}` — so `Q` is `FT_U64_ARRAY`, type byte `18<<3 = 0x90`. Two holes met on this
one shape:

* `WinboxJgCatalog.Prefix` had `q` and not `Q`, and its lookup falls back to the type `"?"` rather than
  failing. The field was still registered, under its own name and its own key; it simply had a type no
  encoder or decoder could act on.
* `M2Message.ParseAllFields` had no case for `0x90`, so the value was skipped. `SkipTypeBytes` has always
  known the layout, so the frame stayed in sync and nothing looked wrong — the field just never arrived.

The 7.24 catalog declares 50 of them, on switch-port statistics, `/container`, an MPLS/TE window and the
bandwidth test. Reading their values needs hardware this lab has not got (a CHR has no switch chip), which
is why the tests are at the wire and catalog levels; what an element MEANS follows from webfig alone
(`types.multibignumber = inherit(types.multinumber)`, `types.bignumber = inherit(types.number)`).

Adding the prefix cannot rename an existing field, and that is measured, not assumed: building the catalog
from the whole 7.24 set before and after gives 8517 handler+name pairs both times, 0 added and 0 removed,
with 48 changing type from `"?"` to `u64[]` and nothing else changing at all.

**`multinetwork6`.** `inherit(types.multinetwork)` — the same list of (address, sibling) pairs, over
sixteen-byte addresses in an `FT_ADDR6_ARRAY`, with the sibling holding the PREFIX LENGTH itself rather
than a netmask (there is no 128-bit mask to fit in a u32). Both fields the catalog declares are on
`/tool/traffic-generator/packet-template`, which a CHR does have, so this one is verified end to end
against the API.

**The length is printed at every length, `/128` included.** webfig's `types.network6.tostr` hides it there
(`if(val[1]==128)return addr`), but that is the GUI's display rule and not the API's text: on 7.24 a
`/snmp/community` scoped to one host reads `2001:db8:3::7/128`. Reading webfig's rule as RouterOS's is the
same mistake `macnetwork` invites, whose all-ones mask webfig also hides and RouterOS also prints — and it
was live in the SCALAR `network6` element formatter too, independently of any list.

### 32.6 A reference's static map is not its domain

`types.enm.tostr` renders a value with no member in the map as the empty string when `opt` is set, so an
`opt` enum carrying an unmapped number is the router saying NOT SET — an unsigned certificate's
`digest-algorithm` arrives as `0` where the API prints nothing.

That reading is only valid while the map IS the domain. A `defenum` wrapping a `dynamic` puts ONE
sentinel member in front of a referenced TABLE, and every real value is a row id the map has no member
for by construction:

```
{name:'Certificate',type:'enm',id:'u2',def:4294967295,opt:1,
 values:{type:'defenum',defid:0,defname:'auto',values:{type:'dynamic',path:[19,1],…}}}
```

Verified on 7.24: with a certificate assigned, `/caps-man/manager` sends `0x2=2` and the API prints
`certificate=server-tik4net` — while the unmapped-optional rule read the id as unset and dropped the
field, so the one state a caller cares about was the one that could not be read. The rule now stands
down wherever the field has a `RefHandler`; the reference resolves the id against `[19,1]` exactly as
`/ip/service`'s certificate (a `defenum` over the same table, `defname:'none'`) already did.

It is the only field in the 7.24 catalog shaped that way: every other `def:4294967295,opt:1` reference
enum declares its `dynamic` directly, has no static map at all, and was never touched by the rule.

**Still open on the same field.** With no certificate the router sends the all-ones sentinel and the API
prints the word `none` — a value, not an omission, and the second known instance of §33.5 after
`/certificate`'s `trust-store`. One sample is not a rule, so nothing renders it yet.

### 32.7 A scalar `union` or `tuple` holds the label; its children hold the ids

§30 records `union` and `tuple` as shapes a LIST ELEMENT can take. They are also field shapes in their
own right, and there the parser loses them: it takes a field's key from the declaration's own `id`, and
these declarations have none — the name is on the parent and the ids are on the children.

```
{name:'Src. Address',type:'union',single:1,
 c:[{type:'network',id:'u1',maskid:'u2'},{type:'network6',id:'a15',deflen:0,maskid:'u16'}]}
{name:'Remote',type:'tuple',sep:':',ro:1,
 c:[{type:'ip6addr',id:'ad',allowipv4:1},{type:'number',id:'ue'}]}
```

A `union` with `single:1` is one field with alternative wire encodings — the router sends whichever it
has, each child carrying its own type and `maskid`. A `tuple` is one field the API prints as its
children joined by `sep`. So the label exists, the ids exist, and nothing connects them: the field is
dropped, and the API name it would have answered to shows up as a gap.

Five of the remaining names were exactly this, verified against both the window and the wire on 7.24:
`/ip/ipsec/policy` `src-address`/`dst-address` (unions of `network`+`network6`; the record carries
`0x15`/`0x17` with their lengths at `0x16`/`0x18`, and the API prints `::/0`), `/snmp` `src-address` and
`/ip/proxy` `parent-proxy` (unions of `ipaddr`+`ip6addr`, both carried in the v6 member), and
`/ip/service` `remote` (tuple; the record carries `0xD` and `0xE`, and the API prints
`192.168.88.31:65504`). 35 of 669 → 30, with VALUE-DIFF still 0.

A scalar `network6` had no decode case of its own until then — only the list-element formatter had one —
so the v6 member of a union read `::` where the API says `::/0`. Nothing had reached it before, the v6
member never having been registered.

**An alternative is a fallback, never an owner.** The Ping window declares its reply's `Seq #` as `uf`
and its request's 'Src. Address' union carries `af` for the IPv6 family: ONE key, `0xF`, two fields of
one window told apart by nothing but the ftype letter (§30, one key two fields — except here neither is
an array, so the arrayness qualifier cannot separate them either). Registering an alternative while
walking the catalog let it win `0xF` from the field whose own id it is, and every ping reply lost its
sequence number. Extra registrations are therefore applied only after every field with a key of its own
has had it.

**And a tuple is one field only when the `.jg` says the parts are not shown separately.** `separate:1`
is webfig drawing them as boxes of their own, and such a tuple's children carry their own names —
`/queue/simple`'s 'Max Limit' is `{tuple,separate:1,c:[{name:'Upload Max Limit',…},{name:'Download Max
Limit',…}]}`. Claiming the parent there would take two named fields away and put one joined value under
a label RouterOS does not use. A child with a name of its own is a field in its own right whatever the
tuple says, so both tests are applied.

The same shape carries the menu's READ-ONLY statistics, and the pairing table carries those too. The
Statistics tab is a column of `{tuple,sep:' ',separate:1,c:[{name:'Upload …',ro:1},{name:'Download …',
ro:1}]}`, and **the tuple's own name is the API's field name**: `Bytes` over `Total Uploaded Bytes`
(`0xC8`) and `Total Downloaded Bytes` (`0x12C`) is the API's `bytes`, `Avg. Rate` over `0xCC`/`0x130` is
its `rate`, and so on through `packets`, `dropped`, `packet-rate`, `queued-bytes` and `queued-packets`.
Every statistic the API prints on the menu is one such tuple and every half is claimed by exactly one of
them, which is what makes the correspondence a reading of the catalog rather than a guess. `PCQ Queues`
(`0xD5`/`0x139`) is the one tuple deliberately left unpaired — the API prints no such field, so pairing
it would invent one.

The neighbouring `Total Statistics` tab needs no pairing (single values), but WinBox says `Avg.` where
the API does not: `Total Avg. Rate` (`0x194`) is `total-rate` and `Total Avg. Packet Rate` (`0x195`) is
`total-packet-rate`. Those two are name aliases; the other five totals already carry the API's own name.

**The magnitudes are not verified against the API, and cannot be on this lab.** A simple queue counts
FORWARDED traffic only: measured on 7.24, a queue targeting the router's own address stays at zero while
273 KB leaves the router, and so does one targeting `ether1`, because the CHR forwards nothing. What is
verified is the shape — the API's own `0/0` on every one of them — and the direction, which the
configuration pairs of the same window pin down with `1M/2M`. Value correlation could not have settled
it either way: with every half at zero the audit's pairing proposal offered all 23 zero-valued fields as
candidates for each name.

It does NOT subsume the shipped `AddrPortPairs` table, which is a different shape: there the `.jg`
labels BOTH boxes and the API joins them — `/ip/hotspot/profile` declares `{name:'HTTP Proxy',id:'u83'}`
and `{name:'HTTP Proxy Port',id:'u84'}` as two ordinary fields, and only RouterOS knows they are one.
A tuple is the opposite: one label, children with no labels of their own, and the `.jg` itself saying
how they join. Both tables stay.

## 33. Row state rides on system keys the catalog never names

A record carries more than the window's fields. Four flags in the `0xFE` namespace describe the ROW rather
than its configuration, and **no `.jg` window in the 7.24 catalog declares any of them** — not under those
names, not under any. A catalog-driven decode therefore cannot name them, and every one of them reached no
caller: `/ip/arp` reported nine fields where the API prints twelve.

| Key | API spelling | Meaning |
|---|---|---|
| `0xFE0007` | `dynamic` | the row was learned or generated by the router |
| `0xFE0008` | `invalid` (`inactive` on `/interface`) | configured, but not in effect |
| `0xFE000D` | `default` (`builtin` on `/interface/list`) | the row ships with the router |

**Each pairing was established by moving it, not by matching names.** One table, one variable, both values
in a single read:

* `/ip/arp` holding two learned rows and one added by hand answers `0xFE0007` True, True, False against the
  API's `dynamic=true,true,false`, with every other key of the three rows identical.
* An `/ip/address` on an interface that is then disabled answers `0xFE0008` True where the row beside it
  answers False, against the API's `invalid`. The same read re-confirms `0xFE0007` on a second table.
* `/interface/list` answers `0xFE000D` True for its four shipped lists and False for one created for the
  test; `/system/logging`, `/system/logging/action` and `/queue/type` answer True for every row the API
  calls `default=true`.

**One flag, two API spellings.** `0xFE000D` is `default` on the tables that ship rows you may edit (queue
types, logging rules and actions, hotspot and IPsec profiles — fourteen paths) and `builtin` on the few
that ship rows you may not. Same for `0xFE0008`: `invalid` on a config table, `inactive` on `/interface`.
The majority spelling is the universal seed and the other is a per-path key alias, so a caller always gets
the word RouterOS itself uses on that path — never both at once, and never one RouterOS does not use there.

**They are state, not configuration, so they resolve for a READ only.** The router computes them and the
API refuses to write one (`unknown parameter dynamic`); a seed that resolved for a write would send an
untyped value at a bool key, which the router accepts, answers, and ignores. Writing one raises the API's
`TikCommandTrapException` "unknown parameter <name>" instead, as every write naming a field with no key does, with the
resolver's `WinboxFieldResolutionException` as its `InnerException` (`WinboxNativeWriter.EncodeNameValueFields`). They are also filled in LAST, so a window that declares a field
at one of those keys keeps its own name for it.

**A window's `ro:1` is the API's refusal, with a short list of exceptions.** Of the ~2 800 `set`/`add` arguments
`/console/inspect` lists on the entity menus (7.25, 7.21.5; Tab completion on 6.49.21), `ro:1` covers only these, which
`FieldAliasSet.WrittenDespiteMark` sends: `/system/script` `owner` and `/file` `type` (honoured over M2, read back over
the API), `/interface` `l2mtu`, `/interface/wireguard` `vrf`, `/ip/ipsec/policy` `sa-src-address` and `sa-dst-address`
(both the API and M2 answer success and the row reads unchanged on the rows measured), `/interface/ethernet`
`orig-mac-address` (M2 answers success on its own value), and on 6.49.21 `/interface/ethernet` `mac-address` and
`/ip/route` `vrf-interface` (the grammar only). `WinboxReadOnlyWriteProbe` repeats the comparison on a new version.
Every other marked name is refused before sending, as `unknown parameter`, except on an action's or monitor window's
inputs, which are display widgets in the GUI and are sent. A snapshot monitor (`/interface/monitor-traffic`,
`/interface/*/monitor`, `/user-manager/user/monitor`) reads its parent's row, so its arguments are checked against the
list the router's grammar gives. The row is the one whose `.id` (a target starting with `*`) or `name` the target names;
`/user-manager/user/monitor` takes only the `.id`, and the API answers `no such item` to a user name. A target that
names no row traps `no such item`, as the API does, rather than reading as a monitor with nothing to report. Several
targets separated by commas (`ether2,*2,ether1`) answer a row each in the order named, a repeated one again, and one
that names no row refuses the whole call, as over the API.

**A window cannot say which version spells a field how.** `/ip/service` is `address` to 7.21.5 and `available-from` on
7.25; `/tool/e-mail` is `address` on 6.49.21 and `server` from 7.21.5; one key and one label throughout. The connection
reads the version at open (`[24,2]`, key `0x16`) and `FieldAliasSet.Renames` reports the spelling that version's API
uses, and both on a version between those measured.

### 33.1 The name gap, and the tool that closes it

`TransportPathMapAuditTest` passes a path when native reports at least HALF the API's field names, so
everything between half and all of that vocabulary was invisible in a green tally. Counting it instead of
thresholding it: **96 of 1342 API field names (7%) are still not reported by native**. The report names the
missing fields on the passing lines rather than only on the failing ones.

Both halves of that fraction move when the audit's fixtures do — an empty table has no field names to
disagree about — so it is comparable only between runs of the same fixture set. Measured against the
current one, `/queue/simple`'s statistics were the last large block: pairing them took the path from
19 of 30 field names to 28 of 30, and the whole run from 105 to 96.

**Two of the missing names were never the router's.** Sixty-one were `.tag`, the API sentence's own tag
word that tik4net writes; five more were `trusted2`, `dynamic2`, `published2`, `responder2` and `template2`
— names `ApiSentence` INVENTS when RouterOS sends the same word twice in one sentence and a dictionary
cannot hold both. Counting either as a router field is the audit comparing itself.

### 33.2 Establishing a pairing mechanically

The fix for a missing name is an alias, and an alias may only exist once the pairing has been established
by MOVING the value. The audit now proposes those pairings itself: for a name only the API reports, it
names the field only native reports that carries the same value on every row both transports returned, and
prints them as `api-name?=winbox-name`.

That is a lead, never a licence, and the report says which is which by showing every candidate:

* A distinctive value settles it. `/ip/dhcp-client` proposes `address?=ip-address`,
  `allow-reconfigure?=allow-reconfigure-messages` and `default-route-tables?=routing-tables` in one read,
  each moving a value nothing else on the row carries.
* A bool or a zero does not. `/ip/settings` proposes `ipv4-fragment-time?=neighbour-dump-retries` because
  both read 3, and `/ip/firewall/connection/tracking` proposes twenty-six candidates for one flag. Those
  were settled by writing a value: 13 and 27 into the traffic-flow sampling pair, 7s and 9m into one
  interface's loop-protect fields and not its neighbour's.
* A value that MOVES BY ITSELF can propose a pairing and can equally hide one. `/system/resource` reads
  `cpu-frequency` 2938 and `freq` 4183 seconds apart on a boosting CPU; the two are one field regardless —
  the window declares both names on `u5` — and it is the catalog that says so, not the reading.
* A field that is empty on every row cannot be proposed at all: two blanks agree vacuously, and so would
  every other blank on the row. `/user`'s `address` is one, and needed a user created with an allowed
  address to settle. `/snmp`'s `contact` ('Contact Info') and `/ip/dns`'s `mdns-repeat-ifaces` ('mDNS
  Repeater Interfaces') are two more, and are why a blank field is worth a WRITE before it is written off:
  the label is sitting in the catalog in plain sight, and only the empty value hid it.

### 33.2a An audit that pairs rows by `.id` compares nothing where `.id` disagrees

Values are compared only on rows both transports returned under the SAME `.id` — pairing by ordinal
would line up unrelated records and invent differences. Where the two transports spell `.id`
differently that pairs NOTHING, and `CompareValues` returns no differences: an OK line that measured
names only. The report says `VALUES UNCOMPARED` and the tally carries `VALUES-UNCOMPARED=N` rather
than letting it read as agreement.

On 7.24 exactly one path is in that state, and it is not a spelling difference: `/file` is keyed by the
router's numeric handle on native and by an opaque `**…` string on the API. Two defects were sitting
under it. One was ours and is fixed — `type` was answering `5` where the API says `directory`, the
`nonpublic` case of §33.3 — and it was settled by a test that pairs the rows **by name**, since no
`.id` pairing can exist here. The other is the router's:

* **`contents` (`0xd`) is absent from the list message.** WinBox fetches a file's text when the editor
  is opened, not while listing, so this is the router's message and not a name we spell wrong. The API
  prints it on every text file.

### 33.2c An empty table is not agreement

A path with no rows is compared 0 rows against 0 rows, agrees on an empty vocabulary, and is reported
OK. On a freshly provisioned CHR that is **94 of the audit's 155 paths** — more than half the audit
measuring nothing while reading green, and by a wide margin its largest blind spot.

`WinboxNativeAuditFixtures` closes it: one row in every table that can be written without hardware,
seeded before the native connection opens and removed in a `finally`, since residue is a defect the
next run inherits rather than a mess to tidy by hand. Rows are named `tik4net-fx-…` and a sweep runs
before seeding, so a killed run cannot collide with the next one. A recipe the router refuses is
recorded and skipped, never fatal — the report carries the skip list, so a recipe that is simply wrong
stays visible.

What 62 seeded paths did to the numbers:

| | stock router | seeded |
|---|---|---|
| API field slots compared | 669 | 1349 |
| names native does not report | 26 | 129 |
| MISMATCH | 0 | 2 → 0 |
| VALUE-DIFF | 0 | 13 → 0 |

So the audit's green tally rested on measuring half the tables. The fifteen defects it now names fall
into families rather than being fifteen unrelated bugs:

* **A key the row filled with a different KIND of value** — **closed**. `/interface`'s `0x1001E`
  carries the type NAME as a string on almost every row, and on an ENSLAVED interface it carries its
  MASTER's numeric id instead, because WinBox nests a slave under its master in the list. Reported as
  `type=474` where the API says `eoip`, and only visible once a fixture made a bonding out of an EoIP
  tunnel. A row whose wire value contradicts the field's declared kind — a string against a number, and
  nothing weaker — gets no value from that key, and says so on the trace channel. The row's own type id
  (`0x10001`) then names it, from the id → name pairs the other rows carry (see *Interface `type` label*); a
  type no other row names stays absent, which the audit keeps as a named gap (its fixture's bonding slave is
  the one EoIP tunnel). The rule runs both ways: a number-declared key carrying a string is dropped the same
  way. RouterOS sends none of its own — every word the catalogs put on a number key (`auto`, `unlimited`,
  `none`, `disabled`: about 120 on 7.25, 6.49 and 7.21 alike) is an `enm` member, numeric on the wire, and
  `WinboxWireKindContradictionProbe` found no such row on any path of the three lab routers — but another M2
  client can leave one: a non-IPv4 text written to an IPv4 field is stored as `str` (7.25), the API then prints
  the field as `""`, and decoding it as an address threw and failed the whole table's read.
* **An unresolved reference** — **closed**. A dynamic reference no row answers to, and that no static
  member names either, is what an all-ones "not set" looks like where the `.jg` wraps it in no
  `defenum`. RouterOS prints the raw `.id` token there — `/caps-man/provisioning`'s
  `master-configuration` reads `*FFFFFFFF`, not `4294967295` and not `none`. A reference that DOES have a
  static member for the value is still answered by that member (§32.6), which is why
  `/caps-man/manager`'s `certificate` goes on reading `none`.
* **A member the router takes but never gives back** — **closed**. `/interface/vrrp` completes
  `group-authority=` to an empty token, `none` and `self`, and setting either of the first two lands the
  same `0` on the wire while the API prints nothing. So `none` is a spelling RouterOS accepts and does
  not print, and the rename is applied on the READ side only — unlike the vocabulary renames above,
  which must reach the write side because the catalog's word would be refused.
* **A sentinel the API spells as a word** — the largest family, and **closed**: `mtu: auto` where
  native said `0` (five paths), `horizon: none` → `0`, `delay-threshold: none` → `0s`. All three joined
  the `ZeroSpelledAsWord` table, whose gate had to be widened to say what it meant. It fired only on
  `opt:1`, and `/interface`'s own MTU declares no `opt:1` — it declares `min:64`. Both are the window
  saying a zero here is not a quantity, so the gate is now *optional OR a declared minimum above zero*,
  and the generic menu stopped reporting `0` for a bridge row while every subtype menu had been
  corrected. Still open in the same family: `master-configuration: *FFFFFFFF` → `4294967295` (an
  all-ones REFERENCE, which the API prints as an `.id` token rather than a word) and
  `group-authority: ''` → `none`, which runs the other way — the API prints nothing where native names
  the default member.
* **A number the API prints in hex** — **closed**, and the catalog said so all along: `radix:16`, which
  nothing read. webfig's `types.number.tostr` is `val.toString(attrs.radix||10)`, so it renders the
  digits BARE and paints the base beside the box; RouterOS spells the `0x` into the value, in lower case
  (a bridge priority set to `0xA000` reads back `0xa000`).
  Where the `0x` comes from is in the declaration too, and had to be, or the STP identifiers would have
  come out `0x80.0x1`: a scalar carries `postfix:'hex'`, while inside a compound the `0x` is the
  **tuple's own `prefix`** — the eight `{type:'tuple',prefix:'0x',sep:'.'}` STP ids, whose second part is
  decimal. `radix` had to be read on three paths, not one: the plain declaration, a `union` member
  (bridge `priority` is a union of a hex number and an `enm` whose members are spelled `0x1000` — two
  renderings of one key, and the API uses the first's) and a wrapped `opt` leaf.
* **A duration the API prints with a unit** — **closed**. A `postfix` of `s` or `ms` says the number is
  a TIME, and RouterOS prints a time in its own compound form rather than as the number webfig paints
  beside the unit. Both halves were measured by moving the value rather than inferred: `mii-interval`
  set to `1500ms` reads back `1s500ms`, and `/interface/vrrp`'s interval (a `fixedpoint`, `scale:100`,
  `postfix:'s'`) reads `1s` at 100 and `1s500ms` at 150 — so `1.5` and `1s500ms` are the same quantity
  and only the router says which spelling is its. `ms` had been on the excluded side of
  `IsSecondsPostfix`, whose comment claimed the API spells those units the way WinBox does; a seeded
  bonding row disproved it. A zero now carries the field's OWN unit (`0ms`, not `0s`). A field finer than a
  millisecond (a ping's round trips: milliseconds at `scale:1000`) prints its microseconds as a `us` part,
  `105ms488us`, as the API does.
  `/routing/ospf/interface-template` needed one more thing: its window types `Transmit Delay` as a
  plain `number` where the live 'OSPF Interface' window types the SAME key as an `interval`, and the
  API sides with the second. Typed per path rather than by preferring `interval` wherever two windows
  disagree — that rule would reach every such pair on the strength of one example.
* **An enum member spelled differently** — **closed**. The field-name tables pair a BOX with a property;
  this pairs the words inside one, and a member is only reachable through the label WinBox paints in its
  dropdown. Where that label is a caption rather than the router's token, the value read back is a word
  no other transport answers with — and a write of the router's word is refused. Renamed once, where the
  field is built, so every reader and the write side see RouterOS's vocabulary.
  Both entries came from the router's own tab completion, and each was checked against the WHOLE member
  list rather than the one member the audit caught: of the 33 protocol names the catalog declares,
  `ip-encap` is the only one RouterOS spells differently (`ipencap`); of the three lease identifiers TWO
  are, and `option-82` → `opt-82` would have waited for a row nobody had made.
* **Plurals** — **closed**. WinBox labels five `/ip/dhcp-server/network` boxes in the plural ('DNS
  Servers', 'NTP Servers', 'WINS Servers', 'CAPS Managers', 'DHCP Options') where RouterOS names each in
  the singular however many values it holds. Taken from `/ip/dhcp-server/network add ?`, which is the
  whole settable field set — so the aliases are the complete list for the path and not the five the
  audit could see. **The other two it could never have seen**: the window's 'No DNS'/'No NTP' are the
  router's `dns-none`/`ntp-none`, and the API prints a false flag as no word at all, so no comparison
  would have named them.
* **A member label that is already the router's token** — **closed**. `NormalizeLabel` lower-cases a
  caption, which is right for 'Client ID' and wrong for a DNS record type: RouterOS prints `CNAME`.
  Recognised by the vocabulary itself rather than by field name or path, because 'Type' is one of the
  commonest labels in the catalog and two of them carry this map while others share single members with
  it (`null`, `a`). Upper case alone is no rule either — 236 distinct ALL-CAPS members exist across the
  catalog and RouterOS lower-cases most of them (`tkip`, `ccmp`, `tls`, `arp`). The vocabularies measured
  against the router's completion (7.24.4): DNS record types, SNMP's `MD5 SHA1` and `AES DES`, and a
  certificate's subject-alt-name kinds, where the router says `DNS IP email` — so inside such a vocabulary
  a member with no lower-case letter keeps its case and a caption beside it (`Email`) still folds. A
  **quantity** member keeps its case in every vocabulary, because the suffix is its meaning: traffic-flow
  `cache-entries` offers `1k … 512k, 1M … 32M`, and folded, `1M` read `1m`.
* **A row count** — not a defect. `/ip/dns/cache` reported two rows against one, and the same pair read
  by hand a minute later agreed on three: entries expire and arrive between the two reads. The audit now
  excuses the COUNT on the two cache menus and on `/ip/firewall/connection`, and says so on the line.
  Excusing the count is not excusing the path — a wrong window still shows up as a different field
  vocabulary, and a wrong value on a shared row still fails.

All of them are now closed, and the seeded audit is green: `OK=154 MISMATCH=0 VALUE-DIFF=0`. What that
green means is worth stating precisely, because it means more than the old one did — 1349 field slots
compared across 154 paths with a row in every table that can be written without hardware, where the
tally before seeding rested on 669 slots and 61 populated paths.

One thing it still does not measure: the ~32 paths whose tables are pure router STATE and cannot be
seeded at all (`/ip/firewall/connection`, `/ppp/active`, the registration tables,
`/ip/ipsec/installed-sa`).

### 33.2d The other direction

Everything above is a READ, so a mapping that names the wrong key was measured only where it misleads
and never where it does damage: a wrong read reports a wrong value, a wrong WRITE changes the wrong
setting on the router.

`WinboxNativeWriteAudit` rides on the fixtures for one reason — every write goes to a row this suite
created and will delete, so a probe that goes wrong cannot touch the router's own configuration.

The measurement is **differential**, which is what makes it possible at all. Comparing a written value
against a literal would require knowing how RouterOS normalises every field, and that is exactly the
knowledge such a test would get wrong (`10.99.0.79` comes back `10.99.0.79/32`; `yes` comes back
`true`). Instead, per field: write the probe over native and read the row back over the API, then write
the SAME probe over the API and read it back the same way. Both readings are the API's own print of the
same requested change, so whatever the router does to the value happens to both, and the only question
left is the one worth asking — did the native write land what an API write lands?

Sixty-one probes, one per seeded path, chosen for the TYPE each exercises rather than for importance:
strings, numbers, bools, enums, bitmasks, addresses, prefixes, durations, lists, references to another
table. `comment` is deliberately not among them — it is a system key every path shares, so it would
measure one encoder everywhere and report broad coverage of nothing.

Going from eighteen probes to sixty-one turned 0 findings into **9**, which is the answer to whether the
first round's clean sheet meant anything: it meant eighteen fields were right. 

All nine are closed, and the audit then grew the other two verbs.

**`add` and `remove`, the same differential way.** The fixture recipes are data rather than a sequence
of calls precisely so the write audit can REPLAY them: make the same row over native and over the API,
compare the fields the recipe asked for, then take each away — the native one over NATIVE, which is what
measures `remove`. Only the fields the recipe set are compared; everything else on a fresh row is the
router's own business and much of it cannot agree by construction (a bridge is born with a random MAC, a
wireguard interface with a random listen-port, a firewall rule with counters and an `invalid` flag that
depends on what else is in the chain).

Which kind of failure a refused add is gets decided the same way, not by reading the trap text. A table
that already holds the fixture row and keys on something the probe cannot vary refuses BOTH transports,
and refusing both is the router talking about the row. Guessing that from `device already added`,
`instance already has area`, `Multiple initiator peers` would have been a list of English phrases
pretending to be a rule.

That found one thing worth the whole exercise:

* **An interface subtype could not be created at all.** `/interface/bridge`, `/vlan`, `/eoip`, `/gre`,
  `/ipip`, `/vrrp`, `/vxlan`, `/wireguard`, `/bonding` — eleven paths — share the generic `[20,0]`
  handler, and the discriminator that FILTERS a read is the same field that says what to CREATE. The add
  went out carrying only a name and the router answered `unsupported device type`. Sending the subtype's
  own type value fixed every one of them, and **eleven integration tests came off the skip list** as a
  result: they had been skipping because the add they start with could not be made.
* Three of those eleven then failed, and all three were real: `lacp-rate` read `30-s` where RouterOS
  writes `30secs` (the window spells it `'30 s'`), `l2tpv3-cookie-length` read `0-bytes` for the router's
  `0`, and a bridge VLAN's `bridge` decoded to a bare `.id`.
* **The reference-name cache outlived a write.** That last one: id → name is cached per referenced table
  and was described as stable "within a session", which a row added through that same connection makes
  false — the reference decoded to the raw id, which does not read as an error but as a value. Every
  write now drops the cache, that being the only event that can make it wrong.
* **A dot in a RouterOS field name is a hyphen in the WinBox label.** `/routing/bgp/connection` has
  `remote.address` and `local.role`; the window says 'Remote Address' and 'Local Role'. The write side
  could not resolve the API's spelling at all. Aliased per path rather than by rewriting every dot
  everywhere — a dot is not reserved in a field name, and a global rule would quietly re-point any future
  field that has one.

**105 probes: 105 ok, 0 different, 0 refused, 18 not-probeable** (rows the router itself will not
duplicate).

The `set` probes alone: **61 ok, 0 different, 0 refused.**

* **A write asked about a path with its VERB still on it.** `ApiPathOf` stripped the read verbs and
  left the rest, so the singleton question was asked about `/ip/upnp/interfaces/set` — a path no alias
  names. The per-PATH answer missed and the per-HANDLER fallback took over, and `[28,0]` hosts two
  windows: the UPnP settings `item` and the interfaces `map`. The fallback said singleton, so the write
  went out as a **set-singleton** — accepted with status 0, and the row never changed. Everything on
  that handler READ correctly, which is why it survived until something wrote to it. The CRUD verbs are
  stripped now too; an action path (`/system/script/run`) deliberately is not, since it has no parent
  table and answering about its parent would describe a different window.
* **A list's allow-mask lives on the ELEMENT.** wireguard's 'Allowed Address' is
  `{multi,id:'M3f0',c:[{addr,allow:'46/'}]}`, and reading only the list node left the encoder with the
  default mask — which has no `/`, so every write dropped the prefix and `10.99.2.0/24` landed as
  `/32`. The third thing a list element turned out to own separately, after its scale and its ui type.
* **A `group` that carries an id is an `opt` under another word** — and there are **97** of them in the
  7.24 catalog, every one a firewall or bridge-filter MATCH. `MAC Protocol` is
  `{group,id:'bcc',c:[{not,id:'bd',c:[{name:'MAC Protocol-Num',number,id:'u5',…}]}]}`: the group's bool
  says the match is in force and the value lives two levels in. `group` was not in the wrapper list, so
  the node registered as a plain bool and took the name first — `mac-protocol` meant the present FLAG.
  The read answered `true` and a write of `arp` sent `bool:False`. A group with NO id (64 more) is pure
  layout and its children stay fields in their own right, which is why `/interface/wifi/security`
  reports the inner label `types`.
* **Three fields the resolver could not name for a write at all**, each empty on a stock row so no read
  could pair it: `/caps-man/security` calls it `authentication-type` (singular) and
  `/interface/wifi/security` plain `types`, both against the API's `authentication-types`; the BGP
  instance window calls the router id `ip`. Each pairing was confirmed by VALUE — with the API asked to
  set it, native reports the same value under its own name — not by resemblance. The BGP window's
  'Invalid' beside the API's `inactive` is deliberately NOT aliased: both are false on every row this
  lab can make, so nothing has told the two apart.
  The wifi one also had to be MERGED into that path's existing alias set rather than added beside it.
  The table is built through the indexer, so a duplicate key does not throw — it silently overwrites,
  and a second entry lower down had taken the new one's place with no sign at all.
* **A list ELEMENT's scale is not the field's.** `/caps-man/channel`'s frequency is
  `{multinumber,id:'U6008',c:[{fixedpoint,scale:1000}]}`: the wire carries 2412000 where the API prints
  2412. Both directions ignored it — the read answered `2412000` and the write landed `2412`, which the
  router printed back as `2.412`. The read was wrong too and no read-only check could have said so,
  because a stock channel has no frequency to compare; the write probe is what made it visible.
* **A scalar `fixedpoint` had no encoder at all**, so it went through the generic numeric branch with
  the scale dropped. Fixed alongside, and a time postfix makes it a duration on the way out exactly as
  it does on the way in.
* **A `number` with a time postfix could be read but not written.** The read side learned that `s`/`ms`
  means a duration; the write side had not, so RADIUS's `timeout` (`postfix:'ms'`) took `500ms` through
  the generic numeric branch and left `1s100ms` on the router — accepted, silently wrong, and invisible
  to every read-only check. A field readable in one spelling and writable only in another is worse than
  one that fails.



**The first run reported two refusals and both were the harness's own fault**, which is worth recording
because it is the shape of mistake this kind of test invites. The probe restored the field to its
original between the two writes, and where the original is an unset field that restore is `log=""`,
which RouterOS refuses — thrown by the API call and reported against the native transport standing next
to it in the same `try`. Nothing needed restoring in the middle at all: `set field=value` is absolute,
so whatever the native write leaves behind, the API write that follows lands the same thing either way.
With the order corrected, the eighteen were 18 ok, 0 different, 0 refused.

### 33.2e The three verbs that are not writes

`set`, `add` and `remove` say what a row should contain. `enable`/`disable`, `unset` and `move` say
something about a row without naming a value, and native carries none of them as a verb of its own — each
is translated into a field write on the way out. A translation has one implementation and as many correct
answers as there are field types, which is exactly the shape a single-path test cannot measure:
`VerbMatrixTest` proves all three per TRANSPORT on `/ip/firewall/filter`, and that says nothing about the
other sixty tables.

**`enable`/`disable` — 64 probes, all clean.** Native writes the `disabled` field, whose key is per window,
so every table resolves it through its own catalog entry. Measured across 32 seeded tables, both directions
each, all agreeing with what the API's verb leaves behind.

**`move` — 15 probes, all clean.** Measured on two rows the probe makes and deletes rather than on the
fixture row, because `move` has no absolute form: a differential needs the same starting order twice, and
building it twice is the cheapest way to have it. The ordered tables are listed rather than detected —
every table has a row order and nothing in a print says whether the router READS it top-down.

**`unset` — and the mechanism it was missing.**

WinBox does not clear a field by writing an empty value. webfig's `unset(obj,id)` is:

```js
function unset(obj,id){ if(id!=null){ delete obj[id];
  if(obj.Uff0014==null)obj.Uff0014=[];
  obj.Uff0014.push(id2int[id.substr(0,1)]+parseInt(id.substr(1),16)); } }
```

`0xFF0014` is a **u32[] listing the fields this write clears**, each named by its key with its ftype in
bits 27+ — `id2int` is `{b:0<<27, u:1<<27, q:2<<27, a:3<<27, s:4<<27, m:5<<27, r:6<<27}` plus the array
forms at +16, which is the `.jg` id's own prefix letter turned back into a number. So the letter is part of
the identity here for the same reason it is in a record: `u12` and `U12` are two fields on one key and name
themselves differently.

Every ftype clears the same way. Writing "the empty value" instead gives a different answer per type and a
wrong one for most, and the seeded audit caught all four kinds at once:

* a **string** happened to work — writing it empty does clear it;
* a **bool** was written `false`, where the API's unset leaves the field absent entirely;
* an **enum** was left exactly as it was, an unset reporting success and doing nothing;
* a **number** encoded to no bytes at all — and since that was the only named field, the request failed
  client-side with a complaint that the caller had not named a field it had named. Thirteen paths.

An `opt`-WRAPPED field lowers its present-flag as well, because `types.opt.put` with no value does both:
the flag says the option is absent, the list says the value underneath is gone. A wrapper with **no id of
its own** — `{name:'Client Isolation',type:'opt',showdef:1,c:[{type:'bool',id:'bbb04'}]}` — has no flag to
lower, and the list is then the entire request. That shape is why a bool could look unclearable.

With the list sent, the write audit reads **204 ok, 0 different, 0 refused** across all six verbs.

The remaining 59 `not-probeable` are the router refusing the operation to BOTH transports: a table that
already holds the fixture row and keys on a field the probe cannot vary, or a mandatory field that cannot
be cleared at all (`can not set empty name`, `no chain specified`, `at least one DHCP server is required`).
Classifying those needs the API's attempt as well as native's — the first version of the unset probe
returned on the native throw and filed `can not set empty name` against the transport, when the API cannot
clear a bridge's name either.

### 33.2b What is left, checked against the window itself

The `.jg` catalog IS what WinBox draws, so a field the catalog does not declare is one the GUI does not
show either — reading the catalog and reading the window are the same measurement, except where WinBox
composes a caption the catalog has no string for. Both were checked against WinBox on 7.24, and the
answers split three ways.

**Not a field of the window at all.** `/ip/settings` `icmp-rate-mask` (the window has ICMP Rate Limit
and nothing beside it), `/system/resource` `platform`, `/interface/ethernet` `cable-settings` and
`orig-mac-address` (the Ethernet tab carries Auto Negotiation and Advertise; Cable Test is an ACTION
with its own result window), `/system/logging` and `/system/logging/action` `managed`, `/ip/address`
`actual-interface`. These are API fields WinBox does not offer, not names we spell wrong, and no
alias can reach them.

**Declared, but the value lives in the children.** A named field whose value sits in `union`/`tuple`
CHILDREN carries the label while the children carry the ids — five of them, now closed; see §32.7.

**Declared, but by the SUBTYPE window beside the generic one.** The `Interface` map window on `[20,0]`
declares no MAC Address at all — WinBox paints that box in the subtype dialog it merges alongside (the
Ethernet tab of Interface > ether1), so `/interface` had no name for `0x3E9` and dropped a field the
router puts in every row. Reading the catalog and reading the window came apart here precisely because
the window the user sees is two windows. Closed with a synthetic field on `/interface`, which the
subtypes inherit.

The pairing was settled by MOVING the value, and the obvious way to move it does not work on this lab:
a CHR's vSwitch refuses a spoofed MAC, so RouterOS logs `/interface/ethernet set … mac-address=…` and
goes on reporting the hardware address — a write that reads as accepted and changes nothing. A bridge
holds its MAC entirely in software, and stepping its `admin-mac` moved `0x3E9` with it, leaving no key
on the old value. Of the four keys a bridge row carries the address under, `0x3E9` is the only one an
ether or `lo` row has.

**One WinBox enum the API splits into a family of bools.** A route's origin is 'Belongs To' (`0x128`,
a string) on the window; the API prints `connect=true`, `dhcp=true` or `static=true` and omits the key
entirely for every origin that is false. Three names the audit called API-only are one field already
read, closed as `DerivedBools` — the same shape `active` uses. Only the three members the router has
been seen sending are mapped; RouterOS names more (`bgp`, `ospf`, …) and a name put on an enum member
nobody has watched arrive is a guess. Native answers `false` where the API says nothing, which is more
than the API states rather than different from it.

**Declared by the SIBLING family's window.** `immediate-gw` is an `addr` LIST at `0x108`, and the
router sends it on IPv4 and IPv6 rows alike; the IPv4 route window declares only a `hyperlink` beside
it (`u21`, a handle into `[44,16]`), so the key went unnamed and the value was dropped. The catalog
does name it — as `M108` on the IPv6 window — which is why naming the key was enough: the codec
already renders an `addr[]`, down to the `%ether1` suffix RouterOS prints. Still open on the same
field: `/ipv6/route` does not report it either, and the reason its own `M108` declaration does not
reach that path is not yet established, so no alias has been put there.

**A second window on the same handler.** `/ip/upnp` `show-dummy-rule` is `b3` on the `item` window
'UPnP Settings', and `[28,0]` also carries the `map` window 'UPnP' whose `b3` is 'Forced External IP'.
The singleton reads two of its three fields for that reason alone.

### 33.3 What a WinBox label is not

Three shapes account for most of the pairings, and none of them is a spelling difference:

* **The tab qualifies its fields.** `/interface/ethernet` declares `{name:'Loop Protect',type:'tab'}` and
  then Loop Protect / Send Interval / Disable Time / Status under it; RouterOS prefixes the tab's name onto
  all but the field that IS the tab's name. It is not a general rule — the 'Overall Stats' tab prefixes
  nothing — so it is applied per path.
* **A `title` on a FIELD is the API's name, not a second label.** See §33.4.
* **A `nonpublic:1` declaration is not a label at all.** It is a slot WinBox reads and never paints, and
  the catalog's field map is keyed by NAME, so where a window declares one spelled like a visible field
  the first of the two won and the other reached no name whatsoever. `/file` is the case: `[72]` declares
  `{name:'type',id:'u3',nonpublic:1}` — the numeric file kind — before `{name:'Type',id:'s7'}`, the text
  RouterOS prints, and the router sends BOTH on every row (`0x3=5` and `0x7=directory` side by side in
  one record). Since the whole api-name ↔ WinBox pairing is built on what the window SHOWS, the visible
  declaration is the one the API is naming, and it displaces a `nonpublic` incumbent whichever order
  the two appear in. A `nonpublic` field is not decoded into a row either: the API does not print the identity
  window's `Version`, `/system/resource`'s `jiffies`, `/system/health`'s `caps` or `/file`'s `container`,
  `family` and `basename`. The exception is a key some window of the same handler declares visibly — the generic
  interface window's `MTU` is `nonpublic`, every subtype window redeclares it with `override:1`, and the API
  prints `mtu` on `/interface` (`WinboxJgCatalog.IsDeclaredPublic`). A shipped synthetic field over a
  `nonpublic` key (`/system/package`'s `bundle`) names it as before.
* **A unit webfig paints beside the box is part of the API's value.** `types.kbytes` renders "N KiB"
  straight from the wire number, unlike `types.bytes` which is already in bytes — so a `kbytes` field read
  1024 times too small. `/system/resource` on 7.24, exact to the byte: total-memory 4194304 →
  4294967296, free-hdd-space 60152 → 61595648, total-hdd-size 91372 → 93564928. It survived because every
  `kbytes` field but one has a volatile name (`free-`, `total-memory`) that the audit does not compare.

### 33.5 One sentinel is a value

A `.jg` field declaring `4294967295` as its default is normally the router saying NOT SET — a logging
action's `Syslog Severity` arrives that way on a row the API prints nothing for. A `netmask` is the
exception: `types.netmask.tostr` is `netmask2len(val)`, so all-ones is `/32`, and all five netmask fields
in the 7.24 catalog declare it as their default. The three stock pcq queue types carry it and the API
prints `pcq-src-address-mask=32`, where the field was dropped from the record entirely.

Two halves were wrong and each hid the other: the field was suppressed, and nothing rendered a `netmask` as
a LENGTH — so un-suppressing it alone would have produced `4294967295`. The write side takes both spellings
back, `24` and `255.255.255.0`, as `types.netmask.fromstr` does.

The same sweep finds one other field whose all-ones default is a value rather than a sentinel:
`/certificate`'s `trust-store` is a `set` at `u2d` with `def:4294967295`, and the API prints `all` for it —
a spelling the members list has no word for. Left open.

### 33.4 A field's `title` is the API's name for it

On a WINDOW, `name` and `title` are two spellings of one label. On a FIELD they are not: the `name` is what
WinBox paints beside the box and the `title` is what RouterOS calls the field.
`{name:'Type',title:'Target'}` on `/system/logging/action` is `target` to the API, and `type` is not a
field of that table at all.

The commonest shape is a pair of declarations on ONE key, guarded by opposite conditions, the disused one
prefixed 'Old':

```
{name:'Old Cache Path',title:'Cache Path',type:'string',id:'se',on:'oldfileman'}
{name:'Cache Path',                       type:'string',id:'se',on:'newfileman'}
```

Both were registered — either spelling reaches the key — but first-wins let the 'Old' one claim the
REPORTED name, so `/ip/proxy` read `old-cache-path`. Twenty-five such pairs in the 7.24 catalog.

**The twin has to exist.** Acting on a title with no same-key namesake moved eighteen keys onto names
nothing had confirmed — `{name:'addr',title:'Address Acquisition'}` and `{name:'NV2 Security',
title:'Security'}` are headings, not the field's other name — so the rule fires only when a second
declaration on the same key is named exactly the title. Measured over the whole catalog that is 25 reported
names changed, 0 registrations added or removed, and one key (a Dude window's generic `name` seed) yielding
to the window's own field.

Never for a deck-pane leaf: there the API name comes from the pane KIND (`bfifo-limit`, `pcq-rate`), and
four panes whose boxes all read 'Queue Size' would collapse onto one name.

## 34. The catalog as knowledge about the entities: defaults, applicability, versions

WinBox and WebFig draw every window from the catalog, so it answers three questions about a RouterOS menu that the
router's own replies do not: which fields a row of a given kind has, what a new row is pre-filled with, and whether
this version has a field at all. `EntityJgCatalogProbe` (integration, `[Ignore]`d) reports all three for every
`[TikEntity]` property against a live router's catalog, through the native transport's own resolver
(`WinboxNativeConnection.DescribeFields`).

### 34.1 A deck pane is where the router leaves a field out

A field inside a `deck` pane (§27) exists only on rows whose selector value the pane — or a pane that aliases it,
§27.3 — lists. The API omits it from every other row, and writing it there changes nothing the router prints: mangle
`passthrough` on a `jump` rule is accepted and never shown. That is the whole set of "does not apply to this kind of
row" fields, which no sweep of printed rows can enumerate (a lab holds rows of few kinds). On 7.24 there are about 70
among the mapped entities: mangle/filter/raw/NAT action arguments, queue-type `kind` parameters, logging-action
`target` settings, IPsec identity fields by `auth-method`, connection-tracking fields by `protocol`.

### 34.2 `def` is the dialog's pre-fill — usually, not always, the router's default

A field's `def` is what WinBox puts in the box of a new row. Checked against rows freshly created over the CLI on
7.24, it matches the router's `add` default in most cases, and it is the better source for placeholder attributes
(`vxlan port` 4789, `vrrp priority` 100, `romon port cost` 100). It is not the router's default everywhere:

- pppoe-client `add-default-route` is `def:1` on 6.49 and 7.24; a CLI-created row prints `false`;
- a reference default is a sentinel id (`4294967294`, printed `*FFFFFFFE` when rendered raw) that the router prints as
  the referenced name (`profile=default-encryption`);
- a list or bitmask `def` renders in catalog order (`mschap2,mschap1,chap,pap`, `modp2048,modp1024`), and a bitmask
  `def` may be stale (IPsec proposal `enc-algorithms` renders `3des`; the router's default is
  `aes-256-cbc,aes-192-cbc,aes-128-cbc`);
- an enum label is a caption, not always the API word (`wireless-80211` for `wireless-802.11`).

A disagreement between an attribute and `def` is settled by a third opinion — the router's print of a new row.

### 34.3 A catalog is one version's; labels are the stable identity, keys and types are not

Each RouterOS version ships its own catalog. Between 6.45 and 7.24 the mangle window keeps 81 of its 92 labels with
the same key and type; the rest show the three kinds of drift:

- a key or a type changes under the same label (`New Routing Mark`: `s3f0` → `u3f0`);
- a label repeats within one window for different fields (`Dst. Address` is two keys), so a label needs its pane kind
  or tab to be unique (§27.1, §32.1.4);
- fields come and go (6.45 `Routing Table`, `DSCP (TOS)`, `Every`; 7.24 `DSCP`, `TOS`, `Route Dst.`).

Defaults move between versions too (DHCP `lease-time` 10m on 6.49, 30m on 7.24; netwatch `interval` 1m / 10s). A
field absent from a version's catalog — while other versions' catalogs have it — is the version signal: it separates
"this RouterOS lacks the field" from "no WinBox window shows it" and from "this kind of row does not have it" (§34.1).

A window title is stable text, not a frozen one. 7.25 respells both AAA windows: `PPP Authentication&Accounting`
(`ppp.jg`, `[27,104]`) and `Login Authentication&Accounting` (`roteros.jg`, `[13,5]`) become `PPP Authentication &
Accounting` and `Login Authentication & Accounting`, same handlers. The label normalizer keeps the `&`, so the two
spellings derive to different menu-label paths (`/ppp/ppp-authentication&accounting`,
`/ppp/ppp-authentication-&-accounting`). `WinboxHandlerMap` names the current title in `ShippedAlias` and the earlier
one in `OlderCatalogAlias`, which it tries only when the router's catalog lacks the current one.

---

## 35. A `getall` row can be a sketch, and a list element can carry a status of its own

### 35.1 A window's `refreshfilter` bits decide what `getall` sends

A window's `refreshfilter` and `refetchonopen` are flag bits for `ufe000c`, and webfig ORs them into every getall
and get-singleton of the window (`ObjectMap.getall`, `ObjectHolder.fetch` in `master*.js`, 6.49 and 7.x alike).
Without them a read can be a sketch of the list columns. RouterOS 6.49.13's route window `[44,1]` declares
`refreshfilter:131072`: with `0x20000` set, `getall` carries `scope` (`uf`), `target-scope` (`u10`), `routing-mark`
(`s13`, opt flag `0x3FB`), the BGP attribute keys (`0x3FC`–`0x405`) and the undeclared `0x3C`; without it, none of
them. Of the single bits `0x100` through `0x40000000` OR-ed into `0x10000005`, `0x20000` is the only one that
returns every row with them; `0x40000000` carries the keys but returns one row, and the rest change nothing. `0x3C` is vrf-interface, the
interface's id — setting it to ether1, then ether2, moved it from 1 to 2 — and is shipped as a fallback field
(`FieldAliasSet.FallbackFields`), because 7.x names the field itself ('VRF Interface', `u111`).

The transport sends `WinboxJgCatalog.GetReadFlags`: `0x10000005`, the window's bits, and the stats bit `0x2` on an
`autorefresh` window. webfig sends the stats bit only where `refreshfilter` carries it; the transport sends it on
every `autorefresh` window too, because the runtime counters it returns (firewall `bytes`/`packets`) depend on it. A
get-singleton sends `0x10000005` and the window's bits only, as webfig does.

### 35.2 A list element's unnamed read-only half is the API's `<field>-status`

The 6.x Gateway is `{multi M2e, c:[{tuple,separate:1,c:[{union …gateway…}, {tuple,ro:1,c:[{prefix 'on ',
s4}, {enm u5 ['unreachable','reachable','recursive',' ']}, {prefix 'via ', U6 multiipaddr}, {name:'', U8
multinumber of interface ids}]}]}]}`. The editable union is the `gateway` the API prints; the read-only tuple has
no name and is the API's `gateway-status`, joined by spaces in declaration order. A prefix is printed when its own
leaf or a `name:''` leaf after it is present: `{u1, u5=1, U8=[1]}` is `192.168.4.1 reachable via  ether1` (U6 is
absent, so `via ` stands before an empty list), `{u3, u5=1}` is `ether1 reachable`. Kept apart from the element's
editable parts (`WinboxJgField.ElementStatusParts`), because the write side counts those. 7.x declares no such half.

## 36. Shapes the 5.1 entities brought

All measured on RouterOS 7.25.3 by moving each value over the API and reading the raw native record, unless stated.

### 36.1 A flag can name one value, or the absence of one

`types.flag.get` reads `val == attrs.val ? 1 : 0` when the declaration has a `val`, and inverts when it has `inv:1`. The
BGP session's Established is `{flag, u2c2108, val:6}` and a live session carries 6; the nexthop's Unresolved is
`{flag, bc3, inv:1}` and a resolved nexthop carries true. `WinboxJgField.FlagValue` / `FlagInverted` hold the two
attributes; the decode reads `true` exactly when webfig would paint the flag.

### 36.2 Several fields of one window on one message-list key

The nexthop window declares Gw. Address, Weight, Flap Count, MPLS Peer ID and MPLS Label all on `M93`, each a `multi`
whose element child reads a different sub-key (`m86`, `u87`, `u88`, `u8a`, `u20a`). The key map holds one name per key,
so `WinboxFieldResolver.BuildSharedListFields` lists the rest and the decode renders each from the same list. An `addr`
element declared WITH an id (`m86`) holds the address under that sub-key, beside its siblings' values; one declared
without an id is the address itself (`/ip/dns` servers).

### 36.3 A window can declare a key the router does not use for it

The EoIPv6 window declares DSCP at `u3eb`. The router keeps `dscp` at `0x7D7` — the key the other tunnels declare it at —
and `arp-accept` at `0x3EB` as a bool. Synthetic fields replace the window's on that path; a round trip (native write, API
read) is what shows it, since a read alone decodes whatever the window says.

### 36.4 An `addr` carries an interface and a VRF by id

`types.addr.fromstr` reads `%iface` into `ufeff22` and `@vrf` into `ufeff23`, each an id of the interface ([20,0]) or
VRF ([20,101]) table, and `&rd` into `sfeff27`. The API also takes a bare interface where the field allows `i`
(`/ipv6/route gateway=ether1`); a connected route reads back exactly that, `{ufeff1f=9, ufeff22=<id>}`. A destination
that has a prefix prints without its scope (`fe80::/64`, the record carrying ether1 as well); a bare address keeps it.

### 36.5 A scalar `network6` carries its length at `maskid`

`/ipv6/pool` Prefix is `{network6, a1, maskid u2}`: the address at `a1` and the prefix length itself (not a mask) at
`u2`. Without the length the router answers "prefix and/or parent pool name must be specified".

### 36.6 A range list of intervals is a list of times

`/ip/kid-control`'s days are `{multinumberrange, c:[{tuple, sep:'-', c:[{interval},{interval}]}]}`: seconds on the wire
in the flat `[lo,hi,…]` array, `8h-20h` in the API. The element tuple has no ids, so its common part type is the
element type the decode and encode act on.

### 36.7 Per-path words for a value

Where the catalog names no member for a value the API prints as a word, the path's `FieldAliasSet.ValueWords` adds it to
the field's enum map: `/tool/sms` port 4294967295 → `none` (a reference whose unset marker other menus print as
`*FFFFFFFF`), `/ipv6/nd` mtu, reachable-time, retransmit-interval and hop-limit 0 → `unspecified` (where the RouterOS-wide
zero word for `mtu` is `auto`), BGP session capability bit 5 → `enhe`.

### 36.8 Most timestamps are in the router's frame; one is UTC

A catalogued `dateandtime` is an epoch in the router's own frame (a certificate's value is the API's timestamp with no
shift). The BGP session's start (`0x2C2130`, no window field) is true UTC — 1797670050 is 08:47:30 UTC, printed 09:47:30
on a CET router — and is shipped with the synthetic UI type `utcdateandtime`, shifted by the router's offset.

### 36.9 A nonpublic declaration is not a field, and not a label

The route window's `active` (`u22`) and `type` (`u112`) are nonpublic numbers over the keys its numflags decode. The API
prints the flags (`active=true`), so the decode names neither key, and an entity `WinboxLabel` that matches one of them is
not taken as a hint: it read `/ipv6/route active=4`.

### 36.10 Alias sets are looked up by the nearest ancestor

A path with no entry of its own uses its nearest ancestor's whole set, key aliases included: `/ip/smb`'s `0x3 → comment`
took the name from the real comment of every `/ip/smb/users` row until that path got an (empty) entry of its own. A
child path on the same handler (`/tool/sms/inbox`) inherits the ancestor's synthetic fields too.

### 36.11 Text and a number on one key

A tmpfs row of `/disk` sends `0x64` twice, once as a string (RAID Member State) and once as a number. The parser files a
duplicate of another kind under a key qualified by that kind, and text has its own (`WinboxM2Protocol.TypedKey.Text`), so
neither value hides the other.

### 36.12 An AS and its sub-AS are one field

`{opt, c:[{tuple, c:[{name:'AS', opt → as}, {name:'Sub AS', opt → as}]}]}` is a confederation's AS, which the API prints
as one value: `/routing/bgp/connection` `remote.as=65010/65003` is `0x2C2011` and `0x2C2012`, `/routing/bgp/instance`
`as=65031/65005` is `0x2C3005` and `0x2C3006` (`WinboxJgCatalog.IsAsPair`). A `set` to a value without the sub-AS lists the
second key among the unset fields (`0xFF0014`); left out of the request, the old sub-AS stays on the row. A connection's
own `as` carries its instance's sub-AS at `0x2C3006`, and the API leaves it out of that field.

### 36.13 `/disk` sends fields the API leaves out

A disk row carries every key of the window, whatever the disk is. The API leaves out the server fields of a sharing
protocol while that sharing is off, the RAID fields of a disk outside a RAID, and an empty label, model, serial or state.
The catalog states some of it (`raid_and_type`, `raid_and_master` in `WinboxJgCondition`); the rest is in the path's
`FieldAliasSet` (`shownOnlyWith`, `omittedWhen`).

## Settled questions — do not re-investigate

- **Black-box M2 probing without the webfig source is not the way to recover the CRUD command
  catalog.** Sweeping command numbers against a live handler produces a plausible but wrong model
  (§10) — the webfig client (`master*.js`) hands over the complete command catalog directly and is
  the source of truth for every wire encoding.
- **Streaming monitors are not server push.** RouterOS never sends a monitor row unsolicited; the
  client re-polls on a timer over the ordinary request/reply channel (§20). No async reader or
  dispatch on subscription-id is needed for `type:'query'`/`type:'action'` windows.
