---
name: winbox-native-dev
description: >
  Develop and extend the tik4net WinBoxNative (structured M2) transport: add a new path→handler
  mapping, a new field UI-type encoder/decoder, a singleton/list/range/enum/reference field, an action
  verb or streaming monitor — by cross-referencing the three sources of truth (the version-matched
  `.jg` catalog, the webfig `master*.js` `types.*` wire encodings, and live runtime M2 queries) against
  the C# resolver/codec/ops code. Use whenever a native read returns wrong/empty data or an M2 error
  (0xFE00xx), a field is silently dropped or mis-encoded, you need the M2 handler/key/wire-type for a
  RouterOS path or field, or you're implementing a new WinboxNative feature. For plain config queries
  use the `mikrotik` skill; for the CLI/terminal layer use `mikrotik-cli-probe`; this skill is the
  structured-M2 (nv/jsproxy) layer.
---

# WinBoxNative (M2) feature development

The native transport speaks the webfig **/jsproxy M2 protocol** (TCP 8291, EC-SRP5 + AES) — structured
`getall`/`get-singleton`/`set`/`add`/… , NOT a terminal. To add or fix anything here you triangulate
**three sources of truth** and map them onto the C# layer. **Never guess a wire encoding** — read it
from `master*.js` (`[[feedback_winbox_encoding_from_js]]`).

## The three sources of truth

### 1. `.jg` catalog — handler paths, field keys, wire types, window kind
A `.jg` is a tolerant JS object literal describing every WinBox window. It is the **version-volatile**
source for handler numbers + field keys/types. Format reference: `Docs/jg-catalog-format.md`.

- `path:[a,b]` → M2 handler (SYS_TO `0xFF0001`). `type:'map'` = list (getall), `'item'` = singleton
  (get-singleton), `'query'`/`'action'`+pollcmd = streaming monitor, `'doit'`/`'action'`+cmd = action verb.
- `id:'<prefix><hex>'` → a field: prefix letter = wire type (`u`=u32, `U`=u32[], `s`=string, `S`=string[],
  `b`=bool, `r`=raw, `m`=addr, `x`=u64; uppercase = array), hex = the M2 key.
- `type:'<uitype>'` on the node = the **UI-semantic type** that drives typed encoding (`ipaddr`,
  `network`, `macaddr`, `enm`, `set`, `multinumberrange`, `numberrangelist`, `addr`, …) — more specific
  than the wire type.
- Wrappers: `opt`(present-flag bool) / `not`(negation bool) wrap a value leaf; `maskid` = the netmask/
  range-end sibling key; `values:{type:'dynamic',path:[…]}` = a reference dropdown; `values:{map:…}` =
  a static enum; `nameval:'…'` = which field is the record's display name; `pred:{type:'board',…}` =
  board gating (a menu can have several windows for the same path, one per board class — see Gotchas).

**Where the `.jg` lives**

The catalog is MikroTik's file, version-volatile and not redistributed with this repository — so there
is no fixed path to it. Obtain it one of these ways, in order of preference:

- **Library runtime cache** — what `WinboxNativeConnection` actually parses, under
  `%LOCALAPPDATA%/tik4net/<jgVersion>/*.jg`. The version subdirectory is the catalog's own version, not the
  RouterOS version; list the directory to find it rather than assuming. Delete a version directory to
  force a re-fetch.
- **Dump one from a live router** with `WinboxDumpCatalogTest` in the integration test project.
- **Fetch from webfig** over plain HTTP: `GET /webfig/<name>.jg` with `Accept-Encoding: gzip`
  (without it the router answers HTTP 406).

Keep offline copies outside the repository, one directory per version, and re-dump after a RouterOS
upgrade rather than trusting an old copy.

**Explore it**
```bash
# Point JG at whichever catalog directory you obtained above, e.g.:
JG=$(ls -d "$TEMP"/tik4net/*/ | head -1)
# find a window's handler + its fields:
python - <<'PY'
import os
s=open(os.path.join(os.environ['JG'],'roteros.jg'),encoding='utf-8',errors='replace').read()
i=s.find("path:[ 16,13 ]"); print(s[i:i+900])   # bridge-vlan window + fields
PY
# quick grep for a field/label or a handler:
grep -oiE ".{0,40}'Dst\. Port'.{0,160}" "$JG/roteros.jg"
grep -oiE "title:'[^']*VLAN[^']*',type:'map',path:\[[ 0-9,]+\]" "$JG/roteros.jg"
# structured catalog (handler→ops→fields), human + JSON:
python Tools/probes/jg_analyze.py "$JG"                       # summary
python Tools/probes/jg_analyze.py detail "$JG" "20,3"         # one HANDLER's windows+fields ([20,3]=fw filter)
python Tools/probes/jg_analyze.py report "$JG" out.txt        # full window+field catalog → file
python Tools/probes/jg_analyze.py "$JG" --json catalog.json
python Tools/probes/jg_analyze.py diff <dirA> <dirB>          # cross-version drift
```

