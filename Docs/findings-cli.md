# CLI/PTY transports (Telnet, SSH, MAC-Telnet, WinBox terminal) — RouterOS ground truth

How RouterOS's terminal actually behaves, and how the CLI-family transports are built on top of it.
Complements the MAC-layer specifics in [findings-mactelnet.md](findings-mactelnet.md), and the WinBox `mepty` terminal's byte-ack protocol in
[findings-mepty-byte-ack.md](findings-mepty-byte-ack.md). Probe tool:
[`telnet-cli-probe.ps1`](../Tools/probes/telnet-cli-probe.ps1).

> **Section numbers are stable.** The C# implementation and other `Docs/` files cite this document by
> section number (grep for `findings-cli.md §` under `tik4net/`, `tik4net.integrationtests/`,
> `tik4net.unittests/` and `Docs/` to see every citation). Do not renumber a heading without checking,
> and updating, everyone who cites it.

> **Principle:** Telnet, SSH, MAC-Telnet, WinBox-CLI and WinBox-CLI-MAC are one transport family, not
> five. All five drive `ITikConnection` the same way: `ITikCommand` is turned into a RouterOS CLI
> string (a `print … as-value` read, serialised to DSV or JSON where needed, or a bare command line for a write), sent over a raw
> VT100 terminal, and the reply is stripped of ANSI/echo/prompt and parsed back into records. No binary
> `!re` sentences anywhere in this family — `.id` comes from the printed output, not from the API.

> Superseded diagnoses, incidents and pinned measurements for this area are in
> [`findings-cli-history.md`](findings-cli-history.md); this document describes current behaviour only.

## Architecture

```
tik4net/Cli/                 shared by every PTY transport
├── CliConnectionBase.cs       ITikConnection over a CLI text channel — print/add/set/monitor dispatch
├── CliCommandBuilder.cs       ITikCommand → RouterOS CLI text (quoting, print modifiers, :serialize)
├── CliOutputParser.cs         as-value text → TikRecordSentence (plus the torch table parser)
├── CliJsonParser.cs           :serialize to=json output → TikRecordSentence
├── CliDsvParser.cs            per-row :serialize to=dsv output → TikRecordSentence (the RouterOS 7 read)
├── CliValueNormalizer.cs      as-value/JSON spellings → the API's (durations, sentinels, ids)
├── CliEndMarker.cs            how a command is framed so its end can be found (without-paging, the write end marker)
├── CliPromptText.cs           whether the text so far ends at the prompt that ends the answer
├── CliOutputCleaner.cs        echo/prompt trimming, echo alignment, router log-line detection
├── CliErrorParser.cs          CLI output text → Tik*Exception
├── CliTableParser.cs          interactive (non as-value) table output, by column offset
├── CliLineStreamer.cs         carves completed lines out of a growing read buffer
├── CliPromptSettle.cs         when a command's read is over, on all four terminal clients (§4)
├── CliConsole.cs              the console over a carrier (ICliConsoleCarrier.cs): the prologue, command read, quiet read, drain
├── CliPtySession.cs           the PTY carrier over a byte stream (ICliByteStream.cs): Telnet's and SSH's poll, login reads, writes
├── CliMonitorVerbs.cs         per-verb snapshot modifiers for monitor commands
├── CliSafeModeParser.cs       Safe Mode prompt/response parsing
├── RouterOsCliLogin.cs        shared login sequence and prompt detection
├── Vt100State.cs / VtStripper.cs   VT100 cursor-probe negotiation and ANSI stripping
└── CliReadTimeout.cs           receive-deadline exception with the last-seen screen text attached

tik4net/Telnet/                TelnetClient.cs, TelnetConnection.cs, TelnetNegotiator.cs
tik4net/MacTelnet/              MacTelnetUdpClient.cs, MacTelnetConnection.cs — see findings-mactelnet.md
tik4net/WinboxCli/               WinboxCliClient.cs, WinboxCliConnection.cs — the mepty terminal
tik4net/WinboxCliMac/            WinboxCliMacConnection.cs — mepty over the MAC layer
tik4net.ssh/                    SshConnection.cs, SshShellClient.cs, Tik4NetSsh.cs
```

Each transport owns only its byte I/O and login handshake; `RouterOsCliLogin`, the `Cli/` parsers and
`CliCommandBuilder` are shared, so a RouterOS behaviour fixed once is fixed on all five transports.

### From `ITikCommand` to a command line

The path becomes the CLI menu by joining its segments with spaces (`/ip/firewall/filter/print` →
`/ip firewall filter print`, `CliCommandBuilder.ApiPathToCli`). What follows depends on the verb:

| Verb | Sent as | Reference |
|---|---|---|
| `print` | a counted read: per-row DSV on RouterOS 7, `:serialize to=json` for an `IsFreeText` entity, plain as-value otherwise — whole-table or in `:pick`/`from=` windows | §1 |
| `add` | `:put [/path add k=v …]` — the answer is the new `.id` | §8 |
| `set`, `remove`, `enable`, `disable`, `move`, `unset`, `comment` | `/path verb numbers=*N k=v …`; any other `.id` quoted, `numbers="a,*2"` | §8 |
| `run`, and any other command given an `.id` | the rows as the quoted positional argument: `/path run "*N"` | §8 |
| `get` | `:put [/path get number=*N value-name=x]` | §8 |
| `/execute … as-string` | `:put [:convert to=base64 [/execute script="…" as-string]]`, the output decoded from base64 | §8 |
| a monitor verb | a `once` snapshot, or the bare interactive form for `ping`/`traceroute` | §9 |
| anything else | `/path verb k=v …` | |

