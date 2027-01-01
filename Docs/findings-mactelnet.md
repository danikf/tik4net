# MAC-Telnet (UDP 20561) — transport behaviour

How the MAC-Telnet transport works and why it is built the way it is. Complements the wire-protocol
reference [mactelnet-protocol.md](mactelnet-protocol.md) and the shared CLI findings
[findings-cli.md](findings-cli.md).

> **Principle:** MAC-Telnet is a **CLI transport** (like Telnet/SSH), **not** an API protocol. After
> EC-SRP5 authentication it streams a **raw VT100 terminal** over UDP (unencrypted). CRUD goes through
> `CliConnectionBase` → `:put [/path print … as-value]` and text parsing, **identically to Telnet**.
> No binary `!re` sentences; `.id` comes from `as-value` output, not from the API.

---

## Architecture

```
tik4net/MacTelnet/
├── MacLayerTransport.cs    public abstract — UDP 22-byte framing, EC-SRP5 auth, ACK/dedup, MNDP
├── MacTelnetUdpClient.cs   internal sealed — VT100 terminal: login + commands (fully synchronous)
└── MacTelnetConnection.cs  public sealed  — CliConnectionBase wrapper (ITikConnection)
```

- `MacTelnetConnection : CliConnectionBase` — `ExecuteCliCommandCoreAsync` delegates to
  `MacTelnetUdpClient.SendCommandAndReadAsync`. The `RouterMac` property bypasses MNDP (otherwise
  ~5 s of discovery).
- Crypto lives in `tik4net/Crypto/` (`EcSrp5`, `WinboxStreamCrypto`); VT100 and stripping live in
  `tik4net/Cli/` (`Vt100State`, `VtStripper`, `RouterOsCliLogin`, `CliEndMarker`, `CliOutputCleaner`, `CliOutputParser`).
- `MacLayerTransport` is **internal**. `WinboxMacClient` in `tik4net.integrationtests` derives from it,
  which works because that assembly is an `InternalsVisibleTo` friend — it was public for a while on
  the theory that a cross-assembly subclass needed it to be, and no such subclass is outside the friend
  list. Public would have frozen the protected AES session keys and stream counters into the API.
- `MacTelnetUdpClient` is **fully synchronous** (`UdpClient.ReceiveTimeout` plus a blocking `Receive`
  on a 500 ms poll), wrapped in `Task.Run`. Mixing sync and async `Receive` on .NET Framework 4.8
  breaks `SO_RCVTIMEO`, so the receive path must not be made async piecemeal.

---

## 1. The counter is a cumulative byte offset — ACK past the packet

**The counter in a MAC-Telnet packet is a cumulative byte offset into the stream, not a packet
sequence number.** After receiving a DATA packet you must acknowledge the offset **past** it:

```
ACK.counter = pkt.counter + payload.Length
```

Live sniff showing the rule: `ctr=0(len58) → 58 → 58(len9) → 67 → 67(len24) → 91 → 91(len39) → 130`.
Each counter equals the previous counter plus the previous length.

```csharp
protected bool AckData(uint counter, int payloadLen)
{
    SendAck(counter + (uint)payloadLen);        // confirm the offset PAST the packet
    if (counter < _inCounter) return false;     // retransmission → do NOT reprocess
    _inCounter = counter + (uint)payloadLen;
    return true;
}
```

- `_inCounter` (cumulative bytes received) is reset in `BaseConnect`.
- **Deduplication is mandatory.** Without it a retransmitted packet is fed into `Vt100State` twice
  (throwing off the cursor) and appended to the output buffer twice (duplicate or corrupted records).
  The protocol requires it: the client ignores packets with counter ≤ incounter
  ([mactelnet-protocol.md](mactelnet-protocol.md)).
- `AckData` is used in **every** receive loop: `Authenticate`/`FinishAuth`, `WaitForPromptSync`, `DrainSync`, and
  the pump the console's reads look at.

**Acknowledging the bare counter has a far-reaching failure mode**, which is why this is stated first.
RouterOS treats the packet as undelivered and retransmits it indefinitely *while coalescing*
subsequent terminal updates into one packet. That derails the cursor-probe width negotiation (§2), so
the router measures a terminal about 3 columns wide and inserts `\r\n` roughly every 3 characters
(`you\r\nr p\r\nass\r\nwor\r\nd …`). Prompt and nag detection then never match, and the visible symptom
is a login that times out waiting for a shell prompt — several layers away from the cause.

---

## 2. VT100 cursor-probe width negotiation is mandatory, and the width must be reachable

After authentication RouterOS **measures the terminal** with a sequence of cursor moves plus `ESC[6n`
(DSR). The client must answer with the cursor position `ESC[row;colR` (handled by `Vt100State`).
Without answers the router assumes 1×1 and renders nothing.