### 2. webfig `master*.js` — the authoritative wire encoding for a UI type
The webfig client itself. Every `type:'<x>'` has a `types.<x>.get/put/fromstr/tostr` that defines
EXACTLY how the value rides on the wire. Read these before implementing any new field type.

The file is served by the router at `/webfig/master-<hash>.js`; the hash changes per RouterOS build, so
fetch it from the router under test rather than reusing a saved filename. Keep any offline copy outside
the repository — it is MikroTik's file.

```bash
JS=<path to the master-*.js fetched from the router>
python - <<'PY'
import os
s=open(os.environ['JS'],encoding='utf-8',errors='replace').read()
for name in ['types.multinumberrange.put','types.numberrange.fromstr','types.addr','types.set.tostr']:
    i=s.find(name+'=function');  print('###',name); print(s[i:i+300] if i>=0 else 'NOT FOUND'); print()
PY
```
Examples already decoded this way: `addr` = nested message `{0xFEFF20:u32}`; `multinumberrange`/
`numberrangelist` = flat `u32[]` of `[lo0,hi0,lo1,hi1,…]`; `set` = bitmask u32 over the `.jg` bit map;
`network` = address u32 + netmask u32 at `maskid`.

### 3. Live runtime — confirm against the actual router (always verify, never assume)
Two complementary tools:

**MCP `mikrotik_call`** (the `mikrotik` skill) — compare the SAME command across transports and dump raw
words. The MCP runs a *separately built* dll, so it reflects the LAST build of `Tools/tik4net.mcp`, not
your uncommitted edits — use it for the API ground truth, not to test your in-progress native change.
```
mikrotik_call host=… command=/system/health/print transport=Api   includeRawTrace=true   # ground truth
mikrotik_call host=… command=/system/health/print transport=WinboxNative includeRawTrace=true  # M2 trace
```

**Raw M2 probe (test project)** — to send arbitrary M2 commands / get-singleton / action cmds and read
hex, OR to trace your in-progress library change end-to-end (the test project rebuilds against your
edits). `tik4net.integrationtests/Protocols/Clients/WinboxM2Client.cs` is a low-level client:
`NativeGetAll`, `NativeGetOne`, `NativeSetRecord`, `ProbeCommandRaw(handler, cmd, ms, extraFields…)`,
`GetSystemInfo()` (board/arch/version). Pattern — a temporary `[TestClass]` (run with
`dotnet test … --filter FullyQualifiedName~YourProbe`, no `[Ignore]`), then **delete it**:
```csharp
using (var c = new WinboxM2Client()) {
    c.Connect(host, 8291); c.Authenticate(host, 8291, user, pass);
    var frames = c.ProbeCommandRaw(new[]{24,14}, 0xFE000D, 4000,   // get-singleton on [24,14]
                                   M2Message.U32Sys(0xFE000C, 0x10000005));
    foreach (var f in frames) Console.WriteLine($"status=0x{M2Message.ParseSysStatus(f):X} {M2Message.Describe(f)}");
}
```
To trace the **real connection's** writes (your encoder output), hook the row events on a live
`WinboxNativeConnection`: `conn.OnWriteRow += (s,e)=>Console.WriteLine("WRITE>> "+e.Word);` — it renders
each M2 request via `M2Message.Describe` (top-level keys `0xKEY=type:value`).

## C# code map (the layer you edit)