**Filters** become the `where` clause (`CliCommandBuilder.BuildWhereClause`), and inside a window the same
text is the parenthesised `find (…)` clause. The API's query words are a postfix **stack**, not a list to AND:
`?#|`, `?#&` and `?#!` combine the predicates before them into `(a || b)`, `(a && b)` and `!(a)`, and whatever
is left is joined with `&&`. A value prefixed `!`, `>`, `<` or `~` becomes `!=`, `>`, `<` or `~`; a filter with
no value (the API's `?name`, "has a value") is `name~"."`, and an empty one is `name=""` (§3). Quoting and
boolean spelling are §2.

**`.proplist` never reaches the wire.** RouterOS's own `proplist=` refuses the whole read over one unknown name
(§1, flag fields), where the API ignores it, so the read asks for the full field set — adding `detail`, and
retrying without it when a singleton answers `bad parameter detail` — and trims the rows client-side
(`TikProplist.Apply`, applied by the connection base for every transport that cannot send a proplist).

**The `ITikCommand` surface over a terminal.** A CLI connection reports `Crud`, `Listen`, `SafeMode`,
`RawCommand` and `AsyncCommands` — not `Streaming`, and not `CancelInFlight`:

- `ExecuteWithCallbackAsync`, `LoadWithCallbackAsync` and `LoadListenWithCallbackAsync` are emulated by polling on a
  background worker (`ITikMonitorTransport.RunMonitorAsync`): a `listen` re-reads the table every second and
  diffs it by `.id` (a vanished row is reported as `.dead=true`), a monitor verb re-issues its snapshot every
  500 ms. Cancelling the run's token stops that worker.
- `ExecuteListWithDuration` throws `TikConnectionCapabilityNotSupportedException`; `ExecuteListUntilDone` is an
  ordinary `ExecuteList`.
- `CallCommandSync`/`CallCommandAsync` and `CreateRawCommand` send RouterOS CLI text verbatim — no path
  rewrite, no `where`, no `proplist`.
- Commands are serialised on one command lock, so a second caller queues rather than interleaving. A
  cancellation token is free while queued; after dispatch it takes effect once the response has been read to
  its end (`Cooperative`, the default), or abandons the read and closes the connection (`AbandonAndClose`) —
  see `TikCancellationMode`.

---

## 1. Output format: `print as-value`, `:put`, `detail`, `stats`, and free-text fields

### `print as-value` only materialises inside `:put [ … ]`

A bare `/interface print as-value` typed into a PTY returns **nothing** — just the command echo and
the next prompt. `as-value` only appears in a **script context**, so every read is wrapped:

```
:put [/interface print detail as-value where name=ether1]
```

The output of `:put` is **one line**, with every record's fields chained together by `;`; the
**boundary between records is `.id=`** (a singleton with no `.id` is a single record). This is not
one-line-per-record — `CliOutputParser.ParseAsValue` splits records at `.id` boundaries, not at line
breaks.

### Reading a table in windows: `from=`, `:pick`, and where each one bites

A read can be split into windows instead of asking for the whole table at once — `CliReadPageSize` and
`ITikCliPagedReadConnection`. Everything below was measured on 7.24 against a 1672-row `/ip firewall mangle`.

`from=` is the row selector:

| | |
|---|---|
| accepts | a comma-separated list of positional indices (`from=0,1,2`) **or** `.id` values (`from=*B0B,*1192`) |
| also accepts | an array expression — `from=[:pick [/path find] 0 100]` |
| rejects | a range: `from=0-4` is *expected end of command* |
| rejects | an **empty** array: *invalid value for argument from* |
| an index past the last row | **`no such item`** — an out-of-range positional window is an error, not a short answer |
| an `.id` that is gone | the line is **aborted**, never shortened — but what it prints depends on how the id went: a nonexistent id answers `interrupted`, a prompt, then `no such item (4)` written over that prompt and a second prompt; an id that **vanished between the window's `find` and its `print`** answers `interrupted` and one prompt, with no rows and no error text at all |
| replies | in **the order the selector lists**, not table order — `from=1,0` returns row 1 then row 0 |
| combines with | `detail`, and with `where` |
| prints more than the API | on `/file`, the `contents` of **every** row it names; the API, REST and a print without `from=` stop at 4095 bytes (a file of 4096 bytes or more has no `contents`), measured on 7.21.5 with files of 4094–4097 bytes. 6.49.13 does not do this |

A `/file` window (and a `/log` one, whose print refuses `from=`) therefore names its rows with a `where` over the window's ids instead,
`where ([:typeof [:find $w $".id"]]="num")` — the same rows in the same order, and the API's `contents` rule,
at the cost of one pass over the table per window (`CliCommandBuilder.WindowByWhere`). With `from=`, a router
with User Manager's files sent ~216 KB for one read (a 103 KB SQLite WAL among them), and RouterOS dropped its
own MAC-Telnet output under it ([findings-mactelnet.md](findings-mactelnet.md)).

**A `where` window skips a row that vanished after its `find`**, where `from=` aborts the line. On a full
1000-line `/log` (7.21.5), `:local w [:pick [/log find] 0 100]`, five `:log info` lines, then the `where` print:
100 ids, **95 rows** — the five oldest rotated out between the two; without the lines in between, 100 and 100. So
`#w=` over-counts such a window's answer, and its print is counted on its own instead: bound to `$d`, written,
then `:put ("#n=" . [:len $d] …)` as a whole-table read does (`CliCommandBuilder.BuildCountedRead`), all inside the
window's `:if`. The rows are checked against `#n=`, `#w=` still ends the loop, and the next window starts as many
places earlier as rows vanished, since every row after them has moved up (`CliPagedReader`). A full log under
login churn loses its oldest line about once a login, which is what the window at offset 0 holds.

**It must come before `where`.** RouterOS lets a `where` expression consume the rest of the line, so
`… as-value where chain=x from=0,1` swallows the selector and the router answers with the **whole table** —
measured, 1672 rows where 2 were asked for. Placed first, both apply: the window is taken, then filtered
inside it. `CliCommandBuilder.AppendFrom` is the one place that gets to decide this.

The window itself comes from `:pick [/path find] <start> <end>`, and the reason is the common case rather
than the large one. **`:pick` clamps** — a window past the end is an empty array, not an error — so a table
smaller than one page is answered by the *first* request. A row count up front would work too and is what
this was built with first, but it costs a round trip on every read: measured over MAC-Telnet, a two-row read
took 400 ms with a count query in front of it and 177 ms without, and small reads are the common ones.

Three consequences for the command shape:

- **`from=` rejects an empty array**, which a table whose size is an exact multiple of the page hits on its
  last window. Hence the `:if ([:len $w] > 0)` guard. Reading that error as end-of-data would work today and
  is deliberately not done: a wording that ever covered anything else would turn a real failure into a
  silently short table.
- **The window states its own size**, `:put ("#w=" . [:len $w])`, and that number does two jobs. It ends
  the loop, and it is the router's own count of the rows the answer must carry: the window's print never
  carries a filter of its own (see below), so every id in it names one row, and the records parsed from the
  answer are checked against it — a short window is taken again with half the rows, down to one
  ([findings-mactelnet.md](findings-mactelnet.md) §9.6), and any other mismatch is refused as
  `TikConnectionResponseIncompleteException`. That is an exact completeness check, like the whole-table count below. It holds only because the print is
  unfiltered: a `where` applied inside a window legitimately prints fewer rows than ids (a 3-id window
  answered 2 records under a filter), which is why a filtered read puts its clause in the window's `find`
  instead. A `/file` or `/log` window is the exception: its `where` over ids skips a vanished row, so its
  answer is checked against its own `#n=` count (above).
- **Order is preserved.** `find` returns ids in the same order `print` does — verified on `/ip firewall
  mangle` (ordered: `*B0B;*1192;*1191;…`, matching rows 0,1,2) and on `/ip service` (unordered, ids not
  sequential, same sequence both ways). Since `from=` replies in the order listed, a windowed read has the
  same row order as a single-command one, which `IsOrdered` entities depend on.

The cost is one request per window plus, when the row count is an exact multiple of the page, one final
empty window to discover the end.

**A table that reaps its own rows interrupts windows.** Measured on `/ip firewall connection` with ~5000 rows
turning over every 30 s (UDP datagrams to random router ports): 1.4–2.4 % of windows came back `interrupted`
— a row the window's `find` named was gone by its `print`. That is enough to fail most paged reads of the
table, so an interrupted window is **taken again**: the retry re-runs `find` and names the rows that exist now.
With up to three retries, 20 of 20 reads completed under the same churn (30 retries, each succeeding first
time). Before, an interrupted *first* window was indistinguishable from a menu with no `find` and switched
paging off for the connection. A **whole-table** `print` is not affected at all — 12 of 12 complete under the
same churn, plain and counted, every `#n=` matching its rows — because RouterOS evaluates it in one go.

**A filtered read is windowed with its filter in the `find`.** The caller's clause goes into the window's own
`find (…)`, so the windows cover **matching rows only** and the print inside them carries no `where` of its
own. Applying the filter inside an *unfiltered* window is the thing that does not work: it is correct but
multiplies the work instead of shrinking it — 49 matching rows of 1672 cost 1190 ms that way against 72 ms
with the filter in the `find` (router-side, page size 20; over MAC-Telnet the same read cost 9.6 s against
well under a second unpaged) — and it breaks what `#w=` means, since a filter legitimately prints fewer rows
than the window held. The filter therefore lives in exactly one of the two places, and in the `find`.

What a filtered window costs against reading the same thing in one command is the `find` being re-evaluated
per window: 1623 rows of 1672 take 736 ms in 17 windows against 44 ms unpaged, where a selective filter is
free (one row of 681: 9.7 ms windowed, 15.8 ms unpaged). What it buys is a **bounded answer** — the unpaged
read of those 1623 rows is one huge reply, the shape that stalls mid-print and floods the MAC layer.

**`find` takes a clause two ways, and only one of them is the `where` grammar.** Bare
`find chain=prerouting` is parsed as the verb's **arguments**: a leading `!` is a `syntax error`
(`find !(chain=prerouting)`) and an unknown field is refused by name (`find bogus=1` → `bad parameter
bogus`), where `print … where bogus=1` simply matches nothing. Wrapped in **one pair of parentheses** the
clause is an **expression** instead, parsed by the same grammar `where` uses, and every form
`CliCommandBuilder.BuildWhereClause` can emit is accepted: equality, `!=`, `>`, `<`, `~`, a bare name, an
explicit `=""`, `(a || b)`, `(a && b)`, `!(a)`, a top-level `&&` join, and a quoted value. Verified on 7.24
against `print … where` for each form, by row count **and** by id sequence — same rows, same order, 0 to
1623 of them. `find` also sees fields the print in hand does not emit: `default-name` (detail-only),
`rx-byte`, and `bytes` (only in `print stats`) all filter correctly, because the expression is evaluated
against the row rather than against the print's output.

### Counting a whole-table answer

A read that is not windowed is counted too. `CliCommandBuilder.BuildCountedRead` binds the print to a
variable and writes the router's own count after it, in one evaluation:

```
:local d [/path print as-value]; :put $d; :put ("#n=" . [:len $d] . "/" . [:typeof [:find $d [:pick $d 0]]])
```

`:put $d` is **byte-identical** to `:put [/path print as-value]`, and `:serialize to=json $d` to the direct
JSON form — both measured on a list menu (`/ip service`) and a singleton (`/system identity`) — so binding
the answer changes nothing about how it is parsed. The records read back must match the count, or the read
is refused with `TikConnectionResponseIncompleteException`; an answer that ends without the marker is refused
too, since the marker is always the router's last output.

**What `[:len]` counts is the trap**, and it is why the marker carries a kind:

| `print as-value` of | `[:len $d]` | `[:typeof [:pick $d 0]]` | `[:typeof [:find $d [:pick $d 0]]]` |
|---|---|---|---|
| a list menu, 3 rows (`/interface`) | 3 | `array` | `num` |
| a list filtered to 1 row | 1 | `array` | `num` |
| an empty table | 0 | `nil` | `nil` |
| a singleton (`/system identity`) | **1 — its field count** | `str` | `nil` |
| a singleton (`/ip dns`) | **19** | `time` | `nil` |
| a monitor snapshot (`/interface ethernet monitor … once`) | 7 | — | `nil` |

A singleton's answer is one record held as a keyed array, so `:len` counts its fields. `:find` tells the two
shapes apart — a list answers the index `0`, a keyed array `nil` — where the first element's own type cannot:
a singleton's first field can be of any type, `/ip dns` has several `array` fields. So `num` means the length
is the row count, and anything else means one record, or none when the length is 0. The marker for the
1672-row mangle table reads `#n=1672/num`.

Two alternatives that do **not** work, both measured rather than reasoned about:

- **`:foreach i in=[/path find] do={ :put [/path get $i] }`** produces one record per iteration, `.id`
  included, and avoids building the whole array in script memory — but it is still one command, so the
  router streams the lot and nothing paces it. Over MAC-Telnet it is *worse* than a single print: 51 and 57
  wide datagram gaps against roughly 30, and a timeout on the third run.
- **`:serialize to=dsv … options=dsv.remap`** drops the repeated field names — 164 583 characters against
  272 884 for the same table as-value, a 40 % saving. That is volume, not delivery: still one answer in one
  command.

### `detail` is required for the full field set

`:put [/path print as-value]` alone returns only **summary columns** — e.g. `/interface` omits
`default-name`, `mtu`, `rx-byte`. The full field set (parity with the binary API) requires
`print detail as-value`, so the print driver (`CliPrintDriver`) adds `detail` to every table read itself and
reads a menu that refuses the word (many singletons do) without it, remembering that per menu. The binary API
has no such split: it prints every field with or without `=detail=`.

### `as-value` spells values the router's way, not the API's

`print` and the binary API render a field for a reader; `as-value` renders it for a script, and the two
disagree on five kinds of value. Measured across the audited paths on 7.24.4:

| | `print` / API | `as-value` |
|---|---|---|
| durations | `15s`, `1w`, `5m`, `100ms` | `00:00:15`, `1w00:00:00`, `00:05:00`, `00:00:00.100` |
| a zero spelled as a word | `mtu=auto`, `mrru=disabled`, `max-sessions=unlimited`, `dscp=inherit` | `0`, `0`, `0`, `256` |
| scaled fixed-point | `bucket-size=0.1`, `freq-drift=-40.955`, `gmt-offset=+02:00` | `100`, `-40955`, `7200` |
| a number the API prints in base 16 | `icmp-rate-mask=0x1818`, `0x1AB` | `6168`, `427` |
| an IPv4 address in an IPv6 slot | `local=192.168.88.236` | `::ffff:192.168.88.236` |

An empty `comment` is the sixth: RouterOS 6.49.13 prints `comment=` for a row that has none, where 7.24.4 and the
API print nothing. RouterOS has no empty comment (`set comment=""` clears it), so the parse drops the word
(`TikEmptyComment`, shared with WinBox native, whose records carry the key empty too).

`CliValueNormalizer` re-spells the five. The durations are the only one of them identifiable from the
value: the others depend on which field the value belongs to. Two fields' `HH:MM:SS` is a clock TIME and
not a duration — `/system/clock` `time` and `/system/scheduler` `start-time`, and that is the whole list.

**An upload/download pair is abbreviated.** `/queue/simple` `max-limit` reads `1000000/2000000` over the API
and `1M/2M` from as-value (`burst-limit`, `burst-threshold` and `limit-at` likewise), measured on 7.24. It is
the pairing that changes the rendering, not the magnitude: the single-valued `/queue/tree max-limit` is bare
digits on both. The suffixes are decimal (`limit-at=500k` reads back `500000`), and a pair written with one
side only is upload with download zero (`max-limit=1M` reads `1000000/0`). Durations run the other way round:
the paired `/queue/simple burst-time` is `10s/10s` on both, while the single `/queue/tree burst-time` is
`10s` against `00:00:10` — which is why the first is a `string` in the O/R mapper and the second a
`TikDuration`. The read-only statistics add a unit: `rate=0bps/0bps` where the API writes `0/0`, as
`/interface/ethernet monitor` writes `rate=1Gbps`. `TikRatePair` and `TikDataRate` read every spelling
(ARCHITECTURE.md, entity conventions 6–7).

### A print the router REFUSES answers with text and no records

`:put [/ip dns print detail as-value]` answers `bad parameter detail (line 1 column 27)` — a singleton
menu has no `detail` modifier. Since as-value output is `key=value;…` or nothing at all, text that parses
to no record is not output: it is the router saying why there is none. `CliOutputParser.ParseRecords`
throws on it, the same positional rule monitors have always used, and with no phrase list.

### Secret fields need `show-sensitive` on RouterOS 7

A sensitive field — a pre-shared key, a WEP key, a RADIUS or MSCHAPv2 password, an IPsec secret — is
**absent from `print as-value`** on RouterOS 7, not empty, and `detail` does not bring it back. The menu's
`print` takes a `show-sensitive` modifier that does:

| 7.24.4, one profile with `wpa2-pre-shared-key` set | result |
|---|---|
| binary API / REST / WinBox native | the key |
| CLI `print detail as-value` | field **not present in the record** |
| CLI `print detail show-sensitive as-value` | the key |

Tab completion answers which menus have it: `/radius`, `/ppp/secret`, the tunnel and VPN-client menus, the
wireless and wifi security menus, `/snmp/community`, `/tool/e-mail`, `/tool/romon` and others offer it;
`/interface/bonding`, `/ip/ipsec/key/rsa` and `/system/ntp/server` do not. RouterOS 6.49.13 has no such word
(`expected end of command`) and prints secrets without it.

The O/R mapper marks each sensitive property (`[TikProperty(…, IsSensitive = true)]`), sets the
`ShowSensitive` transport hint for an entity that has one, and the CLI read adds `show-sensitive`. A menu that refuses
the word is read without it and not asked again on that connection. What any transport returns still depends
on the user's `sensitive` policy. A low-level print is sent as written, so it gets `show-sensitive` only if the
caller writes it.

### `print stats` — counters need a second query

`print detail as-value` does **not** include runtime counters (`bytes`/`packets`, `rx-byte`, …).
Counters only appear in `print stats as-value`, a different column mode that returns counters plus
`.id` and a handful of identity fields — but not the config fields. Combining `detail stats` behaves
like `stats` alone (the config fields disappear). No single modifier returns both, so entities that
need both issue **two queries and merge by `.id`**.

The O/R mapper controls this with the entity metadata flag `IncludeCliStats` (currently set on
`Interface`, `FirewallFilter`/`Mangle`/`Nat`/`Raw`, `QueueSimple`/`Tree`), which
the mapper hands the CLI transports as the `MergeStats` transport hint (`TikTransportHints`, beside the command's
parameters, never a word). `CliPrintDriver` sees the hint, runs
`CliCommandBuilder.BuildPrint` (config) and `CliCommandBuilder.BuildPrintStats` (counters), and merges
the two record sets by `.id` — config fields win on a key collision, and a missing stats side falls
back to config-only rather than dropping the record. The binary API and REST transports never see the
hint — they already get counters from `detail` — and no transport sends it to the router.

### Flag fields are not in `as-value` before RouterOS 7.20

RouterOS **before 7.20** prints no flag field in `print as-value` — no `disabled`, `dynamic`, `running`,
`invalid`, `active` — with or without `detail`, on every menu measured (`/interface`, `/ip address`,
`/ip route`, `/ip firewall filter`, `/ip service`; 7.17rc3 and 7.19.6). The binary API sends them, and
`get` answers them:

```
:put [/interface print as-value where name=ether1]                              (7.19.6)
.id=*2;actual-mtu=1500;comment=;mac-address=AA:BB:CC:DD:EE:FF;name=ether1;type=ether

:put [/interface print as-value proplist=running,disabled where name=ether1]     (7.19.6)
.id=*2;comment=;disabled=false;running=true
```

Named in `proplist=` they come back, explicitly `true` or `false`. 7.20 made that the default — its
changelog: *"console - include flags by default when printing to value"* — and from then on every row
of a menu that has a `disabled` flag carries `disabled=`. A flag that applies to only some rows is
printed on those rows only, on every version and on the binary API alike (`inactive` on a VRRP
interface, `dynamic` on an `/interface` row).

**`proplist=` narrows the row but does not empty it.** Alongside the named fields every row still carries
`.id`, and on a menu whose rows have a `comment` it carries the comment too — measured on 7.19.6 and 7.24.4:
`/ip firewall address-list print as-value proplist=disabled` answers `.id=…;comment=…;disabled=false` per
row, while the same read of `/ip service`, whose rows have no comment, answers `.id=…;disabled=false`. The
other fields are dropped as asked, in every shape (`detail`, `without-paging`, `from=`). So a second read
that names only the flags is not necessarily a small one: on a table of long comments it is nearly the size
of the read it supplements, which is what puts a flags read of a large table within reach of the router's
mid-print stall (`findings-romon.md` §4, "Large reads").

`proplist=` refuses the **whole** read when one name is unknown to the menu —
`input does not match any value of value-name` — whether or not any row matches, so
`print as-value proplist=<names> where false` checks names without reading a row: empty answer = all
known.

tik4net's read path: the O/R mapper hands over the entity's flag fields (`disabled` and the read-only `bool`
properties) as the `FlagFields` transport hint. Once per connection
`CliConnectionBase` reads one `/ip service` row (`CliCommandBuilder.FlagsProbe`); when it carries no
`disabled`, every mapped read with the hint gets a second `print … as-value proplist=<flags>` of the
same rows — same filter, same windows — merged by `.id`. The names are checked once per menu first; a
name the menu refuses is left out (the binary API does not send it either). On 7.20+ the probe is the
only extra command. A read without the hint — a low-level `print` — gets what the router prints.

**A singleton takes no `proplist=` at all**, on either version: `/system clock print as-value
proplist=dst-active` answers `expected end of command` on 7.19.6 and `bad parameter proplist` on 7.24.4.
It needs none — a singleton's plain `print as-value` carries its flags on both (`dst-active`,
`/ip settings ipv4-fast-path-active`) — so the mapper sets no flag fields for an `IsSingleton` entity.
A flags read would have nothing to merge by either, the menu having no `.id`.

**A low-level read gets the flags it NAMES.** A field listed in `.proplist` that no row of the plain read
carries is fetched by name through the same path, so `print` with `.proplist=.id,dynamic` reports
`dynamic` on 7.19.6 exactly as the binary API does. A `.proplist` name the menu does not have is dropped
by the name check, as the API ignores it. A plain low-level `print` — no `.proplist` — still gets only
what the router prints, which before 7.20 is no flags.

### A row id is lowercase hex before 7.20

RouterOS **7.19.6** prints the hex of a row id in lowercase on the CLI — `.id=*59b` in `print as-value`, in
the `:serialize to=json` read, and `*5a0` as the answer to `:put [… add …]` — where its binary API prints
`*59B` and `*5A0` for the same rows. **7.24.4** prints uppercase on both. Measured against the same address-list
rows over Telnet and the binary API on each version. The CLI accepts either spelling back (`set`/`remove
numbers=*5A0` on 7.19.6).

An id is a key, so tik4net spells it the API's way: `CliValueNormalizer.NormalizeId` uppercases a value shaped
`*<hex>` in the `.id` field of every CLI read, and the id an `add` returns. A value of any other shape, or in any
other field, is left alone.

### A number as-value prints, and the word the API prints for it

Some fields store a number whose extreme value the API renders as a word. as-value always gives the
number, so the CLI reader has to know the pairing — and the pairing is a property of the FIELD, not of
the value. Measured on 7.24 by setting a non-sentinel value and reading it back both ways:

| Field | as-value | API | a real value, both ways |
|---|---|---|---|
| `mtu` | `0` | `auto` | `1400` → `1400` |
| `ttl` | `0` | `auto` | `64` → `64` |
| `horizon` | `0` | `none` | `5` → `5` |
| `mrru` | `0` | `disabled` | `1600` → `1600` |
| `max-sessions` | `0` | `unlimited` | `10` → `10` |
| `dscp` | `256` | `inherit` | **`0` → `0`** |

`dscp` is the one that matters: **its zero is a real DSCP class**, and its sentinel is `256`, outside the
field's own 0..63 range. Applying the other five fields' rule to it would have quietly replaced a valid
value with `inherit`.