| Sequence | Meaning | Our response |
|---|---|---|
| `ESC Z` | DECID | `ESC[?1;0c` |
| `ESC[6n` | DSR (position query) | `ESC[{Row};{Col}R` |
| `ESC[H` … `ESC[9999C` … `ESC[6n` | **width measurement** (go as far right as possible, where are you?) | `ESC[1;{min(Width,1+9999)}R` |
| `ESC[9999B` / `ESC[9999A` / `ESC D` / `ESC[r` | height / scroll-region measurement | tracking Row |
| `ESC[H ě H ESC[6n` | UTF-8 test (multi-byte character = 1 column) | `ESC[1;3R` |

**The measuring probe is `ESC[9999C`**, so the reported column is `min(Vt100State.Width, 1+9999)` and
the width must be a column that probe can **reach**: at 65535 it never saturates, RouterOS reads the
terminal as one that does not wrap, and hard-wraps the output itself at 10 000 characters — `\r\n`
inside the data. Production takes the width from `Vt100State.ForRouterOs()` (4096×25), shared with every
other PTY transport. See [findings-cli.md](findings-cli.md) §6, which has the measurement.

`CTRL_TERM_WIDTH` in the auth exchange (`(ushort)80`, little-endian) is **ignored** by RouterOS once
the cursor-probe has run — it uses the measured width. It does not block login and is left at 80.

---

## 3. Keep the receive loop cheap

Cursor-probe responses are time-sensitive: the receive loop must stay free of expensive work. Per-packet
logging with hex formatting, `StripAnsi` over a growing buffer, and substring operations is enough to
delay responses, so production code carries no verbose diagnostics in the loop.

**To debug without touching production code**, subclass the public `MacLayerTransport` in a test project
and collect an in-memory hex dump there. Both test assemblies can see `internal` types
(`InternalsVisibleTo("tik4net.integrationtests")` and `("tik4net.unittests")`, in
`tik4net/Properties/AssemblyInfo.cs`). Delete the debug subclass when finished. For byte-level tracing
that ships, use `TikWireTrace` and the `mactelnet.udp` channel instead.

---

## 4. Login sequence (`MacTelnetUdpClient.LoginAsync`)

```
BaseConnect(host, CLIENT_TYPE=0x0015)   // NIC selection, MNDP/MAC override, socket bind
StartSession()                          // SESSIONSTART, acknowledged (§9.1)
Authenticate(user, pass)                // EC-SRP5, ends with END_AUTH
WaitForPromptSync()                     // answers cursor probes; Ctrl-C on nag; waits for "] >"
DrainSync(250)                          // drain leftover redraw so it can't leak into the 1st command
```

- **Change-password nag**: a router with an empty password shows `new password>`. Answer with
  **Ctrl-C (0x03)**, clear the buffer, continue. Detected by `RouterOsCliLogin.IsChangePasswordNag`
  (substring `password>`). See [findings-cli.md](findings-cli.md) §4.
- **Prompt**: `RouterOsCliLogin.IsShellPrompt` = `TrimEnd().EndsWith("] >")`.
- **`END_AUTH` does not mean the login succeeded** — see §8.
- **Login options** (`admin+t`): the EC-SRP5 validator is built from the account name before the `+`
  (`EcSrp5.AccountName`), as on both WinBox carriers — a validator over the whole login name is refused as
  "incorrect username or password". The `CTRL_USERNAME` name keeps the options, and the console flags (`+c`) go
  into the caller's group rather than a second one (`RouterOsCliLogin.WithTerminalLoginFlags`: `admin+t` →
  `admin+tc`): RouterOS reads one `+` group, and `admin+t+c` logs in with the console in colour. Measured on
  7.25, 7.21.5 and 6.49.21 with `MacTelnetLoginOptionsProbe` (`[Ignore]`d, development-time).

## 5. Executing a command

```
cmd = CliEndMarker.InjectWithoutPaging(command)   // "without-paging" after "print"
Send(PKT_DATA, cmd + "\r")
raw = CliConsole's command read over the pump        // prompt + 150 ms silence (settle), as Telnet
return CliOutputCleaner.CleanOutput(VtStripper.StripAnsi(raw), cmd)  // strip echo + trailing prompt
```

The read ends by the rule every terminal client shares (`CliPromptSettle`): prompt at the end plus `SettleMs` of
silence, with a prompt redraw before the output resetting the settle window. See [findings-cli.md](findings-cli.md)
§4 and §7.

## 6. MAC-Telnet echoes a command twice

Lines are terminated with a bare `\r`, and a typed command comes back **twice**: once as the character
echo on its own line, then again as a line-editor redraw in the form `<prompt> <command>`. Telnet
(`\r\n`) produces only one echo.