| Concern | File | Key symbols |
|---|---|---|
| CRUD dispatch (read/write/monitor/safe-mode), path resolution | `tik4net/WinboxNative/WinboxNativeConnection.cs` | `RunPrintCore`, `RunAdd`, `RunVerb`, `PreferSingletonHealthHandler`, `PathOverride`, `FieldOverride` |
| Raw M2 ops (the verbs) | `tik4net/Winbox/WinboxNativeM2Operations.cs` | `GetAll`, `GetSingleton`, `GetOne`, `Add`, `Set`, `Remove`, `Move`, `InvokeAction`, `StartMonitor`/`PollMonitor`/`CancelMonitor` |
| TLV build/parse + field encoders | `tik4net/Winbox/M2Message.cs` | `BuildM2`, `U32Sys`/`U8Sys`/`BoolSys`/`StringSys`/`RawSys`/`MessageSys`/`U32ArraySys`, `ParseAllFields`, `ParseRecords`, `Describe` |
| Field type, decoded record, handler | `tik4net/Winbox/M2Type.cs`, `M2Value.cs`, `WinboxHandler.cs` | `M2Type` (`FromTypeByte`, `TryFromJgPrefix`), `M2Value`, `M2Record`, `WinboxHandler` |
| Protocol constants (commands, keys, errors) | `tik4net/Winbox/WinboxM2Protocol.cs` | `Command.*`, `RecordKey.*`, `SysKey.*`, `Error.*`, `GetAllFlags` |
| `.jg` parse → catalog | `tik4net/Winbox/WinboxJgCatalog.cs` (query surface; `.Load`, `.Walk` partials), `WinboxJgParser.cs`, `WinboxMproxyClient.cs` | `GetHandlerFields`, `GetDerivedPaths`, `IsSingletonHandler`, `FindSingletonHandlerByLeaf`, `GetHandlerActions`, `GetMonitorByHandler`, `HasDynamicFields` |
| One field's metadata | `tik4net/Winbox/WinboxJgField.cs` | `Key`, `WireType`, `UiType`, `ReadOnly`, `EnumMap`, `MaskKey`, `IsRange`, `RefHandler`, `OptKey`, `NotKey` |
| apiName↔key + **typed value ENCODE (writes)** | `tik4net/Winbox/WinboxFieldResolver.cs` (name↔key), `.Encode.cs` (`EncodeField`, the `switch(uiType)`), `.Aliases.cs` (shipped aliases), `.Values.cs` (value statics) | `ResolveKey`, `EncodeField`, `BuildKeyToApiName` |
| M2 record → API field **DECODE (reads)** | `tik4net/Winbox/WinboxRecordCodec.cs` (decode, references), `.Format.cs` (`FormatTyped`, the `switch(jf.UiType)`), `.RouterClock.cs` | `DecodeRecord`, `FormatTyped` |
| apiPath→handler aliases (stable text bridge) | `tik4net/Winbox/WinboxHandlerMap.cs` | `ShippedAlias`, `Resolve`, `AddOverride`, `TryResolveSubtypeFilter` |
| name ↔ M2 .id of referenced tables (both directions, member maps) | `tik4net/Winbox/WinboxReferenceTables.cs` | `NameOf`, `MembersOf`, `FindIdByNameAsync`, `ResolveReference` |

Design split (keep it): handler NUMBERS + field KEYS come **live from the `.jg`** (version-volatile);
only the **stable text** (apiPath↔menu-label aliases, apiName↔label) is shipped in C#. See
`[[project_winbox_native_resolver]]`, `[[ref_jg_catalog]]`, and `Docs/winbox-native-m2-protocol.md`.

## Workflows

### Add a new PATH (entity not reachable over native → "no M2 handler mapping")
1. Find the window in the `.jg` (`grep`/`jg_analyze detail`); note its `path:[…]` and the menu label.
2. If the menu-label breadcrumb already equals the API leaf, it resolves automatically. Otherwise add a
   shipped alias `apiPath → /menu-label/path` to `WinboxHandlerMap.ShippedAlias` (handler stays live from
   the `.jg`). One-off / experiment: `connection.PathOverride(apiPath, new[]{maj,min})`.
3. Verify: `LoadAll<Entity>()` over WinboxNative returns rows (or 0, not a throw).

### Add / fix a FIELD encoding
1. `jg_analyze detail` or grep the field in the window → get its `id` (key+wire type) and `type` (uitype),
   plus any `opt`/`not`/`maskid`/`values`.
2. If it's an existing uitype, the resolver/codec already handle it. For a **new uitype**: read
   `types.<uitype>.put`/`.get`/`.fromstr` in `master*.js`, then:
   - ENCODE: add a `case "<uitype>"` to `WinboxFieldResolver.EncodeField`'s `switch(uiType)` (use the
     `M2Message` encoders; emit `opt`/`not` flags if wrapped — see Gotcha below).
   - DECODE: add the matching `case` to `WinboxRecordCodec.FormatTyped`'s `switch(jf.UiType)`.