`horizon` is worth stating too, because it looks like it could have a real zero: setting `horizon=0` reads
back `none` over the API, so 0 and `none` are one state and there is no third case to lose. And `mrru`
cannot be *set* to 0 at all (range 1500..16384), which is what makes 0 unambiguously the disabled state.

### Two fields as-value scales by a thousand, and one it gives in seconds

`bucket-size=5` comes back from as-value as `5000` (the router's own range for the field is 0..10), and
`freq-drift` the same way — a scale on every value, not a sentinel. `/system/clock`'s `gmt-offset` is
seconds east of UTC where the API prints a signed clock offset: `7200` → `+02:00`.

### One field as-value gives in decimal

`/ip/settings` `icmp-rate-mask` reads `0x1AB` over the API and REST — `0x`, upper-case digits, no padding —
and `427` from as-value. It is a property of the field, not of hex values in general: bridge
`priority=0x7000` comes out of as-value already in hex.

### `:serialize to=json` fixes the framing and changes the values

The JSON read is what a free-text field needs (see the section below), and it is not a drop-in
replacement for `as-value` — the same record comes back spelled differently. Measured on 7.24:

| | as-value | `:serialize to=json` |
|---|---|---|
| `ttl=1d` | `1d00:00:00` | `"1970-01-02 00:00:00"` |
| `ttl=52w1d` | `52w1d00:00:00` | `"1971-01-01 00:00:00"` |
| `mac-cookie-timeout=3d` | `3d00:00:00` | `"1970-01-04 00:00:00"` |
| `arp-interval=100ms` | `00:00:00.100` | `"00:00:00"` |
| `mtu`, `gmt-offset` | `1500`, `7200` | `1500`, `7200` (JSON numbers) |

So a duration is rendered as a **date counted from the Unix epoch**, and **sub-second precision is
dropped**. Neither is recoverable from the JSON alone in general: the epoch date has exactly the shape a
real timestamp has through the same serialiser (`last-link-up-time` reads `"2026-08-25 00:27:44"`), and
the milliseconds are simply gone. `CliValueNormalizer` converts the date back for the duration fields
measured to need it and leaves every other date-shaped value alone, so an unlisted duration shows up in
the transport audit while an unlisted timestamp is never turned into a nonsense duration.

None of `:serialize`'s options change this — `options=json.no-string-conversion` and `json.pretty` both
render the date.

**This is why the JSON read is opt-in per entity** rather than the default for CLI transports. It fixes a
failure that only occurs when a value carries the format's own separators, and it costs precision on every
value that does not.

### On RouterOS 7 a read is per-row DSV, so a value keeps its `;`

`comment` is arbitrary user text on every menu, so it can carry as-value's separators — and the failure is
worse than a wrong value. Printed as-value, `comment=a;b=c d` on an interface reads:

```
.id=*3;actual-mtu=1500;comment=a;b=c d;disabled=false;name=ether2;…
```

— a truncated comment **plus a field called `b` that the router never sent** — and `a; b` is indistinguishable
from a list field (below). The parser cannot repair that. So where the router serializes, every as-value read
writes each row on its own as DSV (`CliCommandBuilder.DsvRows`):

```
:local d [/system scheduler print detail as-value]; :if ([:len $d] > 0) do={ … :foreach r in=$d do={:put [:serialize to=dsv delimiter="~^~" options=dsv.remap ({$r})]} }; :put ("#n=" …)
```
```
.id~^~comment~^~disabled~^~interval~^~name~^~policy
*0~^~a; b "q" c\d;e=f~^~true~^~1d00:00:00~^~t4n-semi~^~ftp;reboot;read
.id~^~disabled~^~interval~^~name~^~policy
*2~^~true~^~00:05:00~^~t4n-semi3~^~ftp;reboot;read
```

Measured on 7.24.4 and 7.21.5 (2026-09-28):

| | |
|---|---|
| the values | spelled exactly as as-value spells them (`1d00:00:00`, not the JSON read's `1970-01-02`), so the same normaliser applies |
| `delimiter` | one to three characters ("value of delimiter should not be longer than 3"), printable only — `\07`, `\1E` are an "invalid delimiter" |
| `dsv.wrap-strings` | quotes the HEADER row only; values are never quoted or escaped |
| `dsv.remap` over the whole array | ONE header for every row: a field a row lacks becomes an empty cell (the API leaves it out), and on `/interface` a value landed under another row's column. Hence one `:serialize` per row, `({$r})` — each names exactly the fields it has |
| without `dsv.remap` | the delimiter separates ROWS, each still as-value text — no help |
| a line break in a value | printed as is, so a row's values are gathered until they count as many separators as its header — and, for a break in the row's LAST field (a script's `source`, 7.24.4, 2026-10-01), on up to the next line of field names. Blank lines at the end of a gathered value are dropped: they cannot be told from a blank line between rows, and the answer's last row loses them anyway. A typed read of a free-text field takes the JSON read and keeps them |
| a list | still `;` between elements (`policy=ftp;reboot;read`); DSV carries no type, so `CliDsvParser` joins it with `,` as the API prints it — except `comment`, which is text on every menu |
| cost | 16 720 row serializations in about a second: ~0.1 s on a 1672-row table; the command is ~250 characters longer, which RouterOS 7 echoes once |

The separator is `TikConnectionSetup.CliFieldSeparator` (default `~^~`, `null` = as-value only); a value that holds
it makes the row's count disagree, and the read is refused rather than shifted into the wrong columns. RouterOS 6
has no `:serialize` (`bad command name serialize`), and the connection reads as-value there, where a value holding
`;` is still not read intact. Which one a router is, the connection asks once before its first read, with
`:put [:typeof [:serialize to=dsv delimiter="~^~" ({1})]]` — `str` on RouterOS 7, the refusal on 6.x, and
`invalid delimiter` for a separator RouterOS will not take. Trying the read itself instead failed on 6.x: its
~300 characters echoed through the RoMON relay after the refusal and spoiled the as-value read that followed.
Quoting the comment in the read's own script
works there too (nested `:set ($d->$i->"comment")`), and was measured and rejected: 6.x repaints the typed line
after every character, so ~450 more characters cost ~90 KB of echo per read and timed the RoMON relay out.

### An IPv4 in an IPv6-shaped slot

`/ip/service` `local` reads `::ffff:192.168.88.236` over the CLI and `192.168.88.236` over the API. Unlike
the two above this needs no field knowledge — `::ffff:` followed by a dotted quad cannot be anything else,
so it is recognised by shape, like a duration.

### `as-value` has no escaping — free-text fields go through `:serialize to=json`

`as-value` joins records with `;`, fields with `;` and `=`, and has **no escape mechanism whatsoever**.
Two distinct symptoms follow from that:

- **List-type fields already use `;` internally.** A multi-value field is rendered with `;` **between
  its own elements** — the same character used between fields — e.g.
  `key-usage=key-cert-sign;crl-sign;name=mikrotik-CA`. `CliOutputParser.ParseOrderedFields` handles this
  by treating an element with no `=` as a continuation of the previous field's value (joined with `,`,
  the API's own multi-value separator), splitting only on the **last** `;` before an `=`.
- **A value that itself contains `;`, `=` or a newline is indistinguishable from further fields and
  records.** A file body, a script source or free-form text corrupts the parse outright — newlines
  inside the value become field separators and get silently re-joined as multi-value elements.
  A `=` inside the value puts the value's text where a field name stands: 6.49.21 prints a script whose
  source is `:local a 1` / `:local b "x=y"` / `:put $a` as
  `…;run-count=0;source=:local a 1\r\n:local b "x=y"\r\n:put $a\r\n`, so `:local b "x` arrives as a key.
  Text that is no field name (letters, digits, `-`, `_`, `.`), once a field has been read, is therefore
  taken as that field's value going on, kept as the router wrote it from the separator that cut it, so
  the row stays one row. With no field before it, such text is the router's complaint
  (`failure: already have such address=…`), and `AreRecords` reports it as one.

For fields marked `IsFreeText` on the O/R mapper side (currently `SystemScript.Source`,
`File.Contents`, `SystemScheduler.OnEvent`, `SystemNote.Note`), the entity's load carries the `SerializeRead`
transport hint (and the fields, `FreeTextFields`), which switches the read to
`:put [:serialize to=json [ /path print … as-value ]]`, parsed by `CliJsonParser` instead of
`CliOutputParser`. JSON is escaped, so the read is exact. `CliJsonParser` converts JSON back to the
string wire form the binary API would have produced (`true`/`false` as text, array elements joined with
`,`, an integral-valued float rendered without its fractional part — RouterOS serialises some integer
fields as e.g. `2048.000000`) and **throws** rather than degrading on anything it cannot map (a nested
object, an array of arrays) — a wrong value that parses is worse than a loud failure.

`:serialize` requires **RouterOS 7.13+**. Support is detected per connection from what the router
actually answers, not from a parsed version string: `CliConnectionBase` tries the JSON form once, and
only a router that *refuses* it while support is still unknown falls back to plain `as-value` for the
rest of that connection (and the fallback is only trusted once the plain form actually succeeds — an
unrelated failure of both forms concludes nothing). Support is concluded only from a read that ran the
serialisation: a paged window prints only when it holds ids (`:if ([:len $w] > 0) do={ … }`), so an empty
window is no evidence either way — taken as evidence, an empty free-text menu on 6.49.13 marks the connection
as supporting `:serialize`, and the next free-text menu with rows fails with `bad command name serialize`.
On a pre-7.13 router the as-value read gives a free-text field with its line breaks read as `;`, so the
typed read takes each field the hint names (`FreeTextFields`) again, row by row, with
`:put ([/system script get *N source] . "\n#tik4net-end-of-value")`, which prints the value as stored
(`CliPrintDriver.RereadFreeTextAsync`). A raw `print` carries no hint, and its free-text values keep
the as-value form.

### `/tool/torch`: a different snapshot mechanism entirely

Torch's `as-value` form (with either `once` or `duration`) prints **nothing**, and it rejects the
`once` snapshot modifier other monitors use (`bad parameter once (line 1 column 40)`). Torch is
instead driven by two torch-specific parameters: an explicit `proplist` (RouterOS's default columns
omit `tx-packets`/`rx-packets`) and `freeze-frame-interval=N`, which makes torch append a new,
terminated `Columns:`/data block every `N` seconds instead of redrawing the previous one in place —
turning the display into discrete, parseable snapshots. `duration` must be at least
`2×freeze-frame-interval`, or zero frames are flushed before the command self-terminates.
`CliTorchParser.ParseTorchFrame` reads the field **order** back from each frame's own `Columns:`
declaration rather than assuming it matches the requested `proplist` order, because RouterOS reorders
the columns to its own canonical order regardless of what was requested; only the last complete frame
is parsed. A row is read **by column position** under the frame's header row, a value going to the
column it overlaps: RouterOS right-aligns a bare port and the rates, left-aligns a port printed with its
service name (`23 (telnet)`), and leaves a cell blank where the flow has no value — an `icmp`, `icmpv6`
or `igmp` flow has no ports (7.25.3). Such a row reads with no port fields, as the binary API reports it,
and a port keeps the service name the router prints with it, as the API does (`5678 (discovery)`, `123 (ntp)`;
`6667` and `8728` have none, 7.25.3), which `ToolTorch` reads as a `TikServicePort`. `CliMonitorVerbs.Kind.FreezeFrame` routes torch to this dedicated builder/parser pair instead
of the `once`/`as-value` path every other monitor uses.

### Print modifiers

| Modifier | Purpose |
|---|---|
| `as-value` | machine `key=value;…` output — only materialises inside `:put [ … ]` |
| `without-paging` | disables paging (`-- [Q quit...]`) — injected automatically on every `print` on a PTY transport |
| `detail` | full field set (see above); human-readable form shows the comment as a `;;;`-prefixed line, which is not the `as-value` form and is not used for parsing |
| `terse` | a more machine-friendly line-based alternative to `as-value` |
| `count-only` | record count only |
| `where <cond>` | filter, equivalent to the API's `?name=value` — see quoting rules in §2 |

### Comments

The comment field parses like any other field in `as-value` output (`comment=<text>`); the `;;;`-prefixed
form only appears in human-readable `print detail` and is never used for parsing.

---

### `detail` on a generic print

A plain print is the summary columns. The API prints every field, so a table read asks for `detail`, whoever built the
command. What a menu with no such word answers depends on the version:

| Menu | 7.x | 6.49.21 |
|---|---|---|
| a singleton (`/system/identity`, `/ip/dns`, `/snmp`) | `bad parameter detail (line 1 column N)` | `expected end of command (line 1 column N)` |
| `/routing/bgp/advertisements` | | `input does not match any value of peer` |

Those are the only refusals in a sweep of the 171 entity menus on 6.49.21: 108 answered; 44 said `expected end of command`, the singletons and
the paths that name a command; 18 are menus that router does not have (`bad command name`), and one is the BGP row above.
So the wording is not relied on: a parse refusal is tried again without the word, and only that form's success says
it was the word. A bad filter fails both forms and reaches the caller. Remembered per menu and build. On `/interface`,
`detail` takes the answer from 414 to 693 characters on 7.25, 311 to 639 on 7.21.5 and 169 to 331 on 6.49.21.

`/user/ssh-keys` prints its `key` only with `detail`; `show-sensitive` is refused there.

## 2. Quoting and escaping — `where` clauses and `name=value` arguments

### A filter on a field the menu does not have can match every row

The API and REST answer a query on a field the menu does not have with no rows. The CLI evaluates a `where` clause as a
script expression, and an unknown name is not an error there (measured 2026-09-28, `print count-only`):

| `/ip route … where …` | 7.24.4 | 6.49.13 |
|---|---|---|
| `t4n-x=1`, `t4n-y-z=1` | 0 | 0 |
| `routing-mark=main` (7.x) / `routing-table=main` (6.x) — the other version's name, an unquoted word | **all** | **all** |
| `routing-mark="main"` — the same, quoted | 0 | — |
| `t4n-no=1`, `abc-no=1`, `t4n-yes=1` — a `no`/`yes` segment in the name | **all** | — |
| `("t4n-no-such-field"=1)` | 0 | — |

Parentheses change nothing (`where (routing-mark=main)` is still all rows). The pattern fits an unknown name and an
unquoted unknown word each evaluating to nothing, with `nothing = nothing` true for every row, and `no`/`yes` read as
the boolean words — a reading, not something RouterOS documents. It is a real divergence from the API: a filtered
load on a renamed field's other name returned the whole table over the five CLI transports. A known field without a
value matches nothing either way (`routing-mark=main` on 6.49.13, where main-table routes carry no mark: 0).

The library refuses such a filter before it is sent (`TikFilterValidation`, every transport): the field list is the
router's `get value-name=` completion. Where it cannot ask — a menu without `get` — the filter goes out as written.

### `where` values with special characters must be quoted

`where address=192.168.1.1/24` (unquoted) **matches nothing** — in a `where` expression context, `/`
and `:` are interpreted as operators. It must be `where address="192.168.1.1/24"`. The safe unquoted
character set is `[A-Za-z0-9._-]` (`CliCommandBuilder.QuoteForWhere`); anything outside it is
double-quoted. `*N` (an `.id`) works unquoted inside a `find` — `where .id=*1` — and also works quoted, so the builder
quotes it like anything else.

### A dotted value is quoted too — the operand is parsed by the FIELD's type

Before 7.20 a bare operand is parsed according to the type of the field it is compared with, and an
address:port field then refuses a bare IPv4: on 7.19.6 `/ip firewall connection print as-value where
src-address=192.168.3.103` answers `expected value of port (line 1 column 77)`, while
`src-address="192.168.3.103"` is accepted. 7.24.4 accepts both. Quoted and bare match the *same* rows on
both versions — measured on `/ip arp address`, `/ip route gateway`, `/ip address network`,
`/ip firewall connection src-address` and, as a number, `/interface mtu="1500"` — so `QuoteForWhere`
quotes any value containing a `.` although every character of it is in the safe set. Quoting is not
free everywhere: a **boolean** compared as a string silently matches nothing (below), and a bool never
contains a dot.

### A boolean in `where`/`find` is `yes` or `no`, never `true`

In an expression a boolean field accepts only `yes`/`no` (7.24, `/ip/firewall/filter`, `/interface`):
`where dynamic=true` and `where disabled=false` are refused with `expected yes or no (line 1 column N)`,
`where dynamic="true"` is accepted and **silently matches nothing**, and `where dynamic=yes` /
`where dynamic` / `find (dynamic=yes)` work. A string field is unaffected (`where comment=true` is a plain
string comparison). The binary API takes `?disabled=true` and the mapper writes a `bool` as `true`, so
`BuildWhereClause` spells a bare `true`/`false` as `yes`/`no` in an equality or negation. The builder does
not know the field's type, so a string field compared with the literal text `true` is compared with `yes` —
the one case the translation gets wrong.

### An `.id` filter on a name finds the named row from 7.25 on

An item id is `*` and hex digits. The binary API compares `.id` with the value as given, so `?.id=ether1` answers no
row. The CLI does the same before 7.25 and resolves a name there from 7.25 on (telnet, `/interface`):

| `:put [:len [/interface find where …]]` | 7.25 | 7.21.5 | 6.49.13 |
|---|---|---|---|
| `.id=ether1`, `.id="ether1"` | **1** | 0 | 0 |
| `.id=*FFFF`, `.id="nonexistent"` | 0 | 0 | 0 |
| `false` | 0 | 0 | 0 |
| `!(false)` | all | all | all |
| `(false \|\| name="ether1")` | 1 | 1 | 1 |

`/ip address find where .id=ether1` is refused with `expected item id` on 7.25 and 7.21.5. `BuildWhereClause` sends an
`.id` filter only for an id-shaped value; any other value is rendered as the literal `false`, which answers what the
API answers on every version and composes with the query stack like any other predicate.

### A `name=value` argument is parsed by the PARAMETER's type, so it needs the same quoting

An unquoted value is not read as text: RouterOS parses it according to the type of the parameter it is
being given to. `address=10.0.0.0/24` is fine because that parameter is an IP prefix — and the same
characters are a syntax error on a **script-typed** parameter, where the router parses the value as
code. `/system/script`'s `source` is the one that shows it:

```
/system script add name=x source=:nothing     → syntax error (line 1 column 47)
/system script add name=x source=":nothing"   → accepted, stored as :nothing
```

Measured on 7.24 against `source`, every one of `` : [ ] ( ) { } ' ? ! ~ < > | & , * / + = `` breaks an
unquoted value, leading **or** mid-value. `[`, `(` and `{` do not report an error on their own line —
they open a construct that swallows the *next* command, which then fails at "line 2".

So the safe unquoted set for `name=value` is the same `[A-Za-z0-9._-]` as for `where`, and
`CliCommandBuilder.IsSafeUnquoted` is shared by both. Quoting costs nothing: an IP prefix, an interface
reference, a bool, an enum and `numbers=` with a `*`-id were each verified to round-trip unchanged when
quoted. The rule has to be an allow-list rather than a list of dangerous characters, because the builder
does not know the parameter's type — and a type nobody has looked at yet must not be able to produce a
value that is silently mis-sent.

### Inside double quotes, `$` and `\` are live — an unescaped value is silently rewritten

RouterOS has no single-quote string form at all (`:put 'a$b'` → `syntax error` at the `'`), so double
quotes are the only quoting mechanism — and inside them, **variable substitution** (`$name`) and
**backslash escapes** both apply. Measured on 7.23.2, writing to `/system script`:

| Sent | Router stores | Note |
|---|---|---|
| `source="x\$y z"` | `x$y z` | `\$` = literal `$` |
| `source="x$y z"` | `x z` | **silent substitution** — `$y` undefined → empty |
| `source="x\\y z"` | `x\y z` | `\\` = literal `\` |
| `source="x\"b"` | `x"b` | |
| `source="C:\temp\new w"` | `C:<TAB>emp<LF>ew w` | **silent** — `\t`, `\n` are known escapes |
| `source="x\y z"` | `syntax error` | unknown escape |
| `source=x$y` | `syntax error` | `$` outside quotes is never legal |
| `source=x\y` | `syntax error` | neither is `\` outside quotes |

Full escape set (MikroTik docs, verified for `\$ \\ \" \t \n \_ \41`): `\"` `\\` `\n` `\r` `\t` `\$`
`\_` `\a` `\b` `\f` `\v` `\<hex>`.

`CliCommandBuilder.QuoteIfNeeded`/`QuoteForWhere` therefore quote any value that is not entirely
`[A-Za-z0-9._-]` — which covers `$`, `\`, whitespace, `;`, `#` and `"` along with everything above — and
escape inside the quotes, the backslash first (or the later escapes would be doubled): `\` → `\\`, `"` → `\"`,
`$` → `\$`, CR → `\r`, LF → `\n`, and every other control character as its hex escape (next section). A line
break typed into an open quote is kept by RouterOS 7 but dropped by RouterOS 6, while `\r`/`\n` store it on both;
a value that really holds a backslash and an `n` cannot be mistaken for one, since its backslash is doubled
first. CR/LF are in the trigger set for the opposite reason too: **unquoted**, they would terminate the command
line and the remainder would be executed as a separate command.

A value read back that was written unescaped is corrupted **at the router**, not in transit — the add
succeeds, the `.id` comes back, nothing complains, and every other transport agrees on the same wrong
stored value.

### The line is typed: a control byte edits it, even inside quotes

A CLI transport does not send a command, it **types** it into the console's line editor, and the editor acts on
keys whether or not they stand inside a quoted string. Measured over Telnet on 7.25.1 and 6.49.21, a `where`
value in a read:

| Value typed | What the router did |
|---|---|
| `x<03>:put T4NINJ` (Ctrl-C) | `expected end of command (line 1 column 12)`: the line typed so far was dropped, and `:put T4NINJ"]…` was parsed as a new command. A tail written to fit the rest of the line runs as the connection's user |
| `x<C2 9B>:put T4NINJ` (U+009B) | echoed as `xut T4NINJ`: the byte 0x9B is a CSI, and it ate `:p` |
| `xě:put T4NINJ` | the same: UTF-8 `ě` is `C4 9B`. Every character whose UTF-8 form holds a byte 0x80–0x9F is a C1 control to the editor (`Û` = `C3 9B` among them) |
| `a<TAB>b` | stored as `a  b`, two spaces |

The hex escape `\XX` stores the byte itself. Written over Telnet, read back over the API, on both versions:
`\03 \1B \7F \01 \1F \00` are exactly those bytes, `\C4\9B` is `ě` in UTF-8, and `:len "a\FFb"` is 3. **Only
uppercase digits parse**: `:put [:len "a\1bb"]` prints nothing. `\09`, like `\t`, stores a TAB on 6.49.21 and four
spaces on 7.25.1, so a TAB cannot be written faithfully to 7.x over the CLI at all.

So inside a quoted string only printable ASCII is typed. `CliCommandBuilder` writes every C0 control (TAB
included) and DEL as `\XX`: they are the same byte in every encoding a terminal uses. `CliConsole` then types
every line through `CliTerminalLine.ForTerminal`, which writes each remaining character outside printable ASCII
inside quotes as the `\XX` of its bytes in the connection's `Encoding` — a raw command's quoted strings included,
since the router reads the same string either way. Outside quotes a line is typed as written. On Telnet, a data
byte 0xFF (IAC) is doubled as well; UTF-8 never produces it, a single-byte encoding does.

The same values are inert on the API, REST and WinBox native, which send a value as data.

### On a read, a 0x9B is text: RouterOS never writes an 8-bit CSI

The byte 0x9B is a CSI to the line editor on the way **in** only. On the way **out** the router writes a stored
value's bytes unchanged and its own sequences as 7-bit `ESC [` only. Measured over Telnet on 7.25.1 and 6.49.21 by
a client independent of tik4net, which answers the UTF-8 test (`ESC[H ě H ESC[6n`) as UTF-8 (column 3) or
as an 8-bit terminal (column 4). In both cases a `/system/script` source `a U+009B b ě c Û d` reads back as
`61 C2 9B 62 C4 9B 63 C3 9B 64`, through `:put`, `print detail` and `print detail as-value`. A stored lone 0x9B
(`:put "\9Bz"`) arrives as `9B 7A`. The editor's colour repaint and cursor moves are `ESC [` in both modes.

So after decoding, a U+009B is a character of the value: the UTF-8 `C2 9B` under the default encoding, or the
second half of `ě` under Latin-1. `VtStripper`, `Vt100State` and the completion replay all leave it as text. Read
as an 8-bit CSI, `U+009B b` was a sequence ending in `b`: both characters vanished from the value, and the next
letter after any U+009B was always at risk.

---

## 3. An empty value is not an empty token

### `name=` mid-line is a syntax error

```
/system note set note= show-at-login=yes
  → expected end of command (line 1 column 37)     ← column 37 = start of `show-at-login`
/system script add name=X source=":put 1" comment=
  → *1                                              ← passes at END of line
```

A bare `name=` doesn't pass an empty string — the parser consumes nothing for it and stumbles on the
next token; it only survives when it happens to be the last thing on the line. `QuoteIfNeeded`/
`QuoteForWhere` therefore always render an empty value as the two-character literal `name=""`, which
works in both positions.

### `where name` and `where name=""` are opposite queries

Two `/system/script` entries, one with the comment `hello`, the other without:

```
:put [/system script print as-value where comment]      → the row WITH a comment
:put [/system script print as-value where comment=""]   → nothing
API  ?comment=                                          → nothing
```

`where <field>` (bare name, no `=`) tests "is set" (truthiness); the API's `?field=` means "equals
empty". `CliCommandBuilder` distinguishes these by whether the parameter's value is `null` (→ bare
`name`) or an empty string (→ `name=""`).

### `where name<value` finds the rows without the field

The console puts a missing value below every other one, whatever the field's type; the API leaves the row out of both
`?<` and `?>`. 7.25.3 and 6.49.21, on tables where no row has the field:

```
:put [:len [/interface find (l2mtu<9999)]]                → every interface
:put [:len [/interface find (l2mtu>1)]]                   → 0
:put [:len [/interface find (l2mtu~"." && l2mtu<9999)]]   → 0, as the API's ?<l2mtu=9999
```

The same for a date, an address, a duration and a text. `CliCommandBuilder` therefore asks for `name~"."` as well.

### The console orders numbers and durations, and no text

`where name<value` and `where name>value` against the API's `?<name=value` and `?>name=value` (2026-12-31), by the
`:typeof` of the field:

| Field | 7.25.3, 7.21.5 | 6.49.21 |
|---|---|---|
| `num` (`mtu`, `tx-byte`, `port`) with a number | as the API | as the API |
| `time` (a connection's `timeout`) with a duration or a number | as the API | as the API |
| `str` (`name`, `type`, `mac-address`, `/log message`), value bare | no row; every row when the value is a number | no row |
| `str`, value quoted, or `[:tostr $name]` | **every row, for `<` and `>` alike** | no row |
| `/ip address address` with an address | every row, for `<` and `>` alike | no row |

`message>a-b-` bare is refused with "missing value for where". So quoting repairs nothing, and the library decides:
`CliCommandBuilder.BuildWhereClause` asks the console for every row that may match, and `CliComparisonFilter` keeps the
rows the API would return, by the order in the next section.

```
?>mtu=1400    → where (mtu~"." && ([:typeof $"mtu"]!="num" || mtu>1400))
?>name=eth    → where name~"."
?<name=eth #! → where !(false)
```

A comparison of text thus reads every row that has the field, and one of a number only the rows it selects. Text compared
on a field the console knows but does not print is refused: neither side could decide it.

### How the router orders the values of a query

`?<` and `?>` compare by the field's type (API, 7.25.3). `TikWireOrder` follows this order where a query is evaluated in the
library:

| Values | Order |
|---|---|
| durations | by length, a bare number being seconds; a word (`none`) is above every length |
| prefixes | by address, then by prefix length: `0.0.0.0/0` < `30.0.0.0/8` < `192.168.4.0/16` < `192.168.4.0/24`. 6.49.21 answers `?>dst-address=30.0.0.0/8` on `/ip/route` with no row, `192.168.4.0/24` included |
| dates | by time, when the value is spelled as 7.x prints it (`2026-10-01`, `2026-10-01 05:00:00`); the 6.x spelling matches nothing over the API and REST. 6.49.21 compares a date as text, in either spelling |

The API and REST ignore a query on a singleton (`/system/resource/print`) and on a command (`/ping`,
`/interface/monitor-traffic`) and answer every row; the console refuses it (`bad parameter where`).

---

## 4. Login sequence: prompts, the change-password nag, and refusal detection

`RouterOsCliLogin` (`tik4net/Cli/RouterOsCliLogin.cs`) owns the RouterOS-specific login/prompt state
machine for every PTY transport; each transport supplies only the raw byte I/O.

### Prompt and login sequence

- `Login:` prompt — matched case-insensitively on the substring `ogin:` (`IsLoginPrompt`) — send the
  user name, with `+c` appended (`RouterOsCliLogin.TerminalLoginFlags`) on transports that perform the
  interactive exchange. To a name that already carries options the flag joins that group
  (`RouterOsCliLogin.WithTerminalLoginFlags`: `admin+t` → `admin+tc`), on Telnet, SSH and the WinBox CLI as on
  MAC-Telnet: RouterOS reads one `+` group, and `admin+t+c` logs in with the console in colour (measured on 7.25,
  7.21.5 and 6.49.21 with `MacTelnetLoginOptionsProbe`). On 7.25.0 the SSH console ignores the name's options and is in
  colour whatever it carries, and the name is accepted first time, so no retry hides it; 7.25.1 honours them again
  (its changelog: "custom SSH client login parameters being ignored"). The terminal type changes nothing:
  `vt100`, `dumb`, `xterm`, `xterm-256color`, `linux`, `ansi` and none draw the same bytes, on 7.25.0 and on 7.21.5,
  where `+c` does remove the colour. SGR is stripped before parsing, so only `CliCompletionKind` differs: it is known there.
  `+c` disables ANSI colour; **terminal width is deliberately not pinned** to a
  fixed value such as `80` — the transport instead answers RouterOS's VT100 cursor-probe negotiation
  (§6) advertising a wide terminal, because a narrow one makes RouterOS wrap long `:put` as-value
  records and insert `\r\n` into the data.
- `Password:` prompt — matched on the substring `assword:` (`IsPasswordPrompt`) — send the password.
- Shell prompt — `[user@identity] > ` (identity is arbitrary) — detected as
  `TrimEnd().EndsWith("] >")`(`RouterOsCliLogin.EndsWithPromptSuffix`), i.e. the suffix only, not the
  whole prompt. Safe Mode replaces the `>` with a `<SAFE>` token; both `] <SAFE>` and the older
  `] <SAFE> >` form are matched.
- Change-password nag — a router with a default/empty password shows `new password>` (and
  `repeat new password>`), detected by the substring `password>` (`IsChangePasswordNag`, deliberately
  **not** matched by `IsPasswordPrompt`, which requires a trailing colon). Answered with **Ctrl-C
  (0x03)**, up to three rounds, then a loud failure. RouterOS repaints the nag, so a single read can
  carry `new password>` twice. No VT100 reply is sent while the nag is the line under the cursor
  (`CliPasswordPromptGuard`, on all five console transports and every read, command reads included: a caller's
  `/password` draws the same prompt mid-session): a probe answer is keystrokes and would become password input. The VT100 exchange finishes before RouterOS draws the nag on every
  terminal and version measured, so the guard withholds nothing in a normal login.

### A refusal is detected positionally, not by wording

RouterOS answers a wrong password (7.23.2) with:

```
\r\nLogin failed, incorrect username or password\r\n\r\nLogin:
```

A phrase list alone cannot be trusted across RouterOS versions and languages — an unmatched phrase does
not throw, it silently waits out the full receive deadline. The authoritative signal is **positional**:
after a refusal, RouterOS *restarts the login dialogue*, so a fresh `Login:` prompt arriving **after
credentials have already been sent** means rejected, in any wording, on any version.
`RouterOsCliLogin.ResolveToPromptAsync` takes `loginPromptMeansFailure`, set only by the interactive
login path (`LoginAsync`) — a transport that authenticates below the terminal (SSH, WinBox `mepty`)
never sends credentials over the terminal itself, so a `Login:` string reaching it there is not evidence
of a refusal. `IsLoginFailure`'s phrase list (`"login failed"`, `"incorrect username"`,
`"login failure"`, `"incorrect login"`, `"invalid user name"`, `"bad password"`, `"access denied"`) is
kept as a fast path and a better exception message, and only **before** the password is sent; it is not
load-bearing — with the list emptied the transcript tests still pass on the positional signal alone. After
the password it would be wrong: the screen is then the banner, and RouterOS 6 prints the account's unseen
critical log lines under it — `login failure for user admin … via api` on a login that succeeded
([findings-routeros-6.md](findings-routeros-6.md) §6).

### What each assumption costs when it is wrong

There is no error channel on a terminal: every login decision below is a guess about wording and
layout that differ by RouterOS version and by router state, and a wrong guess does not fail loudly —
it runs to the receive deadline and returns something plausible, late.

| Assumption | Where | Cost if wrong |
|---|---|---|
| Login prompt contains `ogin:` | `IsLoginPrompt` | Credentials typed into a screen that isn't asking for them |
| Password prompt contains `assword:` | `IsPasswordPrompt` | Same |
| Nag contains `password>` | `IsChangePasswordNag` | Ctrl-C never sent → login stalls to the deadline; worse, bytes meant for the shell can land in the new-password field |
| Prompt ends `] >` / `] <SAFE>` | `EndsWithPromptSuffix` | Every command runs to the full receive deadline, though results are still correct |
| Refusal wording | `IsLoginFailure` | Before the password only; after it the positional signal decides, since the banner can quote a failed login from the log |
| `+c` login flag accepted | `TerminalLoginFlags` | SSH falls back to the bare user name on `SshAuthenticationException`; Telnet has no such fallback |

### Prompt redraw and settling

RouterOS repaints the prompt (`\r\r\r\r] > `) even **before** a command's own output, so a naive
"ends with the prompt" check can match prematurely. A read is only complete once the prompt is present
**and** the stream has been silent for a settle window afterwards (`SettleMs` — 120 ms on Telnet, 150 ms
on MAC-Telnet and the WinBox terminal); any further output resets the window. See §7 for the additional
requirement that the settled prompt also follow this command's own echo. The rule is the same on all four terminal
clients (`CliPromptSettle`), and it holds because RouterOS writes nothing after a command's completion prompt,
`/system script run` included: it holds the prompt back until the script ends (measured on 6.49.13 and 7.24.5, over
Telnet and the WinBox terminal).

For a typed command the prompt must also **start a line of its own** (`CliPromptText.EndsWithCompletionPrompt`):
only carriage returns between the output's last line break and the prompt. RouterOS 6 echoes typed input by
repainting the whole line after every character — `c\r[admin@X] > <line so far>` — so the echo is full of
prompts, each followed on the same line by typed text (~40 KB of echo for a 150-character command over the
WinBox terminal on 6.49.13, where 7.24.4 repaints once). A read that stopped on one of them returned before the
output: over the WinBox terminal it also stopped pulling, and mepty does not push the rest unasked, so on 6.49.13
about a quarter of all entity reads came back without their `#n=` count. A control key is not ended by a line
break, so a read with no command keeps the plain prompt test.

---

## 5. SSH is a PTY shell, not exec

SSH is **not** "exec without PTY". Over the exec channel RouterOS doesn't produce `as-value` output any
better than Telnet does, so the SSH transport (`tik4net.ssh/`) opens an interactive
`ShellStream` PTY and drives the same shared `RouterOsCliLogin`/`Vt100State`/`CliOutputCleaner` stack as
every other CLI transport — SSH only adds the transport layer (~280 LOC), split into a separate package
(`tik4net.ssh`) to isolate the `Renci.SshNet` dependency.

- **Auth has no `Login:`/`Password:` prompts.** `SshClient.Connect()` performs authentication;
  `SshShellClient.SettleAfterConnectAsync` then calls `RouterOsCliLogin.ResolveToPromptAsync` directly
  (skipping the credential exchange) to dismiss the nag and settle to a usable prompt. The `+c`
  terminal-flag suffix is tried on the login name first; a `SshAuthenticationException` triggers one
  retry with the plain user name.
- **Raw PTY terminal modes.** `CreateShellStream` sets
  `ECHO/ICANON/ISIG/IEXTEN/IXON/IXOFF/ICRNL/INLCR/OPOST = 0` — RouterOS runs its own line editor and
  expects raw keystrokes; without this, control keys sent for Safe Mode would be eaten by the SSH
  server's own line discipline before reaching RouterOS.
- **Ctrl+D is SSH EOF and closes the channel.** The Safe Mode discard key **Ctrl+D (0x04)** is the SSH
  EOF convention; RouterOS's SSH server closes the channel on it regardless of the raw terminal modes
  (Telnet has no such convention — a bare byte there just reaches the console). Safe Mode unroll
  therefore goes through the scriptable `/safe-mode/unroll` (RouterOS 7.18+), a normal command that
  keeps the channel alive; on an older router the connection is closed, and `/quit`'s question is answered
  with `y`, which unrolls. Take/Release (Ctrl+X) work fine in place over SSH.
- **`ShellStream.DataAvailable` polling**, same pattern as `NetworkStream` on Telnet (see §7) — a
  blocking read on .NET Framework respects neither `ReadTimeout` nor `CancellationToken` once pending
  with no data, so both transports poll instead.

### SSH accepts a wrong password for a password-less account — and that is the router, not a bug here

`admin` with an **empty** password authenticates over SSH with method `none`:

```
ssh -o PreferredAuthentications=none admin@<host> "/system/identity/print"   →   name: CHR
```

The server grants a full session without ever checking a password, so a wrong password is accepted too
— measured per account (7.23.2), each row below ran `/system/identity/print` **and** `/user/print` and
got real data back:

| account | password given | result |
|---|---|---|
| password-less | correct (empty) | OPENED |
| password-less | **wrong** | **OPENED** |
| password-protected | correct | OPENED |
| password-protected | **wrong** | **REFUSED — `Permission denied (password)`** |

Telnet and WinBox-CLI, which have no `none` method, reject the same credentials. So SSH *is* an access
control for an account that has a password; an account without one has no check at all, and this is
RouterOS policy — not something a client can detect or refuse. `LoginFailureTest` reports Inconclusive
for SSH while `App.config` points at a password-less account, rather than pretending to cover it; point
it at a password-protected account to exercise SSH refusal.

---

## 6. VT100 cursor-probe negotiation is mandatory

Without responses to RouterOS's cursor probe (`ESC[6n` → cursor report `ESC[row;colR`), the router
treats the terminal as 1×1 and renders no command output — typically just `…\r\n\r\r\r\r] > ` with
nothing else. `Vt100State` tracks cursor position and answers every probe.

`ESC Z` (DECID) is answered with `ESC[?1;0c`; the Primary Device Attributes query `CSI c` (`ESC[c`), which asks the
same thing, stays unanswered on purpose, because answering it changes the router's idle logout: 6.49.13 then logs an
idle Safe Mode Telnet console out about 12 s after the take, and 7.24.5 no longer logs an idle MAC-Telnet console out
at ~30 s. Unanswered, 6.49's `ESC[c` (about every 0.77 s on a Safe Mode MAC console) keeps that console from idling.

### The advertised width must be a column the probe can reach

RouterOS does not just measure the width, it asks whether the terminal wraps at it. The probe, captured
on 7.24, is `ESC[H ESC[9999C ESC[6n` — home, drive the cursor as far right as it goes, report — followed
by a space and `ESC[6n` again:

| reply to the second `ESC[6n` | what RouterOS concludes | what it does to the output |
|---|---|---|
| row+1, column 1 | the terminal wraps on its own | leaves the byte stream alone |
| the next column | the terminal never wraps | wraps the output itself, inserting `\r\n` into the data |

So `Vt100State.Width` must be **reachable** by a cursor-forward of 9999 from column 1 — at most 10 000.
Above that the column never saturates, the wrap is never demonstrated, and RouterOS hard-wraps at
10 000 characters, in the middle of whatever token is there. The as-value parser then reads the fragment
after the break as a multi-value continuation of the previous field (§1) and reports a type error naming
a field the router never sent.

The *value* barely matters, only its reachability: the integration suite's own probe clients advertise
80×25 and have never seen a wrapped record either. Every PTY transport takes the width from one place,
`Vt100State.ForRouterOs()`, currently 4096×25.
Measured against 681 queue trees (a 174 KB `print detail` plus a 142 KB `print stats`): at 4096 the
replies are `ESC[1;4096R`, `ESC[2;1R`, `ESC[2;2R` and neither response carries a single wrap; at 65535
they are `ESC[1;10000R`, `ESC[1;10001R`, `ESC[1;10002R` and a `\r\n` lands every 10 002 characters.

For the MAC-Telnet framing of the same negotiation (and the ACK-offset requirement it
depends on) see [findings-mactelnet.md](findings-mactelnet.md) §2.

---

## 7. Reading a response: settle, redraw, and echo alignment

Every PTY read here terminates the same way: wait until the accumulated, ANSI-stripped text ends at a
shell prompt that has then stayed silent for the settle window (§4). That test only asks whether **a**
command has finished — never whether **this** one has, because a response can arrive after the read
that asked for it has already returned:

- the read returns as soon as a settled prompt is seen;
- the next command's pre-send drain is gated on `DataAvailable` at one instant;
- so a tail that arrives after both is still sitting in the socket when the next command is sent.

That tail then lands ahead of the next command's own echo, and two independent layers can be fooled by
it: the read loop sees a settled prompt and returns before the router has said a word about the command
it was asked to run, and `CliOutputCleaner.CleanOutput`'s head-trim loop sees leftover output that is not
blank, not a prompt and not a fragment of the sent command, and treats it as the first genuine data line.
Neither failure is detectable from the result alone — a read gets the wrong row, a silent-on-success
write gets non-empty "output" that the positional error rule (§10) reads as a rejection, and an `add`
can hand back an `.id` that was never created here, which only fails one call later, in the read-back,
with `no such item`.

**A counted read ends on its own last line, not on silence** (`CliPromptText.JudgePrompt`). Every counted read
writes its count last (`#n=<len>/<kind>`, a window `#w=<len>`), so that line followed by the prompt is the end of
the answer and the settle window is not waited out — it was 130 of the 221 ms an average command took (SSH wire trace,
1874 commands of a full leg under four-leg load, 2026-10-01). With it, a full leg runs 18–28 % faster on Telnet, SSH,
MAC-Telnet and WinBox CLI MAC, and 5 % on WinBox CLI, whose pull cadence dominates. A prompt also never ends a counted
read before anything of its own has come: RouterOS repaints the prompt after every console log line it writes into the
session (§11). It holds such a line while a command runs (*An answer starts on a line of its own*, below), so the rule
is a guard: a prompt with nothing behind the echo is no proof of the end. A refused counted read has its error
text and settles as before. **A write ends on a marker of its own** on RouterOS 7: a one-line `add`, `set`, `remove`,
`enable`, `disable`, `move`, `unset` or `comment` the library built is sent as `<command>; :put ("#e" . "=<nonce>")`,
and its read is over at the line `#e=<nonce>` — computed, so the echo never carries it; the nonce ties it to this
command; it is taken off the output before anything reads it. A refused write stops the line before the marker and
settles as before. Not on RouterOS 6, whose per-character repaint makes 30 more characters of echo cost more than the
settle saves; not on a raw command; not on any other verb (one may ask a question, `reboot`). Every other command
settles as before. Console log lines after the count line are skipped,
here and by `CleanOutput`'s trailing-prompt loop — left in, the prompts above such a line stayed after the count and
the count read as missing.

**A deprecation notice comes at the idle prompt, after the command that caused it** (7.25.3, Telnet and SSH). A line that
used a deprecated word (`/ip ipsec profile set … ppk=psk`) is answered at once; about 0.7 s later RouterOS writes
`Deprecation warning:`, the words indented by two spaces and `Preceding keywords will be removed in future versions,
please update your syntax`, and repaints the prompt. While another command runs it is held back until that command's
prompt, or not written at all, so it never splits an answer but can follow the next command's. It carries no time stamp
and is not a log line. `CliOutputCleaner.DeprecationNoticeStart` takes it off only behind a prompt line; the same text
without a prompt in front of it is data.

**The fix: the command's own echo is the anchor.** RouterOS echoes the command before it answers it, so
the response carries its own identity.

- A settled prompt only terminates a read **once this command's echo is visible on screen**
  (`CliOutputCleaner.ContainsEcho`).
- Content in front of the echo that is genuinely foreign — not blank, not a repainted prompt, not an
  asynchronous router log line (§11), not a partial echo — is dropped by `SkipForeignResidue`, and
  logged to the wire trace on channel `cli.align`.

Matching is on whitespace-squashed, lower-cased text (the line editor repaints the echo, it does not
replay the bytes) and only on a leading 40-character slice (the tail of a long `add` may be wrapped or
repainted separately). The **first** match wins: a stored record that happens to quote the command back
(a script `source`, say) can only appear after the echo that introduced it, so a false match later in
the output is harmless.

Prompt-line detection is anchored on the leading `[` of `[user@identity]`, not on a bare
`EndsWith("] >")`/`Contains("] >")` test — a *data* line can legitimately end that way too (a stored
script source such as `source=:put [$x] >`), and an anchor-free test would delete it as if it were the
prompt (`CliPromptText.IsPromptLine`/`IsPromptPrefixed`).

A PTY transport can echo a command **more than once** — a character-echo on its own line, then a
line-editor repaint as `<prompt> <command>` — and a multi-line command (e.g. a script `source`
containing `\n`) is echoed across several lines; `CleanOutput` strips every leading echo/blank line, not
just the first, using the same foreign-content test. The trailing prompt is stripped the same way in
reverse — RouterOS can repaint it more than once with blank lines between, so all trailing prompt lines
are removed, not just the last.

A repaint can also happen **in place**: the line editor moves the cursor back over the typed command and
writes it again in syntax colours. Over the WinBox terminal on 7.24.5, `/interface prnt` arrives as
`/interface prnt ESC[15D ESC[36m/interface ESC[m ESC[31mprnt ESC[m CR LF` before the error line (the
`/ip address prnt` repaint on the same session uses `CR` + prompt instead). `VtStripper.StripAnsi` therefore
applies cursor-back (`ESC[nD`) and erase-to-end-of-line (`ESC[K`) within the current line rather than
dropping them: dropping the move runs the two copies together as `/interface prnt/interface prnt`, which no
echo test matches and which would become the error message.

### An answer starts on a line of its own

RouterOS never writes answer text onto a prompt line. The echo of the entered command ends in `CR LF`
(`ESC[K CR LF` on 6.x, after its per-character repaint), and the answer begins with a `CR` of its own, so the
split on `\r`/`\n` in `CleanOutput` always puts the first answer line apart from every prompt. A repaint
carries only line-editor text: the prompt and what is typed, or a Tab completion written in place.

Measured over raw Telnet (logged in as `admin+c`, cursor probes answered from a tracked cursor at widths 4096
and 80) on 7.x (CHR) and 6.49.21 (CHR2), with every prompt-prefixed line of the ANSI-stripped capture compared
with what was typed. None carried anything else.

| Shape | Bytes after the echo, 7.x |
|---|---|
| `:put [/system identity get name]` | `…name]\r\n` · `\rCHR\r\n\r\r\r\e[9999B[admin@CHR] > ` |
| `:put ""` (empty answer) | `\r\r\n\r\r\r\e[9999B[admin@CHR] > ` |
| `:put [/system identity print as-value]; :put "<count line>"` | `\rname=CHR\r\n<count line>\r\n\r\r\r\e[9999B…` |
| `:delay 8s; :put …` | the answer 8 s later as `\rCHR\r\n`, then the prompt in a chunk of its own |
| Tab, then the rest and Enter | `…get na\e[2D  \e[2Dname ` (in place) · `]\r\n` · `\rCHR\r\n…` |
| a double Tab | the candidates, `\r\n\r\e[9999B[admin@CHR] > <typed text>` · after Enter, `\rCHR\r\n2\r\n…` |
| a 4200-character command | width 4096: the echo wrapped as `<4076 chars>\r\n<124 chars>\r\n`; width 80: wrapped every 80; the answer `\r<4200 chars>\r\nCHR\r\n…` at both widths |

6.49.21 gives the same shapes after its per-character echo (`\r[admin@CHR2] > <typed so far>\e[K<next char>`,
about 9 MB of repaint for the 4200-character command): `…name]\e[K\r\n` · `\rCHR2\r\n\r\r\r\e[9999B[admin@CHR2] > `.

A console log line (§11) does not split an answer either. Provoked during `:delay 8s; :put …` by a failed API
login 0.5 s in, 7.x writes it after the closing prompt (`\r<log line>\e[K\r\n\r\e[9999B[admin@CHR] > `), and
6.49.21 writes it between the answer and the closing prompt (`\rCHR2\r\n` · `<log line>\e[K\r\n\r\r\r\e[9999B…`),
where the trailing-prompt loop skips it. Provoked while a command is typed but not yet entered, it repaints the
prompt with the typed text (`\r<log line>\e[K\r\n\r\e[9999B[admin@CHR] > :put [/system identity get name]`), the
prompt-prefixed echo the head-trim loop already skips.

Measured over full traced suite runs on all five CLI transports, the "no echo found" trace note fired
zero times: at the moment each read actually returned, its own echo was already present. Requiring it
therefore changes nothing on a healthy session, and only a response that never arrives at all reaches
the receive deadline, where the read throws `CliReadTimeout`. What it does **not** catch: two identical
commands issued back to back (the poll-and-diff `listen` emulation does this) — the previous response's
echo satisfies the gate just as well as the real one, so a splice there is invisible and can only show up
as a duplicated row.

**After a receive timeout the session is brought back in step, not closed** (`CliConnectionBase.TryResynchronizeAsync`).
The rest of the timed-out answer is still coming, so the next read would take it as its own. The fence:

1. **Ctrl-C** (0x03), then a settle read until the terminal is quiet for 1 s — it stops a running command, a pager
   or a prompt, and drains what the router still writes. Never Enter: it would run what sits on the input line,
   and at `new password>` submit one.
2. **`:put ("t4n-sync-" . "<guid>")`**, read to its prompt. The router prints the JOINED string; the echo only
   ever holds the pieces, so finding `t4n-sync-<guid>` in the answer proves the channel is at the fence's own
   prompt. Up to three fences; none back → the connection is closed as before.

Measured on 6.49.13 and 7.24.4 over Telnet, SSH, MAC-Telnet, WinBox CLI and WinBox CLI over MAC with
`:put t4n-early; :delay 5s; :put t4n-late` against a 1.5 s timeout: every transport stays open and the next two
reads return the router's identity (`CliResyncTest`). Not measured through a RoMON relay. A cancel after dispatch
is not resynchronized — `TikCancellationMode.AbandonAndClose` closes, as its name says — and neither is the end of
a RoMON relay, whose session is gone.

---

## 8. Add, scalar reads, and action commands

- **`add`**: `:put [/ip/address/add address=10.0.0.1/24 interface=ether1]` returns the new record's
  **`.id`** (e.g. `*3`), the CLI equivalent of the API's `=ret=*3`. Without the `:put [...]` wrapper,
  `add` returns nothing useful, not `*N`.
  **The id can fail to arrive when the add succeeded.** A reply that lands after the read has settled is
  lost, not delayed, while the row it names exists on the router — seen mainly on the WinBox terminal
  transports, whose per-command latency is highest. That is raised as `TikAddIdNotReadException`, carrying
  what the router did print: an empty id gives the caller nothing to clean up with, and a non-id line would
  travel into the record selector of the next `set` or `remove` and match nothing there.
- **Naming the rows a command runs on: `numbers=` on a row write, the positional argument on any other
  command, never `[find]`, because a `[find]` that matches nothing is not an error.** Measured on 7.24:
  `remove [find where .id=*7FFFFFFF]` prints nothing — indistinguishable from success — while
  `remove numbers=*7FFFFFFF` answers `no such item (4)`, as the API and REST do. `set`, `remove`, `enable`,
  `disable`, `move`, `unset` and `comment` all take `numbers=` (`CliVerbs.IsRowWrite`) and all report a missing
  row that way; the `.id` is accepted despite the parameter being named for the ordinal. No CLI command takes
  `.id=` itself (`expected end of command`), so `CliCommandBuilder.AppendRowSelector` translates it.
  - **The value reads as over the API** (7.25.3 and 6.49.21, Telnet): one element or a comma-separated list, each
    element a `*HEX` handle, a print position counted from 0 over the whole table, or a row name.
    `set numbers="*2,*3"`, `numbers="t4nprobe-a,*3"` and `numbers="1"` write exactly those rows; a plain `print
    where …` in the same session does not renumber the positions. Every element is resolved before any row
    changes: `numbers="*1,*7FFFFF"` changes nothing and answers `no such item (4)`.
  - **Anything but one `*HEX` handle is quoted.** Bare, a name is typed by the menu's grammar:
    `/ip firewall filter set numbers=nosuchname` is a `syntax error` on a menu with no `name` field, while
    `numbers="nosuchname"` answers `no such item` there and on every other menu. A quoted list works as a bare one.
  - **Any other command takes its rows as its first unnamed argument**, which is the command's own selector
    whichever of `number` (one row: `/system script run`) and `numbers` (several: `reset-counters`) it spells:
    `/system script run numbers=*B` answers `bad parameter numbers`, `run "t4nprobe-r1"` runs the script, and
    `/interface ethernet reset-counters "*7FFFFF"` answers `no such item (4)`. A list under a one-row command is
    refused as the API refuses it: `run "*1,*2"` is `invalid internal item number`, `run "name,*2"` is
    `no such item`. A missing script under `run` is `script not found` on 6.49.21 and a silent success on 7.25.3,
    over the API as over the CLI. `run` answers whatever the script prints, so those two refusals are raised
    only when they are the whole answer (`CliErrorParser.ThrowIfRowsRefused`).
- **Ordered menus: `add place-before=`, `move`, and rows the router made itself.** Measured on 7.24 over the
  API, REST and Telnet (WinBox native in `winbox-native-m2-protocol.md`):
  - `add place-before=*N` creates the row immediately before `*N` — one command instead of add (appended)
    plus move. Every `IsOrdered` menu offers it (completion, all 19). It is a generic console `add` argument
    documented since long before v7, and used on v6 firewall rules.
  - `move numbers=*a,*b destination=*x` keeps the order the ids are **listed** in, not table order; with no
    `destination` the rows go to the end. A row of another chain is a legal `destination` and `place-before`.
  - A `dynamic=true` row (the fasttrack "special dummy rule to show fasttrack counters") refuses `move`,
    `remove` and `set` — `failure: cannot move builtin` / `cannot remove builtin` / `cannot change builtin`
    — and `move X destination=<dynamic row>` is refused the same way. `add place-before=<dynamic row>` is
    accepted, which is inconsistent with `move`, so the list writers never anchor on a dynamic row.
  - The fasttrack dummy outlives the fasttrack rule that created it and cannot be removed; it stays until
    reboot.
- **`get` selects a row with `number=`, never with `.id=`.** Measured on 7.24: `get .id=*2
  value-name=name` answers "bad parameter .id" and so does `get [find .id=*2] name`, while
  `get number=*2 value-name=name` and the positional `get *2 name` both return the value — an `.id` is
  accepted as the `number=` argument despite the parameter being named for the ordinal. With no
  `value-name` the router prints the whole row as one `as-value` string, which is exactly what the binary
  API puts in `=ret=` for the same command. `as-value` must **not** be appended: `get` takes the value
  name positionally, so `:put [/system identity get as-value]` is read as a request for a field called
  "as-value" and refused with "input does not match any value of value-name".
- **`ExecuteScalar` nonetheless reads through `print`, not `get`.** That is a deliberate choice and not a
  consequence of the above: `value-name=.id` answers "input does not match any value of value-name", so
  `get` cannot return an `.id` at all, while `:put [/path print as-value where .id=*N]` works for every
  field. The `get` translation exists for callers who name the verb themselves.
- **A missing row and an empty field are the same answer.** `get number=*FFFFFF value-name=name` on an id no
  row has prints nothing over the CLI — bare, and as an empty line inside `:put [ … ]` (measured on 7.24.5 and
  6.49.13 over Telnet, and on 7.24.5 over the WinBox terminal) — and over the binary API both that and a real
  row with an empty comment reply `!done` with an empty `=ret=`, byte-for-byte identical. Neither can report
  "no such item" for a get without misreporting a genuinely empty field, and neither tries: a raw `get` on a
  missing id gives `ExecuteScalarOrDefault` → `null`. Only a selector the router cannot resolve at all is
  refused — `get number=nosuch` (a name on a menu with no such name) answers `no such item`.
- **Action commands with no per-row output** (`/system/script/run` and similar): the command runs, but
  RouterOS does not return the per-row `!re` output the binary API produces — it is fire-and-forget over
  a terminal. `CliConnectionBase` routes such verbs (`IsActionVerb`) to a non-query path and returns an
  empty result set; calling `ExecuteList()`/`ExecuteScalar()` on one over a CLI transport **throws
  `NotSupportedException`**, directing the caller to `ExecuteNonQuery()` instead
  (`ActionVerbOnReadPath`). `RunScript_Issue53_WillNotFail` (`tik4net.integrationtests/TikCommandTest.cs`)
  asserts exactly this split via `TestBase.IsNonApiTransport()` (true for every CLI transport and native
  WinBox M2 as well — both go through the structured-command model rather than the binary-API sentence
  protocol): `ExecuteList` must throw, `ExecuteNonQuery` must succeed, and the API/REST branch still
  checks the `!re` row count. A small number of verbs (`wol`) are the mirror case — read through a
  *read* method because the binary API returns an empty row for them, even though they act rather than
  query (`CliConnectionBase.IsEmptyRowAction`).

**`/console inspect` is read with its arguments.** `:put [/console inspect request=child path="ip,route,add" as-value]`
answers the rows (7.24.4: 14, one per argument plus the verb itself); the print path would drop `request=`/`path=`
and `:put [/console inspect as-value]` answers nothing at all — an empty result that looks like a real one. The rows
carry no `.id`, so as-value gives `name=add;node-type=cmd;type=self;name=blackhole;…`: a row ends where a field comes
round again (`CliOutputParser.ParseAsValue`). RouterOS 6.49.13 has no `inspect` (`bad command name inspect`); its
grammar is reachable only by Tab completion (§14).

**`/execute … as-string` is read as base64.** Its answer is the script's own output, which the generic read
(`:put [/execute …]`) would take apart: a line like `.id=*1;name=x` parses as a record, `failure: x` raises as an
error, and the terminal rewrites line ends. `:serialize to=json` is no way round it: it prints an output of `2` as the
number `2.000000` (7.25.3). `:put [:convert to=base64 [/execute script="…" as-string]]` is exact — measured on 7.25.3 and
7.21.5 with CR LF, a quote, a backslash and UTF-8 `é` — and the bytes decoded in the connection's encoding equal the
API's `=ret=`: lines joined by CR LF, none after the last, an empty output an empty line. A script's `:error` is output
too (`t4n-boom (:error; line 1)`), over the API and REST alike. RouterOS 6 has neither `as-string` nor `:convert`, and
any refusal of the line is text that is not base64, raised as the console's error
(`CliPrintDriver.RunExecuteAsStringAsync`). Without `as-string` the answer is the job id (`*15`), read as any other
verb's. An empty script is answered `*FFFFFFFF` over the API and the CLI alike; `ExecuteScript` refuses one before
sending it.

**`/system reboot` and `/system shutdown` ask before they act.** Typed at the console, each answers its echo with a
question and no prompt, and waits:

```
/system reboot\r\n\rReboot, yes? [y/N]: \r\n
/system shutdown\r\n\rShutdown, yes? [y/N]: \r\n
```

`n` answers `action cancelled` and the prompt returns; the router does not go down. The line break that ends the
command line does not answer the question: the console still waits for the key after it. Measured over Telnet on
6.49.21, 7.21.5 and 7.25.3 (2026-12-13), the same text byte for byte; the uptime read after it showed no reboot.

`y` answers with one line and a cursor save and restore, and the router closes the session about 30 ms later:

```
y\r\nsystem will reboot shortly\r\n\e7\e8          → EOF
```

Measured over Telnet on 7.25.3 (2026-12-13), by hand and through the library; the router was unreachable a second
later and answered again after about 15 s.

No prompt follows the question until it is answered, so a read that waits for one runs to its receive deadline. For
these two commands, built by the library, the CLI layer ends the read on the question after the command's echo, types
`y` with no Enter, and takes the session ending as the command carried out (`CliConfirmedCommands`,
`CliConsole.SendConfirmedCommandAsync`); a prompt coming back instead is the router refusing it. A raw command is sent as
written and its question is left to the caller. The question has the choice-list shape
`CliPromptText.EndsWithQuestion` matches (`[y/N]` with the trailing `: `), the same as a control key's.

---

## 9. Monitor and streaming commands

### `once` (and its per-verb exceptions)

Continuous commands (`/interface/monitor-traffic`, `/tool/profile`, `/system/resource/monitor`, …)
normally repaint the screen until interrupted, which a request/response CLI transport cannot consume.
`CliMonitorVerbs` appends a per-verb snapshot modifier so the command takes one reading and returns to
the prompt: `once` is the default, but `ping` and `traceroute` have no `once` form and take `count=1`
instead (traceroute confirmed live: `:put […count=1 once as-value]` → `bad parameter once (line 1
column 54)`; the same command without `once` returns its hop rows), and `profile` takes `duration=1`
(it rejects `once` with "expected end of command"). `torch` is the outlier described below.

Without a count RouterOS 7 runs `ping` and `traceroute` until they are stopped (7.25, Telnet). The bare `/ping
address=…` prints a row per echo, and after every twentieth the summary (wrapped across two lines at the terminal's
width) and the header again. A bare `/tool traceroute address=…` appends a frame per round — `Columns: ADDRESS, LOSS,
…`, the header, every hop with its running counters (`SENT` is the round), `-- [Q quit|D dump|C-z pause]` — with no
cursor movement, as the binary API sends every hop again each round (`.section=N`). `CliTableParser` reads a frame as
a repeated header and its rows, and the `Columns:` and `-- [Q quit…]` lines as no row. So the async monitor sends
either without a count as given and streams it until it is cancelled.

### A read method runs each verb in its own shape

`CliVerbs.ReadShapeOf` decides. Only a table (`print`) takes a `where`; every other shape takes all parameters as
inputs, including the Filter-format ones the read path rewrites them to.

| Shape | Verbs | Sent |
|---|---|---|
| table | `print`, `getall` | counted `print detail as-value where …` |
| get | `get` | `:put [/path get number=*N value-name=x]` |
| monitor | `monitor`, `monitor-traffic`, `profile`, `discover` | `:put [/path inputs once as-value]`, the plain table where as-value is refused |
| self-terminating monitor | `ping`, `traceroute` | `/path inputs count=1`, the bare table |
| torch | `torch` | one freeze-frame |
| empty-row action | `wol` | `/path inputs` |
| argument read | `inspect` | counted DSV, or `:put [/path inputs as-value]` |
| row write | `set`, `remove`, `enable`, `disable`, `move`, `unset`, `comment` | `/path verb numbers=*N inputs` |
| action | `run` | refused: it belongs on `ExecuteNonQuery` |
| other | any other | `:put [/path verb inputs]` |

The last row has no `as-value` because most verbs take it for their first positional argument, on all three lab
versions (7.25, 7.21.5, 6.49.21):

| Sent | Answer |
|---|---|
| `:put [/tool torch as-value]` | `input does not match any value of interface` |
| `:put [/ip address find as-value]` | nothing |
| `:put [/ip address find]` | `*2;*3` |
| `:put [/ip address set as-value where comment=x]` | `syntax error (line 1 column 23)` |
| `:put [/tool torch interface=ether1 as-value]` | never returns to the prompt: anything typed next is torch's keyboard input |

An answer to `other` is records if it reads as `name=value;…`, otherwise one `ret` value, as the API's `=ret=`.

An unformatted parameter of a scalar `print` is a filter on every transport, as through `ExecuteList`: `=name=x` is refused
on the API (`unknown parameter name`, 7.25). When the parameters name one of `print`'s own arguments (`count-only`,
`detail`, `from`, …) the API sends them as arguments.

### `/tool/torch`

`freeze-frame-interval=N` with `duration=2N` flushes one frame between `-- [Q quit|D dump|C-z pause]` footers, on 7.25
and 7.21.5 with a 1 s interval too. A refusal has neither the footer nor a `Columns:` line:
`input does not match any value of interface`, which no phrase matches, so that absence is the test. RouterOS 6 refuses
`proplist=` with `expected end of command (line 1 column 71)` before it looks at the interface; the plain form then says
what is wrong. A frame longer than the terminal's screen ends with `-- [Q quit|D dump|C-z pause|down]`.

`ExecuteList` reads one frame. `ExecuteListUntilDone(timeout)` reads frames of the 2 s minimum until the deadline, so the
abort comes at most one frame late under `Cooperative`.

A Ctrl-C ends a running command at once on 7.25, 7.21.5 and 6.49.21. RouterOS 6 then draws the prompt and repaints it on
the same line (`[admin@X] > CR [admin@X] > ESC[K`), which outside a cancel is what its echo looks like, so after the key
any prompt that stays last ends the read.

### Monitor commands reached through a read method must keep their own inputs

`/ping`, `/tool/traceroute`, `/interface/monitor-traffic` and `/interface/ethernet/monitor` are called
through a **read** method (`ExecuteList`/`LoadList`) — they return rows — but their parameters are the
command's own **inputs** (`address=`, `interface=`), not a print filter. The print builder understands only
print modifiers and a `where` clause and would drop every input, so these verbs have their own shapes (above).
`includeFilters` is needed because by the time a descriptor reaches this point,
`TikGenericCommand.ResolveParamsForRead` has already rewritten the caller's parameters into Filter form,
and a monitor has no query semantics of its own for that rewrite to mean anything else.

### A monitor's success is recognised by producing a record, not by phrase

No phrase classifier in `CliErrorParser` catches every rejection text a monitor can produce (e.g.
"input does not match any value of interface"). Instead, text that parses to no record is the router's
refusal, regardless of wording (`CliOutputParser.ParseRecords`). Empty output on
its own is *not* an error: torch's `as-value` form legitimately prints nothing, which is exactly why it
is excluded from this path (§1).

### `:put […as-value]` prints nothing until the command finishes

Streaming is a property of the command's own shape, not of the read loop: `:put` receives an
already-complete array as its argument, so RouterOS sends nothing until the whole command has finished.
Measured on 7.23.2 (telnet):

```
:put [/ping address=127.0.0.1 count=5 as-value]
  +     5 ms     49 B  command echo
  +  4019 ms    322 B  .id=*0;host=…;seq=0;…  ← ALL five records at once, at the end
  +  4066 ms     24 B  prompt
```

against the bare interactive form of the same command, which streams:

```
/ping address=127.0.0.1 count=5
  +     4 ms     33 B  command echo
  +    58 ms    150 B  header + seq=0 row
  +  1008 ms     68 B  seq=1
  +  2025 ms     68 B  seq=2
  +  3021 ms     68 B  seq=3
  +  4003 ms    148 B  seq=4 + summary sent=/received=/min-rtt=…
```

This holds across the whole CLI family — it is router behaviour, not transport behaviour. Self-terminating
monitors (`ping`, `traceroute`; `CliMonitorVerbs.Kind.Once`) are therefore sent in their **bare**
interactive form (`CliCommandBuilder.BuildInteractiveMonitor`) and read line by line: every CLI read loop
calls `CliLineStreamer.Feed(stripped)` at the point where the stripped text is already computed for
prompt detection anyway. The prompt remains the sole terminator of the read — streaming only changes
*when the caller learns about* individual rows, not when the read itself completes. Continuous monitors
(`monitor-traffic`, `profile`, …) are unaffected: they are polled with a `once` snapshot every
`MonitorPollIntervalMs` (500 ms), so rows already arrive that way.

`CliLineStreamer` counts **delivered lines**, not a character offset into the buffer — `VtStripper`
re-runs over the whole accumulated text on every pass, and a chunk boundary that falls mid-escape-sequence
shortens the text on a later pass, which would make a character pointer drift and deliver shifted data.

### The interactive table is read by column offset, not whitespace splitting

An empty column stays empty and the columns after it keep their own positions — splitting on whitespace
instead would shift a later field into an earlier one's slot on any row with a missing value:

```
  SEQ HOST                                     SIZE TTL TIME       STATUS
    0 127.0.0.1                                  56  64 107us
    1 203.0.113.99                                                 timeout
```

Measured offsets: header `SEQ[3..5] HOST[7..10] SIZE[48..51] TTL[53..55] TIME[57..60] STATUS[68..73]`,
values `0[4] 127.0.0.1[6..14] 56[49..50] 64[53..54] 107us[56..60] timeout[67..73]`. A value can start
**one character to the left** of its own header (`107us` at 56 under `TIME` at 57 — the router reserves
one padding character before the column), and a left-aligned value can overflow far past its header
(`203.0.113.99` under `HOST`). A column therefore spans from one character before its own header to one
character before the next header — the one rule `CliTableParser` uses that places both row shapes
correctly. Field names are the header text, lowercased, which happen to match the binary API's field
names exactly (`seq`, `host`, `size`, `ttl`, `time`, `status`) — this table form is actually more
faithful than `as-value`, which renders the same `time` field as `00:00:00.000060` instead of `60us`, and adds an
`.id` the API does not print. A read of `ping` and `traceroute` therefore goes through this table on every router.

### The ping table's summary

The API prints `sent`, `received`, `packet-loss`, `min-rtt`, `avg-rtt` and `max-rtt` on every row. A terminal prints them
after every twentieth reply and at the end, then the header again, with no pager on a 30-reply ping (7.25, 7.21.5,
6.49.21):

```
  SEQ HOST                                     SIZE TTL TIME       STATUS
    0 127.0.0.1                                  56  64 100us
    1 127.0.0.1                                  56  64 176us
    sent=2 received=2 packet-loss=0% min-rtt=100us avg-rtt=138us
   max-rtt=176us
```

The line wraps at the terminal's width on 7.x, and `packet-loss` carries a `%` the API does not. A read attaches the
summary to the row it follows, so those rows match the API and the others lack the fields: running counts for them would
be numbers the router did not print. A stream has delivered that row already, and carries none. Total loss prints
`sent=2 received=0 packet-loss=100%` and no round trips, as the API does.

The form matters: `:put [/ping address=… count=3]` prints the same table and then the command's return value, `3`, on a
line of its own, which reads as a row. So the read is the bare form.

`ping` and `traceroute` take `do-not-fragment` by its bare name only: `do-not-fragment=yes` is `expected end of command`
(7.21.5, 6.49.21). The API and REST read it by its presence too: they accept a value, and any value sets it, `no` and
`false` included, so `do-not-fragment=no` refuses to split the packet. Only leaving it out clears it. `BareCommandFlags`
sends the name for true and nothing for false; the options classes send nothing for `false` on any transport. RouterOS 6's `traceroute` has no such argument at all.

RouterOS 6 right-aligns a silent hop's `timeout` under `LAST`, one character after `SENT` ends and three before `LAST`
begins, so a column's edge can fall inside a word. A word that begins past a column's header belongs to the next column
(`CliTableParser.CellEnd`):

```
 # ADDRESS                          LOSS SENT    LAST     AVG    BEST   WORST STD-DEV STATUS
 2                                  100%    1 timeout
```

The interactive `traceroute` table starts with a `#` column — the terminal's own row-sequence number,
with no equivalent in the binary API (which returns `.id` in its place). `CliTableParser` keeps the
column for offset purposes only and never emits it as a value.

---

## 10. CLI error text → exception mapping

RouterOS has no structural error channel over a terminal — output and errors are the same text — so
error classification is necessarily by pattern, shared with the API and REST transports through one
`TikTrapClassifier` so the four outcome exception types cannot drift per transport:

| CLI text (also matched from API/REST dialects) | Exception |
|---|---|
| `no such item`, `expected item id` (e.g. `[find .id=…]` resolves to nothing), `missing or invalid resource identifier` | `TikNoSuchItemException` |
| `no such command`, `bad command name`, `expected end of command`, `no such directory`, `syntax error` | `TikNoSuchCommandException` |
| `already have … such …`, `item with such name already …` | `TikAlreadyHaveSuchItemException` |
| `failure:` / `error:` prefix, or any unrecognised non-empty text on a verb classified below | `TikCommandTrapException` |
| a read whose whole answer is one line ending `(line N column M)` — a parse error such as `expected yes or no (line 1 column 62)` or `bad parameter detail (line 1 column 27)` — and the same for a raw command (`CreateRawCommand`, `CallCommandSync`) | `TikCommandTrapException` |

Verbs RouterOS answers with **no output at all** on success (`set`, `remove`, `enable`, `disable`,
`move`, `unset`, `comment` — `CliErrorParser.IsSilentOnSuccessVerb`) get an extra, purely positional
rule: any surviving text after echo/prompt trimming is an error, regardless of how it is worded, because
there is nothing else it could be. This runs last, after the classified kinds above, and is why
`remove`/`set` against a nonexistent `.id` (`no such item (4)`, §8) produces `TikNoSuchItemException` rather
than a generic trap.

An answer that shows it ran to its end is data, and no phrase is looked for in it: one that ends with its count marker
(a refused script stops before it), a monitor's as-value records, a table with its header. So a comment reading
`no such item` stays a comment. `get` and raw commands keep the phrase check, because one line has no shape to tell
the two apart: such a value reads as the refusal.

The as-value parser has no quoting: `comment="a;b` comes back as `comment="a;b;name=x`, with no closing quote and no
escape (7.25, 7.21.5, 6.49.21). A `"` is an ordinary character there.

A refused window does not say why. `bad command name find (line 1 column N)` is a menu with no `find`, on all three;
`expected end of command` at the column of `from=` is a print with no `from=` on 7.21.5 and 6.49.21 (7.25 says
`bad parameter from`); and a bad filter or `show-sensitive` answer the same way. So the read is taken in one command, and
only that command's success records the menu as not windowable.

A counted or windowed read has a positional rule of its own. Its answer always ends with the count marker,
so an answer without one that consists of a single `(line N column M)` line is the router refusing the
command, not an answer that lost its end: it is raised as the router's error rather than
`TikConnectionResponseIncompleteException`, and a window at offset 0 does not take it for a menu without
`find` (which would switch paging off for the path). Rows without the marker are an answer that lost its end, and that
window is taken again with half the rows. Because the check only runs when the marker is
missing, a record whose text happens to end the same way cannot trigger it.

One parse error is the menu rather than the caller: `bad parameter from (line 1 column N)` is what a window
gets from a menu whose `print` takes no `from=`. Like a menu without `find` it is read in a single command, and
remembered for the connection. `/log print` is the known one (7.25, 7.21.5, 6.49.21), and it is windowed with a `where`
over the window's ids instead: as one command its ~100 KB is more than MAC-Telnet carries (§9.6 of
[findings-mactelnet.md](findings-mactelnet.md)). 10 library reads of 1000 rows per router, 2026-11-01: one command 3 of
10 on 7.21.5 and 4 of 10 on 6.49.21, the rest refused or timed out, with or without `detail`; windowed 10 of 10 on 7.25,
7.21.5 and 6.49.21, in 2 s, 2 s and 6 s.