```
:put [/interface print … as-value]\r[admin@MikroTik] > :put [/interface print … as-value]\r\n
.id=*2;…;name=ether1;…;.id=*1;…;name=lo;…\r\n
\r\r\r[admin@MikroTik] >
```

`CliOutputCleaner.CleanOutput` therefore removes **all** leading blank and echo lines, not just the
first. A line counts as echo or noise when it either (a) contains the prompt `] >`, or (b) is a
fragment of the sent command (`cmdCore.Contains(line)` / `cmdCore.StartsWith(line)`). A data line
(`.id=…`, a bare `*N`, or an error) matches neither, so the loop stops there.

Rule (b) also covers **multi-line commands**: `/system/script/add` with a `source` containing `\n` is
echoed across several lines, and a leftover fragment would otherwise merge into the first record or be
returned as the new row's id from `RunAdd`. Removing only the first echo line leaves
`[admin@…] > :put […]` to merge into the first record inside `ParseAsValue` (which normalises `\r\n` to
`;`), and the record then has no `.id`. The behaviour is shared with Telnet and safe there.

## 7. Timeouts

Login (`WaitForPromptSync`) has its own timeout, `MacTelnetConnection.ConnectTimeout` (default
**15,000 ms**), **separate** from the per-command `ReceiveTimeout` (30,000 ms). The split is
deliberate: under load — hundreds of MAC-Telnet sessions in quick succession during a full suite run —
a login occasionally fails to reach the prompt. If login could block for the full 30 s, the caller's
connect-retry loop (`TestBase`: 1 s attempts over a 20 s window) would have no time for a second
attempt. A shorter login timeout means the retry actually happens and a flaky session recovers.

`TikConnectionSetup.ConnectTimeout` (default 15 s) propagates to `MacTelnetConnection.ConnectTimeout`
in `CreateMacTelnetConnection[Async]`, and can also be set directly:
`new MacTelnetConnection { ConnectTimeout = 10000 }`.

## 8. The router can refuse a login *after* reporting the handshake successful

**`CTRL_END_AUTH` is not proof of a successful login.** The router can accept the EC-SRP5 exchange and
then refuse the session about a second later, in plain text on the terminal stream:

```
| +0.0 s | RECV 0x01 counter=58 × 3     | CTRL_END_AUTH — authentication reported success
| +1.1 s | RECV 0x01 counter=67 len=46  | Login failed, incorrect username or password
| +1.1 s | RECV 0xff × n                | PKT_END — the router tears the session down, 1–4 ms after the line
```

**The refusal is one data packet, and it is never resent.** RouterOS sends `PKT_END` 1–4 ms after it, without
waiting for its acknowledgement (7.24, wrong-password logins). With that datagram dropped on purpose, nothing
else arrives: the session ends with an empty screen, three times in three.

This is the MAC-Telnet face of the refusal the WinBox handshake carries
([findings-winbox.md](findings-winbox.md) §13.1).
The router logs it as `login failure for user <user> from <mac> via mac-telnet`.

Four consequences for the code:

1. **The refusal cannot be detected inside the EC-SRP5 exchange**, which correctly ends at
   `CTRL_END_AUTH`. It has to be recognised by the code waiting for the prompt.
2. **`PKT_END` arrives when the router ends the session itself:** after a refused login, and after `/quit` — about
   100 ms after the `interrupted` line on 7.25 (the Safe Mode close waits for it in `MacTelnetUdpClient.TryCloseSession`).
   A command read under way when it arrives ends at once with the closed connection (`CliReadTimeout.CreateClosed`)
   — the relay's end on a RoMON relay — unless the text already holds a complete counted answer, which is returned:
   the read acts on the end one look after the one that first saw it, so a `PKT_END` taken just ahead of the answer's
   last DATA does not cut it. A prompt without a count line never settles once the end is seen, on that look or a
   later one, so a loaded machine whose looks are further apart than the settle window still reports the close.
   "Arrives during the read" counts from the console's write, not from the read's start: the pump can take the
   router's whole answer and its `PKT_END` before the read after the write begins, and that end is the answer's.
   Anything sent after it, direct or relayed, is refused before it is written, so neither
   the read nor the resynchronisation after it waits out the receive deadline. RouterOS does *not* send it when logging an idle
   console out.
3. **A refusal does not prove the credentials wrong.** RouterOS 7.25.3 refuses correct ones too for a few seconds after a
   run of failed logins, in the same words.