3. Trace the write (`OnWriteRow` / `Describe`) to confirm the exact bytes match what `master.js` produces,
   then test the round-trip live (write over native, read back, assert).

### Add an ACTION verb (e.g. `/x/run`) or a streaming MONITOR
- Actions: a `.jg` `doit`/`action` with `cmd:N` on the handler → `WinboxNativeM2Operations.InvokeAction`,
  dispatched by `RunVerb`'s default case via `WinboxJgCatalog.GetHandlerActions`. Call over
  `ExecuteNonQuery` (no result set).
- Monitors: a `type:'query'` (or `action`+`pollcmd`) window → `WinboxMonitorSpec` (start/poll/cancel cmds)
  via `GetMonitorByHandler`, driven by `MonitorLoop` (start → poll every `autorefresh` → cancel).

## Gotchas (live-verified — burn these in)

- **Board-gated windows.** One menu path can have several windows, each `pred:{type:'board',…}`. e.g.
  `/system/health` = `[24,29] map` (non-x86) + `[24,14] item` singleton (x86, get-singleton). The catalog
  ignores preds; the connection picks the singleton variant via `FindSingletonHandlerByLeaf`. If a path
  reads NotImplemented, check whether another window for the same label fits this board.
- **opt/not-wrapped scalars need their flag bool.** A field wrapped `opt→[not→]value` (e.g. firewall
  `protocol`) is IGNORED by the router unless you also send the `opt` present-flag bool (and `not` for a
  leading `!`). `EncodeField` emits these on the enum-static-map and generic scalar paths; the `set` and
  multinumberrange paths emit their own. Symptom of forgetting: `'ports can be specified if proto is
  tcp,udp,…'` and similar "X requires Y" traps.
- **List fields = flat `u32[]`.** `multinumberrange`/`numberrangelist` (vlan-ids, dst-port, dscp, pcp) ride
  as `[lo0,hi0,lo1,hi1,…]` (a bare `n` → `[n,n]`). `multinumber` (tagged/untagged, topics, proxy ports) is
  one element per slot, each encoded by the SCALAR rules in order — dropdown reference → static enum map →
  literal number — and an element matching none of the three **throws** (`WinboxFieldValueException`): a
  dropped element sends a shorter list the router accepts without complaint. Everything else with an array
  wire type still throws `WinboxFieldResolutionException`. New list types: implement, don't send a string.
- **One WINDOW, one key, two fields.** The `.jg` id prefix's CASE is part of the identity: `/ip/dhcp-client`
  declares `u12` ('Add Default Route', scalar enum) *and* `U12` ('DHCP Options', a `multinumber`) on key
  `0x12`, and the router sends BOTH in one record. `M2Message.ParseAllFields` files a duplicate of differing
  arrayness under an arrayness-qualified key (`WinboxM2Protocol.TypedKey`) and the resolver registers both
  spellings; decode asks qualified-first. Symptom when this goes wrong: one of the two fields simply
  absent, the other wearing its name. Before blaming a decoder, dump the frame with a **duplicate-tolerant** TLV walk —
  the ordinary parse cannot show you the field it dropped.
- **A NAME can collide even when the keys do not.** Two windows on handler `[47,1]` each have an 'Enabled'
  (`b4` client, `b6` server) and the singleton carries both. Window scoping names the right key, but the
  handler map still names the other one too, and the decode takes the first name it can use — so the RECORD's
  field order decides. `BuildKeyToApiName` is first-wins on the name as well as the key.
- **A list element can be a compound.** `types.multi.tostr` renders each element through the ELEMENT's type,
  and that type may be a `union` (first member present wins — `types.union.get` with `single:1`) or a `tuple`
  (parts joined by its `sep`, empty parts contributing no separator). `WinboxJgField.ElementParts` carries
  them. A `network` part's sibling is a NETMASK; a `network6` part's is the PREFIX LENGTH itself.
- **`multibits` is a `set`, not an `enm`** — a bitmask over the map's INDICES. It has an `EnumMap`, so it
  falls through to the scalar-enum branch unless handled: a value of 0 then reads as the member at index 0
  instead of as the empty set.
- **`postfix` is a unit the API puts in the value.** webfig paints it beside the input box and leaves `tostr`
  bare; RouterOS prints `8s`. Only the TIME postfixes `'s'`/`'ms'` are acted on — a `number` (or an enum map
  miss) with one is a duration (`ping-timeout` 60 → `1m`); `'min'`, `'PPM'` are printed bare by the API too.