---

## 11. The router can write into a live session on its own

RouterOS ships by default with a `/system/logging` rule `topics=critical action=echo`, and `echo` means
**into every open terminal session**, not "to the local console". A line nobody asked for can land in a
session at any time:

```
21:18:05.412 telnet.sock RECV | <CR>23:17:46 echo: system,error,critical login failure for user
                                admin from 203.0.113.31 via api<ESC>[K<CR><LF><CR><ESC>[9999B[admin@CHR] >
```

Properties worth knowing:

- **It is not a login banner** — it can arrive on a long-established session with no IAC negotiation
  nearby (the banner also prints recent log lines, so the two are easy to confuse when scanning a
  trace — filter on whether negotiation bytes are nearby).
- **The router buffers it**: the timestamp inside the line can be many seconds older than the moment of
  delivery, so cause and effect are not adjacent in a trace.
- **It does not arrive while a command runs.** RouterOS 7 holds it until the command's closing prompt and
  writes it after that prompt; 6.49.21 writes it after the answer, ahead of the closing prompt (§7, *An answer
  starts on a line of its own*).
- **A redrawn prompt follows it**, so a read already in progress still sees a prompt at the end.
- A failed binary-API login on a **different** connection provokes one (`login failure` is `critical`): every
  one of ten tries on 7.x and 6.49.21 reached the session, within about 0.4 s when it was idle. A failed Telnet
  login with an unknown user name logs nothing.