4. **An empty screen at `PKT_END` is a refusal whose text was lost** (`MacLayerLoginClosedSilentlyException`, an
   internal `TikConnectionSessionClosedException`), and is retried as a refusal. A closure with other text on
   screen is not retried. WinBox over MAC has the same case one step earlier: a `PKT_END` before the EC-SRP5
   confirmation (where WinBox's refusal, `invalid user name or password (6)`, would have been) is retried the same
   way.

`TikConnectionLoginRefusedException` is thrown as soon as the line appears or the router hangs up, and
`MacTelnetConnection.Open`/`OpenAsync` are wrapped in `TikOpenRetry`, as the three WinBox
connections are. A refused login fails in about 1 s rather than 15, and is retried up to three times
before being reported.

> **One exception type, not one per transport.** `TikConnectionLoginRefusedException :
> TikConnectionLoginException` is public, carrying the router's verbatim text on `RouterMessage` and the
> handshake on `Transport`. Public because it already reached callers as an `InnerException` — visible
> in the message, impossible to catch by type — and derived from `TikConnectionLoginException` so
> existing catch blocks are unaffected.

> **It is deliberately not called "transient".** The retry is internal and bounded, so by the time this
> exception reaches a caller it is precisely the refusal that did **not** clear. Calling it temporary
> would invite a retry loop exactly where retrying is known not to help.

> **The match is deliberately narrow.** `RouterOsCliLogin.IsLoginFailure` is **not** used here: it
> matches `login failure`, the wording of the router's own log lines, which are echoed onto any console
> at any moment. Matching that during login would turn an unrelated background event into a refused
> login.

### 8.1 It can also answer nothing at all

The router can open the session — acknowledging SESSIONSTART — and then answer NOTHING to the
`CTRL_BEGINAUTH`/`CTRL_PASSSALT` that follows it, for the whole 10 s authentication deadline. Seen on 7.24
once in a run of ~500 tests, and only when suites run back to back: three of four consecutive full runs
failed on the same MAC-only login while the slowest of the four (8 m 20 s, so the longest gaps between
sessions) passed.

It is the same class of behaviour as the refusal above and clears the same way, but it is not the same
thing and must not be reported as one: the router said nothing, so there is nothing to quote.
`TikConnectionLoginNoAnswerException : TikConnectionLoginException` carries what the session had done
instead — whether our handshake packet was ever taken, how many resends were spent on it, which packet
types did arrive — because "timed out waiting for expected MAC-layer packet" cannot tell a router that
never took our bytes from one that took them and said nothing, and those are different faults.

**Raised only once the session has been acknowledged.** Before that the silence is about reachability and
the bare `TimeoutException` is the truer answer — and it keeps `TikOpenRetry` from turning one clear
10 s failure against an unreachable router into three.

## 9. Reliability of the MAC layer

### 9.1 SESSIONSTART is the one packet that cannot be resent by the normal path

`MacLayerTransport.StartSession()` sends SESSIONSTART, waits for the router's ACK, resends every 300 ms,
and gives up after the connect budget (at least 2 s) — letting authentication fail on its own deadline, since
a second error there would only hide the first.

**Every resend carries a new session key.** RouterOS starts a session for every SESSIONSTART it reads, whether or not it has
one under that key. A router that is busy for longer than 300 ms (7.25.3, while another client reads a 680-row table) reads
the original and the resend together; with one key for both it opens the login twice, sends two different challenges at
counter 0, and checks the client's proof against the later one: `invalid user name or password (6)` for a correct password.
So the client keeps every key it has sent, takes the session the router acknowledges first, also when that is the answer to
an earlier SESSIONSTART, and sends END for the others. The NIC probe of a MAC-only open does the same on every NIC. Measured
under that load on WinBox CLI over MAC: with one key, 11 refusals, all in sessions with more than one SESSIONSTART; with a key
each, none in 160 logins.

A router can also **refuse** the session: it answers SESSIONSTART with END (type `0xFF`, our session key) at
once, and again for every resend. Over MAC-WinBox that is how RouterOS refuses a session while it holds its
100 WinBox/Dude sessions — the MAC-layer form of the TCP reset in [findings-romon.md](findings-romon.md), "The
WinBox session limit" (7.25.3: with the 100 slots held over TCP every SESSIONSTART is ended within ~20 ms; with
one slot free the same open succeeds in 0.7 s). `StartSession`
stops at the first END (`SessionStartRefused`), and `WinboxMacM2Session` reports it as the session limit
(`WinboxSessionLimitException`), which `TikOpenRetry` retries after 1, 2 and 4 s. Over a RoMON agent the MAC
refusal is not followed by the reap on full slots that a TCP refusal triggers: the agent's dead relay links stood,
and every MAC-WinBox open was refused for at least 90 s (three opens of 30 s each).

The handshake that follows SESSIONSTART is synchronous. A cancelled WinBox open closes the carrier under it
(`WinboxCliClient.LoginAsync`, `WinboxNativeConnection.OpenChannel`), which ends whichever wait it is in, and the pause
between retries watches the token too: a cancel comes back within ~1 s wherever it lands, on all four WinBox
transports (`WinboxSessionLimitTest`, 7.25.3).