- **`clocktime` is seconds since midnight, printed `HH:MM:SS`** (`types.clocktime.tostr` = `val % 86400`).
  It can be an `enm`'s element too (scheduler `start-time`: map `{4294967295:'startup'}`, else a time of day).
- **A referenced table's row name is `name`, or its window's `nameval`** when it has no `name` field —
  `/queue/type` names rows by 'Type Name', and without the fallback queue-simple `queue` read as `*FFFFFFFA`.
- **Enum MEMBERS skip the field-label override map.** `LabelOverride` renames the interface 'Tx'/'Rx' counter
  labels; applied to a member it turned vxlan `rem-csum=tx` into `tx-byte`. A contraction's apostrophe is
  dropped like the abbreviation dot (`Don't Fragment` → `dont-fragment`).
- **A `separate:1` tuple's `postfix` belongs to its parts** — Burst Time `{tuple,postfix:'s'}` makes the
  upload/download halves durations (`7s/9s`).
- **A declared field can still vanish on a shared handler — check the decode, not just the name.** Dump the
  resolver (`BuildKeyToApiName`/`BuildKeyToField`) for the path first. Three causes seen on 7.24.2: another
  window's opt/not flag consuming the key (UPnP `show-dummy-rule` — consumed only when no other field owns it);
  an ancestor path's synthetic taking a window's key (ipip `local-address` vs base `mac-address` — inherited
  synthetics rank below the window); a deck pane filter the API does not apply (bonding — `PrintsEveryPane`).
- **An interface subtype's own alias set is merged over `/interface`'s** (counter names, `type`, `mac-address`).
- **`0xFE0008` is `inactive` on routing tables, `invalid` on VRRP**; hotspot `default` = `*0` row, ip-binding
  `bypassed` = `type=bypassed`, lease `blocked` = `block-access` — derived bools, no key of their own.
- **A tuple under an `opt` is one field named by the opt** (tunnels' `keepalive=10s,10`); `separate:1` splits a
  tuple only when its parts carry names. Numeric/interval tuples are written by splitting on `sep`; others refused.
- **Find an unnamed key by moving it.** Dump the raw record with the resolver's `BuildKeyToApiName` beside it (a
  temporary probe reaching `MakeResolver` by reflection), set the value over the API, dump again, diff; read with
  getall flags `0x10000007` or stats keys are missing. `0xFE001C` (string list) is the row's `.about`; the all-ones
  marker on a `def:4294967295` field can be a printed word (`certificate=none`, `trust-store=all`).
- **An `X/Y rest` tuple of two unnamed parts is two API fields** ('Orig./Repl. Bytes' → `orig-bytes`/`repl-bytes`,
  'Tx/Rx BPDU's' → `tx-bpdu`/`rx-bpdu`). **One key can carry a bool and a number** (`b1f` flag + `q1f` counter on
  `/ip/firewall/connection`): duplicates are qualified by kind — array, bool, text, other scalar (`TypedKey.KindOf`).
- **A key that "does not move" may be hidden, not absent.** vrrp `connection-tracking-mode` looked unsent until the
  parser kept a u32 beside the bool on `0x17`; a raw dump from an older parser cannot show it. A constant read-only
  flag (tracking `active-ipv4`, `managed`) still cannot be paired until a row shows the other value.
- **A `pair` dropdown draws from several tables.** `enm.pair.toString` tries each source in order; queue-tree
  `parent` is an interface OR a queue. `WinboxJgField.RefHandlers` holds them all (`RefHandler` = the first) —
  resolve, prefetch and encode over the whole list, or a second-table id reads back as a raw `*10002C1`.
- **A `group` of boxes can be ONE API field.** Firewall `limit` (`!10,5:packet`), `dst-limit`, `tos` (`0xBC/0xF0`)
  read as `limit`+`burst`+`mode`, `tos`+`tos-mask`, … from the catalog. Ship a synthetic with its own codec and
  consume the other boxes' keys, or the window field takes the name back whenever the frame lists one of its keys
  first (a row native wrote carries keys an API write leaves out). A window can also lack a box the router takes:
  raw stores bridge ports and packet-mark in the filter window's keys. Test with a row WRITTEN over native.
- **One handler, several windows, each numbering its fields from 1.** `[28,0]` is the UPnP settings
  singleton (`b1` 'Enabled') AND the UPnP interface list (`u1` 'Interface'). Fields are filed per WINDOW as
  well as per handler, and the resolver reads action → window → handler; a key→name inversion of the
  handler map alone answers with whichever window parsed first. Symptom: a row missing a field entirely
  ("Missing field 'interface'") while a sibling field of the other window appears in its place.