`CliOutputCleaner.IsRouterLogLine` recognises such a line by its leading wall-clock timestamp (an
optional `mmm/dd ` date prefix, then `hh:mm:ss `) — no as-value record and no RouterOS diagnostic ever
starts that way. If the line arrives between commands, the pre-send drain simply swallows it. It only
matters when it arrives **inside** a response: `CleanOutput`'s echo/head-trim loop and
`SkipForeignResidue` (§7) both skip a recognised log line explicitly rather than treating it as the
first real content, and the record-join loop discards it from the data as well — otherwise it either
shreds an `as-value` parse (a log line has no `=`, so it gets absorbed as a bogus field) or is read as
the router rejecting a silent-on-success write (§10).

---

## 12. WinBox terminal (`mepty`): a pull protocol

The WinBox terminal's `mepty` `Data` command (`0x0A0067`) does two things at once: it sends keystrokes
**and** pulls whatever output RouterOS currently has pending, one batch at a time. Sending a `Data`
frame and then only reading passively means output larger than one batch (on the order of a few hundred
bytes) never arrives — the session appears to wedge after enough output has accumulated.
`WinboxCliClient.SendPull()` sends an empty `Data` frame (no `Input` key) to keep pulling whenever the
read buffer is empty and the completion prompt hasn't been seen yet; once the prompt has arrived the
read stops pulling and just settles. This is shared by `WinboxCliMacConnection`, so it applies to that
transport too.