**An END does not cancel a login the router is still checking.** Between the client's EC-SRP5 proof and the router's
confirmation (~150 ms on 7.21.5 with a password, ~10 ms on 7.25.3 with an empty one) RouterOS takes an END and
answers it with its own END within ~15 ms, but that ends only the MAC-layer session. The login goes on and opens its
WinBox session, which `/user/active` then goes on listing (`via=winbox`, over ten minutes later too): an END resent 20, 500 or 2000 ms later
gets no answer and changes nothing. An END sent before the proof, or once the confirmation has come, leaves nothing.
On 7.21.5 ten of eleven cancels between those two packets left a session, so it is not a lost datagram either. So
`WinboxMacM2Session` holds the END of a close back while the proof is unanswered: at most 3 s, for a router that never
answers. Held back, 105 cancels swept across that window on the two routers left no session
(`WinboxMacCloseDuringLoginTests` has the order over loopback, `RomonRelayTest`'s cancelled opens the live one).
WinBox native over MAC shares the channel. A MAC-Telnet open does not look at the cancel before its login is over, so
it sends no END in that window.

It needs its own retry because it falls outside every other mechanism:

- it is **not** DATA, so it never enters the unacknowledged queue (§9.2), and
- that queue is inert until the first ACK arrives (`_haveAck`) — which is exactly the ACK SESSIONSTART
  is waiting for.

It is also the **only packet sent to the subnet broadcast**, making it the most likely to be dropped on
the way out; see the NIC-selection comment in `BaseConnect` for a measured case where every SESSIONSTART
left via a disconnected adapter and vanished.

On a healthy link this costs nothing: measured across five traced suite runs on 7.23.2, 76 of 76
SESSIONSTARTs were acknowledged, every one before a blind 80 ms wait would have elapsed.

> When timing this from a trace, remember the ACK is timestamped **when we read it**. A client that
> sleeps before reading will measure its own sleep, not the router's latency.

### 9.2 Unacknowledged packets are a queue, not a single slot

Because the counter is a cumulative byte offset (§1), acknowledgement is cumulative too — so a single
"last packet sent" slot is not enough once more than one request can be in flight (`WinboxNativeMac`;
see [winbox-m2-multiplexing-design.md](winbox-m2-multiplexing-design.md) §4.5). With A (offset 0–99)
and B (100–199) sent and A lost: the router receives B but cannot acknowledge **anything**, because
there is a hole in the stream, so its ACK stays at 0. The packet needing resend is A, and a single slot
holds only B. The session is then stuck for good, not merely slow.

- `SendCore` **appends** to the queue, never overwriting another unacknowledged packet.
- `NoteAck(counter)` discards everything with `End <= counter` (one ACK can retire several packets) and
  resets the retransmit budget — that budget belongs to the packet at the head, and the head has just
  changed. It runs under `SendGate`, because it is called from the receive side, which on a multiplexed
  channel is a different thread from the sender.
- `RetransmitIfUnacked` resends the **oldest** unacknowledged packet: with cumulative ACKs the hole is
  always at the front. With one request in flight this is the same packet a single slot would have held.
- The queue is bounded (`MaxUnackedTracked = 256`), so a caller writing into a dead session cannot grow
  it without limit.

**The rate limit applies to the head packet's own age**, not to elapsed idle time:
`RetransmitIfUnacked` requires the head to have been *unanswered* for `MinRetransmitIntervalMs`. An ACK
that covers less than the head means "not yet", not "lost" — and a check keyed on idle time alone
spends a retransmission on a packet that is still in flight, at the very start of every session.

All writes (`Send`, `SendAck`, `SendPong`, `RetransmitIfUnacked`) go through `SendGate`.

### 9.3 The two unrecoverable states are traced

A MAC session has exactly two dead ends. From either, every subsequent read fails on its own deadline,
far from the cause — so both are traced explicitly:

| State | Meaning | Trace line |
|---|---|---|
| inbound hole (`counter > _inCounter`) | we dropped a packet and re-ACKed the low-water mark; recovery is entirely up to the **router** resending | `HOLE counter=… expected=… missing=…` |
| retransmit budget spent | the router never took our bytes; the stream is blocked for good | `RETRANSMIT BUDGET SPENT end=… highestAck=…` |

`MacTelnetUdpClient.WaitForPromptSync` reports the elapsed time, the packet and character counts,
whether the nag was dismissed, and the tail of the screen — enough to tell "the router said nothing at
all" apart from "we are mid-negotiation and one packet went missing".

### 9.4 Every trace line carries its session tag

Every received packet is traced in one place — `MacLayerTransport.ReadDatagram`, which MAC-Telnet's loops and the
WinBox-MAC carrier both read through — and the RECV line carries the session key, so a trace can be split by `key=` and read one session at a time. This is not cosmetic:
untagged inbound lines get attributed to whichever session opened last, and a per-session reconstruction
of a **green** run then reports hundreds of stream holes that never happened.

### 9.6 A large response can come back short, and the stream cannot show it

Measured 2026-09-08 on 7.24, against a 1672-row `/ip firewall mangle` table (~330 KB over two queries).
Over `mactelnet` the same `LoadList` returned **413 rows** and reported success.

What the trace shows, reconstructed packet by packet from `mactelnet.udp`:

| | |
|---|---|
| accepted DATA packets | 165 of 378 — 53 dropped for a missing predecessor, 213 as duplicates |
| accepted stream | **contiguous**: every accepted packet started exactly at `_inCounter` |
| retransmits carrying new bytes we discarded | **zero** — the reassembly loses nothing |
| the response | ended at a real shell prompt, on the table's genuine last row |
| the content | one gap, 1258 rows, spliced mid-record at a packet boundary |

The splice reads `…passthrough=false;.id=` + `150);passthrough=fal` + `10.43.26.0/24_UP;…`, and it sits
between two packets whose counters join perfectly (61100 + 1450 = 62550).

**So the router's byte counter does not describe the content it sends.** Once a retransmission episode
starts, RouterOS discards a run of its own terminal output and carries on counting as if it had sent it.
The client receives a well-formed, prompt-terminated, counter-contiguous response with rows missing from
the middle, and there is nothing in the stream to detect it by. A 64 KiB → 1 MiB receive buffer does not
change it, and neither does sending one re-ACK per hole episode instead of one per packet — both measured.

Three layers deal with it, each covering what the one before cannot.

**Paging prevents it, and it is on by default here.** Reading the table in windows
(`ITikCliPagedReadConnection`, `:pick` + `from=` — see [findings-cli.md](findings-cli.md) §1) never gives the
router a backlog, so there is nothing for it to discard, and a table smaller than one page still costs a
single request. **A filtered read is windowed too** — its clause goes into the window's own `find`, so
prevention covers the large filtered read as well, which would otherwise reach the router as a single
command however big its answer. Measured on the same lab: `/ip firewall mangle` (1672 rows) and
`/queue/tree` (681) both read complete over MAC-Telnet, repeatedly, where neither completes as a single
command.

**The router's own count detects it, on every print.** The stream cannot show the loss, but the router can
say how many records it meant to send: every window ends with the number of ids it held, and every
single-command read — a menu with no `find`, or any read with paging off — with `#n=`, its
record count ([findings-cli.md](findings-cli.md) §1). The records read back must match. A window that came back short is
taken again with half the rows (see *A short window is halved* below); a single row, or a single-command read, is
refused with `TikConnectionResponseIncompleteException`. This is exact, and it is not specific to the MAC
layer: it runs on all five CLI transports.

**The packet-loss heuristic covers every other command.** An `add`, `set` or action has no count to check,
so for those the client judges the answer by its size and the shape of the packet loss. `AckData` counts
a gap only when it is **wider than one datagram** — sub-datagram gaps (4–528 B on this lab, the login-phase
packets) are ordinary loss the router refills exactly. `MacTelnetUdpClient` then refuses the response only
when it is **at least 32 KiB** (`MinimumCondemnedLength`) **and** that count is **above two**. The size floor is
what separates the cases (see *What decides it is the answer's size* below): the router loses output only past
about 70 KB of an answer, so a shorter answer that ends at a prompt is whole however many gaps it crossed, and the
floor is half the smallest short answer measured. Above it, a wide gap or two is recovered by retransmits,
whereas a sustained run of them is the state in which the router starts discarding output.
`MacTelnetConnection` skips the check for a print, which the count already checks exactly: the heuristic
condemns complete answers now and then — a 10-row slice tripped it while the paged read it belonged to returned
every row.

**The gap-count threshold is empirical, and not sharp.** The reads measured coming back short had 4,
29, 30 and 31 wide gaps. Complete answers have one wide gap routinely (judging on one condemned seven
sub-kilobyte responses, 265 to 671 characters, on one suite leg) and two under a loaded router: a 3.6 KB
read and an empty one on one leg, an `add` the router had executed (RouterOS 6.49.13), and 3 412- and
3 444-character answers whose exact length `TerminalFrameBoundaryTest` checks, under the parallel matrix.
Every complete answer condemned at a threshold of two had exactly two gaps, so the threshold is three: a
margin below the smallest short read. A spurious "retry it" costs one re-send; a missed short answer would
be silent, which is why the margin is not wider.

**The count is of datagrams arriving past a hole, not of holes.** `AckData` counts a packet whenever it lands
more than one datagram past the last byte held, and while one hole stays open every later datagram of the
answer does. One lost datagram early in a ~3.4 KB answer (three datagrams) therefore scores two or three:
measured under four parallel CLI legs, `TerminalFrameBoundaryTest` ×50 (1 881 answers) had one loss episode — a
68-byte datagram missing, then the next three arriving 1 518, 2 900 and 3 447 bytes past it — and that complete
3 444-character answer scored three. The gap count alone therefore cannot clear a complete answer whose early
datagram was lost; the size floor does.

**No count of the loss separates a short answer from a complete one.** Re-scored from wire traces
(`MacLayerLargeReadProbe` with `TIK4NET_LARGE_READ_PAGES=0,600,300`, CHR, 7.24), every large answer that lost a
datagram shows the same shape whether it came back whole or not: **one** loss episode, the router streaming its
full send window (23 200 bytes, 16 datagrams) past the hole, and the client refilling it one retransmit at a
time. The 13 short answers scored 35–47 arrivals past the hole and 25–36 distinct hole offsets; the 24 complete
300-row mangle windows of the same run, each checked by the router's count, scored up to 43 and 36. Counting
distinct offsets therefore scores a single loss as high as a backlog, and counting episodes scores every short
answer 1.

**What decides it is the answer's size.** Swept over page sizes 200–600 on both tables (250 windows, 227 of them
with a wide loss), no window below about 69 KB came back short, and above about 75 KB a window with a loss came back
short nearly every time:

| Window (intended bytes) | With a wide loss: whole | short or tail lost |
|---|---|---|
| up to 69 KB | 190 | 0 |
| 69–75 KB | 9 (mangle 640–1280 at 69.5–70.2 KB; queue tree 0–240 at 74.6 KB, twice) | 4 (one mangle window at 69.5 KB lost its `#w=` tail; queue tree 0–240 once; mangle 0–360 twice) |
| over 75 KB | 0 | 23, plus two timeouts |

The short ones broke off after 68–88 KB had arrived, whatever their full size. So the router can carry about
70 KB of an answer through a loss episode, and loses output only beyond that. The windows with no loss came back whole
at any size measured, up to 186 KB. The same sweep (page sizes 200–600, three reads each) on the other two lab
routers puts the boundary in the same place:

| Router | Smallest short answer | Largest whole answer after a loss | Windows (with a loss) |
|---|---|---|---|
| CHR, 7.24 | 69.5 KB | 74.6 KB | 250 (227) |
| CHR2, 6.49.13 (the CHR's tables) | 70.8 KB; timeouts from about 65 KB | 86.5 KB | 304 (31) |
| CHR3, 7.21.5 (1 700 + 700 seeded rows) | 74.2 KB | 77.5 KB | 90 (85) |

On RouterOS 6 the large windows mostly stall rather than come back short, and the stall ends in a receive timeout,
which is refused like a short answer. On every router no answer under about 69 KB came back short.
RouterOS 7.25.3 did not lose output at all: `MacLayerLargeReadProbe` at pages 600, 300 and 100 (36 reads, 2026-12-31,
part of them with one datagram in 60 dropped in the client) read windows of ~200 KB whole across dozens of wide gaps. A 3.4 KB answer
that crossed three wide gaps is twenty times below that, and the 32 KiB floor lets it through.

A monitor's answer grows with its count, because the terminal redraws the whole table for every sample: `/ping` with 20
echoes is about 66 KB, 3.3 KB an echo (7.25.3). So ten echoes or more are over the floor, and a run that loses datagrams
under load is refused; 12 such pings on an idle router all came back.

**A short window is halved.** The page size counts rows, and what decides the loss is bytes: 100 rows of a `/log` that
holds a terminal upload (about 1 kB a row) are 75–108 KB, and the same rows are as long the next time. So
`CliPagedReader` takes a short window again with half the rows it held, down to one, and keeps the smaller size for the
rest of that read. Short means fewer rows than the router counted, a missing `#w=` or `#n=`, or a record the parser
refuses because it was cut. On 7.21.5 with 150 such rows in the log, the read of the whole log over MAC-Telnet was
refused 4 of 4 times without this and came back whole 4 of 4 with it, each after one step from 100 rows to 50 (two of
each four with one datagram in 60 dropped in the client; `ALogOfLongRowsIsRead`). A window that times out is not halved: that ends the
read.

**RouterOS 6 drops output at 64 KiB.** 6.49.21 holds 64 KiB of unsent terminal output, and what does not fit is dropped
piece by piece. A 1 kB value goes whole and the short pieces around it stay, so a `/log` row arrives as
`.id=*f780;message=;time=…`; a longer value is cut: a 30 000-character script `source` came back as 20 476. Measured over
traced reads (2026-12-31), an answer that lost something ends in one of three ways:

| End of the answer | Bytes received, echo included |
|---|---|
| breaks off inside a row or before `#w=`, no prompt | 65 530–65 536 |
| `#n=` and `#w=` whole and equal, values blank or cut, no prompt | 65 519–68 859 |
| `#n=` and `#w=` whole and equal, values blank or cut, prompt | 62 839 and up |

Without a prompt the router waits for a key; a Ctrl-C brings the prompt and nothing else. The row count sees none of the
last two. The same reads over Telnet, WinBox CLI and WinBox CLI over MAC came back whole at up to 102 KB.

**The echo shares the 64 KiB.** RouterOS 6 repaints the prompt and the line so far after every typed character, so the echo
grows with the square of the command: 17 KB for a plain window, 44 KB with an 80-character filter, 73 KB with 160. One row
with a 30 000-character value was therefore cut behind an 80-character filter and whole without it. What this client has
acknowledged is out of the buffer, so on such a router the line is typed first, in pieces of at most about 32 KB of echo,
and Enter only once the echo is in (`MacTelnetUdpClient.TypeLineAsync`). The answer then has the whole 64 KiB: the same
read came back whole 12 of 12 with filters up to 200 characters, 118 KB with the echo, in 0.5–2.6 s.

Typing costs what the echo costs, 50–100 KB/s: a write of 600 characters takes 3 s, one of 1000 about 18 s. Typed in one go, the
latter overflowed the buffer with its echo alone, and the write reported a timeout although the router had stored the row.

What is left is an answer that is itself too large:

- A window whose output has started and then stays silent for 3 s is interrupted and refused, whatever its counts say
  (`CliPromptSettle.Outcome.Stalled`, on every CLI transport).
- A MAC-Telnet answer of 60 KiB or more after Enter is refused on a router that repaints its echo per character
  (`MacTelnetUdpClient.ThrowIfValuesMayBeDropped`): a window, a single row and any other command alike. A monitor is
  not: `/tool torch` for 4 s prints 77-95 KB, a frame at a time, and the buffer never holds more than one.

`CliPagedReader` takes a refused window again with half the rows it held. A single row over 60 KiB is refused with
`TikConnectionResponseIncompleteException`; it needs another transport.

Paging also settles throughput for reads. A single command of this size moves 7–15 KB/s, because the loss
episodes it provokes are recovered by backlog replay, and it cannot finish inside the 30 s receive deadline.
In windows the same tables read in a few seconds (`MacLayerLargeReadProbe`, three reads each, 7.24):

| | `/queue/tree`, 681 rows (detail + stats) | `/ip firewall mangle`, 1672 rows |
|---|---|---|
| `MacTelnet` | 2.8–3.0 s | 7.2–7.4 s |
| `WinboxCliMac` | 3.8–3.9 s | 8.7–8.8 s |

The mangle read is roughly 45 KB/s. Holding out-of-order packets in a reorder buffer, so recovery costs one
retransmit instead of a backlog replay, remains the untried candidate for everything a window does not
cover — a single large answer to a command that is not a read.

**The echo of the command counts too.** RouterOS 6 repaints the whole typed line after every character, so
the echo of a command grows with the square of its length. The terminal user name carries `+c`, as every PTY
login's does (§4: merged into a caller's options group; the EC-SRP5 exchange keeps the account name): without it the repaint is coloured, ~65 KB for one
180-character window command on 6.49.13, and under that volume the router re-sent packets already acknowledged
and then stopped mid-echo — 21 of 425 reads of a one-session entity sweep waited out the 30 s deadline at
17–24 KB. With `+c` the same echo is ~19 KB and the sweep had none
([findings-routeros-6.md](findings-routeros-6.md), problem 7). RouterOS 7 echoes a typed line once.

## 10. Router-side prerequisites

- `/tool mac-server set allowed-interface-list=all` (or a specific allowed interface) — otherwise
  MAC-Telnet does not respond.
- MNDP (UDP 5678) enabled, unless the `RouterMac` override is used.
- Hyper-V: SESSIONSTART goes to the **subnet broadcast** (`192.168.x.255`), not `255.255.255.255`;
  DATA and ACK go to the router's **unicast** IP. Prefer a NIC on the same subnet — a MAC transport that
  is dead while IP transports work is usually broadcast leaving the wrong adapter.

## 11. Tests

`tik4net.unittests/MacTelnet/MacLayerRetransmitTests.cs` covers the reliability rules over loopback UDP
with no router: the stream hole, partial ACK, exhausted budget, and concurrent send/ACK cases. These
cannot be reproduced against a live router, which does not drop packets on demand, so this is their only
coverage.

## Settled questions — do not re-investigate

- **A previous session holding the local UDP port 20561.** It cannot happen: we bind to an **ephemeral**
  local port (`Bind(new IPEndPoint(nic.LocalIp, 0))`, plus `ReuseAddress`). 20561 is the *router's* port,
  never ours; consecutive sessions show `local=…:49931`, `local=…:49932`. Two MAC sessions never contend
  for a local endpoint.