- **Read command per window kind:** singleton (`item`) = `GetSingleton` (`0xFE000D`); list (`map`) =
  `GetAll` (`0xFE0004`) + `Flags` = `WinboxJgCatalog.GetReadFlags` (`0x10000005` | the window's `refreshfilter` |
  `refetchonopen`, + stats bit when `HasDynamicFields`). Wrong one → 0xFE0002/3/4.
- **`.id`/SESSION_ID is u8 for ≤255, u32 above** — `M2Message.SessionIdField` auto-switches; a handle can
  exceed 255 (mproxy/monitor). A monitor `.id` can exceed `int.MaxValue` (true u32).
- **`0xA0` str_array trap** in TLV parsing — RouterOS 7.x sends it (e.g. `[msg-proxy-7.21.4]`); the parser
  must skip it or it misaligns (`M2Message.SkipTypeBytes`).
- **Error codes collide with command numbers** — an error only counts in `SysKey.ErrorCode` (`0xFF0008`).
  `0xFE0002`=NotImplemented, `0xFE0004`=ObjectNonexistent (also the getall terminator), `0xFE0006`=often
  "action failed" (RouterOS reuses it for "already have"/"unsupported device type" — match the error TEXT,
  see `WinboxNativeConnection.TranslateM2Error`).
- **`.jg` fetch:** the on-disk file is `<name>.jg.gz` (gzip), served by mproxy `[2,2] cmd=7` (static), NOT
  cmd=3 (the user's own `/file` files, `Docs/winbox-native-m2-protocol.md` §25.8). Also available over plain HTTP `GET /webfig/<name>.jg` with
  `Accept-Encoding: gzip` (else HTTP 406).

- **A `getall` row can be a sketch of the list columns — the window's `refreshfilter` bits fill it in.** 6.x routes
  send scope/target-scope/routing-mark only with `0x20000` (their `refreshfilter:131072`; §35.1). Before calling a
  declared field "not sent", `get-one` the row; if that carries it, read the window's flag attributes and webfig's
  `ObjectMap.getall` before sweeping flags — a sweep of the low byte missed this one. A key one version's window
  leaves unnamed and another names elsewhere is a `FallbackFields` entry, not a synthetic.
- **A list element's unnamed `{tuple,ro:1}` half is the API's `<field>-status`** (6.x route `gateway-status`, §35.2) —
  kept in `ElementStatusParts`, never in `ElementParts`.
- **One path, one entry in a shipped table.** The alias tables are indexer initializers: a second `["/path"] =` silently
  replaces the first (`/routing/ospf/instance` lost `inactive` that way). `WinboxShippedTableDuplicateKeyTests` fails on it
  — extend the existing entry instead.

- **An alias set is inherited by every child path without an entry of its own** — key aliases and, on the same handler,
  synthetics. `/ip/smb`'s `0x3 → comment` hid every `/ip/smb/users` comment. Give the child an (empty) entry.
- **A window can declare the wrong key.** EoIPv6's DSCP is `u3eb` in the catalog and `0x7D7` on the router. Prove a pairing by
  a ROUND TRIP — write natively, read over the API — not by a read alone, which decodes whatever the window claims (§36.3).
- **A `flag` may carry `val:` or `inv:1`** (§36.1), and several `multi` fields may share one message-list key, each reading
  its own element sub-key (§36.2).

## Verify like the rest of the suite
Run the native tests (`tik4net.integrationtests/`, transport via `winboxnative.runsettings`) and the `mikrotik-tests`
skill. A full WinboxNative pass is the regression net for any shared encode/decode change (the throw-loud
guard will surface silent drops as failures — that's the point). Always delete temporary probe
test classes when done.

## References
- Memory: `[[ref_winbox_health_and_lists]]` (health board-gating, list encoding, opt-flag gotcha),
  `[[ref_jg_catalog]]`, `[[project_winbox_native_resolver]]`, `[[feedback_winbox_encoding_from_js]]`,
  `[[project_mcp_multitransport_trace]]`.
- Notes: `Docs/winbox-native-m2-protocol.md`, `Docs/jg-catalog-format.md`, `Docs/README.md`.
- Sibling skills: `mikrotik` (MCP queries), `mikrotik-cli-probe` (terminal layer), `mikrotik-tests`,
  `entity-generator` (scaffold the O/R entity once the native path works).