This pull mechanism is only half of the `mepty` protocol; the other half — the frame's `Counter` field
being a cumulative **byte acknowledgement**, not a message count, and what happens when it is wrong — is
in [findings-mepty-byte-ack.md](findings-mepty-byte-ack.md).

---

## 13. Tests

- `tik4net.unittests/Cli/RouterOsTranscripts.cs` holds RouterOS 7.23.2 byte streams captured off the
  wire (banner, the nag — which the router repaints, so one read carries `new password>` twice —
  prompt, refusal); `tik4net.unittests/Cli/FakeRouterTerminal.cs` replays them into the real login state
  machine, exercised by `tik4net.unittests/Cli/CliLoginTranscriptTests.cs`. A new RouterOS version is a
  new block in that file, not another live campaign. Two of the transcript tests exist specifically
  because the failure mode is silence: one asserts nothing but Ctrl-C is ever sent while the nag is on
  screen, and one refuses a login whose wording nobody here has seen
  (`Authentisierung fehlgeschlagen`) to prove the positional signal (§4) carries it alone.
- `tik4net.unittests/Cli/CliStreamingMonitorTests.cs` covers `CliLineStreamer` and `CliTableParser`
  against table samples captured verbatim from a live 7.23.2 run over Telnet (§9).
- `tik4net.integrationtests/Protocols/Tests/SshAuthProbeTest.cs` covers the password-less-account
  behaviour in §5.
- `tik4net.integrationtests/LoginFailureTest.cs` (`ConnectionTest.OpenConnectionWithInvalidCredential_WillFailWithProperException`)
  covers login refusal; it reports Inconclusive on SSH when `App.config` points at a password-less
  account (§5).
- `tik4net.integrationtests/TikCommandTest.cs` (`RunScript_Issue53_WillNotFail`) covers the
  action-command split in §8.

## 14. Tab-completion

`ITikCliCompletion` types `<partial line><Tab>`, reads until the output has been quiet for a settle window (a listing
ends at a redrawn prompt with the typed stem, never a bare prompt), then sends Ctrl-C to clear the line. The window is
twice the connection's measured Tab response (a running average, reset on open), never under 300 ms and never over 5 s,
so a MAC or RoMON link is not cut short. A Tab that draws nothing at all within four windows answers empty: RouterOS
writes nothing for a Tab with nothing more to list, and the receive deadline (30 s) is not waited out. The
settle drivers hand the reaction over **with its escape sequences**, because an inline completion is written in
cursor moves. Measured over Telnet, SSH, MAC-Telnet and WinBox CLI:

| Input | 7.19.6 | 7.24.4 |
|---|---|---|
| `/` | `/` CR LF, then the listing | `/lora     ping     app …` — the listing **glued to the echo**, no break |
| `/interface ` | `/interface ` CR LF, then the listing | `/interface 6to4     bonding …` — glued |
| `/interface/vl` (unique) | `/interface/vl ESC[2D␠␠ESC[2Dvlan/` | the same **inline rewrite**: back n, n blanks, back n, the completed word |
| `… mode=d` (unique, one letter) | `… mode=d BS␠BS dynamic-keys␠` | the same — backspaces instead of `ESC[1D` |
| `/interface/vlan add loop-p` | `… ESC[6D␠…ESC[6Dloop-protect` — completed to the **common prefix**, no listing | the same |
| `… frame-types=` (every value starts `admit-`) | `… frame-types=admit-` — the prefix **appended** to the echo | the same |
| `/interface/vlan add nosuchfield` | the echo, nothing else | the echo and a blank |

A listing always moves to new rows: the columns, then CR LF CR `ESC[9999B` and the prompt redrawn with the typed
line. An inline completion stays on the input line. The colour terminals (WinBox CLI, MAC-Telnet — Telnet and SSH
log in with `+c`) follow **every** Tab with a syntax-highlighting repaint of the line: either CR, the prompt and
the coloured line, or `ESC[nD` back over the word and the word again. Stripped of its escapes, an inline
completion there reads as the echo, the word and a second copy of the line run together
(`/ip/fire    firewall//ip/firewall/`); no rule on stripped text separates them.

`CliCompletionParser` therefore replays the reaction onto a screen first — CR, LF, backspace, `ESC[nD`/`ESC[nC`,
`ESC[K`; colour and `ESC[9999B` change nothing on a row — and reads the screen:

* **More than one row: a listing.** The prompt redraw and the echo are dropped. When the first row starts with
  exactly the typed text and a token follows at once, that text is the echo and is cut off; the rest is the
  listing. The order of the listing is the router's — 7.24.4 puts `lora` and `ping` before the other menus.
* **One row: an inline completion.** `CompleteCli` returns no tokens. `CompleteCliRaw` returns the row less any
  prompt a repaint drew on it — the input line as completed (`/interface/vlan/`, `… frame-types=admit-`) — or an
  empty string when it is still what was typed. A caller that needs the candidates behind a common prefix
  re-asks with the completed line.

**A second Tab lists what the first left out**, and a third repeats the first (measured 2026-09-29 on 6.49.13 and
7.24.4 over raw Telnet): a menu's `..` and `get` (`/ip firewall filter `), a command's less common arguments (7.24.4
`/tool ping ` → `interface vrf`; 6.49.13 `/tool ping-speed ` → `file`). The `add`, `set`, `get value-name=` and
`print where ` lists measured print nothing on it. So `ITikCliCompletion` sends one more Tab after every listing and
merges what it adds. A name listing is not cut otherwise: 6.49.13 lists all 103 fields of
`/interface wireless print where` in one Tab.

**The colour says what a word is**, Linux-style, on a terminal that has colour (WinBox CLI, MAC-Telnet; Telnet and
SSH log in with `+c` and get none, except SSH on 7.25):

| SGR | Word |
|---|---|
| `36` cyan | a sub-menu (and `..`) |
| `35` magenta | a command |
| `32` green | an argument or a field; `32;1` bold the unnamed one (`numbers`, `address`; 6.49.13 also `chain` on `add`) |
| `34;1` bold blue | the `...` of an elided `stem-...` |

6.49.13 sets the colour once and draws a run of words and rows in it, the sub-menus' block and the commands' block side
by side on each row; 7.24.4 colours every word. `CliCompletionParser.Items` reads the colour off the replayed screen.
Without colour a word is told by a Tab on itself: a sub-menu's listing has `..`, a command's lists its arguments.
RouterOS 7 needs neither: `/console/inspect request=child` gives `node-type` `dir`/`cmd`/`arg`.

Through a RoMON relay the Tab and the Ctrl-C reach the target's line editor; the relay stays up
(`RomonRelayTest.Relay_TabCompletion_ListsTheTarget_AndKeepsTheRelay`).

### F1 (and `?` on 6.x): the help listing, with descriptions and value grammar

The line editor's help key answers at once with what Tab lists **plus a description per word**, in one round trip.
The key is **F1** — `ESC O P`, or `ESC [11~`, both accepted — on 6.49.13 and 7.24.4. **`?`** does the same on 6.49.13
only; on 7.24.4 it is an ordinary character. Like Tab, it is typed without Enter, nothing is executed, and Ctrl-C
clears the line afterwards. Measured over raw Telnet (`+ct`, no colour), 2026-10-01:

| Input, then F1 | Answer |
|---|---|
| empty line | every root command and menu, `name -- description` per line |
| `/ip address ` | `.. -- go up to ip`, then the verbs (`add -- Create a new item`, …, including `get`, which the first Tab leaves out) |
| `/ip address set ` | the arguments, including the positional ones: `<numbers> -- List of item numbers` (`get`: `<number>`, `<value-name>`) |
| `/ip address print where ` | the `where` grammar (`!`, `(`, `$`, `[`, …), then every readable field — read-only ones too (`actual-interface`) |
| `… address=` | the value grammar: `Address ::= Address[/Netmask]`, `Num ::= 0..32 (integer number)`; an enum as `Chain ::= input \| forward \| output` (6.49.13); live names as `Interface ::= ether1 \| ether2` |

What differs by version: 6.49.13 opens a menu's and a command's listing with a one-line description (`Creates new
item with specified property values.`); 7.24.4 does not, and ends every listing with `Press F1 for general console
usage help`.

What it does not give: a long enum is cut with `...` (`speed`, `action` — Tab still lists the rest); required
arguments are not marked; F1 in the middle of a word (`/ip addr` F1) lists the parent menu, unfiltered; and
`get` F1 names `<value-name>` without listing the names (Tab on `value-name=` does).

`TikMenuSchema.Description` and `ValueGrammar` read it on a RouterOS 6 terminal (`ICliHelpKey`, `CliHelpParser`: the
`name -- text` rows, a positional `<numbers>` without its brackets, and the `Name ::= …` rows). RouterOS 7 answers the
same texts to `/console/inspect request=syntax` on every transport — an `explanation` row per word, `definition` rows
per value (`Distance` → `Num`, `Num` → `1..255    (integer number)`; 6.49.13's F1 writes that as one row,
`Distance ::= 1..255    (integer number)`) — so F1 is pressed only where `/console/inspect` is missing.

---

## Settled questions — do not re-investigate

- **SSH as "exec, no PTY" is not how this transport works, and never will be.** RouterOS's exec channel
  does not produce usable `as-value` output; the interactive `ShellStream` PTY (§5) is not a workaround
  for a missing feature, it is the only channel that works, and the whole shared CLI/PTY stack depends
  on it.
- **A wrong password succeeding over SSH against a password-less account is not a bug in this client.**
  It is the RouterOS SSH server's own `none`-method behaviour (§5); there is nothing to detect or refuse
  from the client side, and `LoginFailureTest`'s Inconclusive report for that configuration is correct,
  not a gap to close in code.
- **The `mepty` "hang after ~N commands" symptom is not a command-count limit, a pull-cadence issue, or
  cursor-probe drift.** It is the byte-acknowledgement rule in
  [findings-mepty-byte-ack.md](findings-mepty-byte-ack.md); the pull mechanism in §12 is necessary but
  was never sufficient on its own.
- **`torch`'s `as-value` form printing nothing is not a missing mapping to add.** It has no working
  one-shot `as-value` form on any RouterOS version tested; the freeze-frame mechanism in §1 is the
  supported path, not a stopgap for one.
- **RouterOS does not put answer text on a repainted prompt line.** An answer always starts after a line break
  (§7, *An answer starts on a line of its own*), so `CleanOutput` dropping prompt-prefixed lines loses nothing.
