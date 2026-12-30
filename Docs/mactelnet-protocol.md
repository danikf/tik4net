# The MAC layer (MAC-Telnet, WinBox over MAC) and the WinBox wire format

> Wire-protocol reference: the MAC layer shared by `MacTelnet`, `WinboxCliMac` and `WinboxNativeMac`, and the
> WinBox M2 framing that every WinBox transport uses. For how the transports behave in practice — reliability,
> retransmission, login refusals — see [findings-mactelnet.md](findings-mactelnet.md) and
> [findings-winbox.md](findings-winbox.md).

---

## Sources

| Source | Description | License |
|---|---|---|
| [haakonnessjoen/MAC-Telnet](https://github.com/haakonnessjoen/MAC-Telnet) | Reference C implementation, 473★ | GPL-2.0 |
| [KCTech-Lab/KC.MacTelnet](https://github.com/KCTech-Lab/KC.MacTelnet) | Pure .NET 10 implementation, February 2026 | Non-commercial |
| [kctech.dk/notes/mactelnet](https://www.kctech.dk/notes/mactelnet) | Author's blog about the KC.MacTelnet implementation | — |
| [salsa.debian.org/debian/mactelnet](https://salsa.debian.org/debian/mactelnet) | Debian `mactelnet` package | GPL-2.0 |
| [TragicWarrior/libvterm](https://github.com/TragicWarrior/libvterm) | VT100 emulator (C) | MIT |

---

## Protocol overview

MACTelnet is a proprietary MikroTik protocol for terminal access over **Layer 2 (MAC address)**,
without requiring IP connectivity. Key use case: recovery and bootstrap of a router that has no
IP address assigned.

- **Transport:** UDP broadcast, port **20561** (see [UDP communication](#udp-communication--details))
- **Max packet size:** 1500 bytes, headers included. The router does not take a fragmented datagram: a DATA packet beyond
  one frame is never acknowledged (7.25.3 and 7.21.5). DATA is a byte stream, so a longer message goes out as several
  packets, each with the counter it continues at; tik4net cuts at 1400 bytes of payload (`MacLayerTransport.Send`).
- **Encryption:** the login is EC-SRP5 (MD5 before 6.43), so the password never travels; the console session
  after it is **in clear**. WinBox over the same layer is encrypted end to end
  ([WinBox over the MAC layer](#winbox-over-the-mac-layer)).

---

## Packet header structure (22 bytes)

```
Offset  Length Description
──────────────────────────────────────────────────────────────────
 [0]      1    Protocol version = 1
 [1]      1    Packet type (see enum below)
 [2–7]    6    Source MAC address
 [8–13]   6    Destination MAC address
[14–15]   2    Session key (client) / Client type (server)  ← SWAPPED depending on direction!
[16–17]   2    Client type (client) / Session key (server)
[18–21]   4    Counter (big-endian uint32)
```

**Important:** the position of session key and client type differs by direction:
- client → server: `[14–15] = session_key`, `[16–17] = 0x0015`
- server → client: `[14–15] = 0x0015`, `[16–17] = session_key`

**Packet types:**

| Value | Name | Description |
|---|---|---|
| 0 | `SESSIONSTART` | Starts the session (client sends it first) |
| 1 | `DATA` | Data packet (carries control packets or raw terminal data) |
| 2 | `ACK` | Acknowledgment |
| 4 | `PING` | Keepalive ping |
| 5 | `PONG` | Ping response |
| 255 | `END` | Session termination |

**`END` is not a courtesy — it is the only way to close a session.** UDP has no FIN — if the client
just closes the socket, the router never finds out and **keeps the login alive**. Measured on 7.23.2:
six WinBox-native-over-MAC connections opened and closed without `END` left six
`winbox` rows in `/user/active`, which were still there after 15 s and only disappeared after roughly
a minute and a half; the TCP sibling (`WinboxNative`) left none, because there the router gets told
via FIN. Every MAC-layer transport therefore must send `END` on close —
`MacTelnetUdpClient.TryCloseSession` and `WinboxMacM2Session.OnDisposing` both do this (for terminal
modes, only after `/quit`).

---

## Control packets (inside DATA packets)

DATA packets can carry a sequence of **control packets** or **raw terminal data**.

**Detection:** a control packet starts with the magic bytes `56 34 12 FF`.

**Structure of a single control packet:**
```
Offset  Length Description
─────────────────────────────
[0–3]    4    Magic: 0x56, 0x34, 0x12, 0xFF
[4]      1    Control packet type (see enum below)
[5–8]    4    Data length (big-endian uint32)
[9+]     n    Data
```

**Control packet types:**

| Value | Name | Data |
|---|---|---|
| 0 | `BEGINAUTH` | empty |
| 1 | `PASSSALT` | see auth flow |
| 2 | `PASSWORD` | response hash (17 or 32 bytes) |
| 3 | `USERNAME` | string |
| 4 | `TERM_TYPE` | string (e.g. `"xterm"`) |
| 5 | `TERM_WIDTH` | uint16 little-endian |
| 6 | `TERM_HEIGHT` | uint16 little-endian |
| 7 | `PACKET_ERROR` | error code |
| 9 | `END_AUTH` | empty (authentication complete) |

Raw terminal data (no magic) is present whenever a DATA packet's content does not start with the
magic bytes.

---

## Auth flow — EC-SRP (RouterOS ≥ 6.43, default)

```
Client → SESSIONSTART
         (type=0, counter=0, no data)

Client → DATA[ BEGINAUTH + PASSSALT ]
         PASSSALT data = username + "\0" + client_pubkey_x[32] + client_parity[1]
         (total: len(username)+1+33 bytes)

Server → DATA[ PASSSALT ]
         PASSSALT data = server_pubkey_x[32] + server_parity[1] + salt[16]
         (total: 49 bytes)

Client  computes the EC-SRP confirmation (see below)

Client → DATA[ PASSWORD(confirm[32]) + USERNAME + TERM_TYPE + TERM_WIDTH + TERM_HEIGHT ]

Server → DATA[ END_AUTH ]
         ↓ from this point on, raw VT100 terminal data flows
```

**EC-SRP math (Curve25519 in Weierstrass form):**

Algorithm (identical to the C implementation `mtwei.*`):

1. Client generates a random 32-byte private key `a`
2. Client computes the public key: `A = a*G` (on Curve25519 in Weierstrass form)
3. Server sends its public key `B` and `salt`
4. `validator = SHA256(salt || SHA256(username + ":" + password))`
5. `validator_point = redp1(gen_pubkey(validator).x, parity=1)`
6. `server_point = lift_x(server_x, server_parity)`
7. `sum = server_point + validator_point`
8. `h = SHA256(client_x || server_x)`
9. `vh = (validator_priv * h + a) mod r`  (where `r` is the group order)
10. `z = vh * sum`
11. `Cc = SHA256(h || z.x_montgomery)` — this is `confirm`

**Curve:** Curve25519 (`p = 2^255 - 19`), but the computations happen in Weierstrass form with a
conversion step.

---

## Auth flow — Legacy MD5 (RouterOS < 6.43)

```
Client → SESSIONSTART

Client → DATA[ BEGINAUTH ]
         (no PASSSALT with a public key)

Server → DATA[ PASSSALT(salt[16]) ]
         (only 16 bytes — this is how it's told apart from EC-SRP: PASSSALT payload length)

Client  computes: hashdata = [0x00] + password + salt
         password_hash = MD5(hashdata)
         response = [0x00] + password_hash  (17 bytes total)

Client → DATA[ PASSWORD(response[17]) + USERNAME + TERM_TYPE + TERM_WIDTH + TERM_HEIGHT ]

Server → DATA[ END_AUTH ]
```

**Detecting the auth version:** by the length of the `PASSSALT` payload:
- 16 bytes → legacy MD5
- 49 bytes → EC-SRP

---

## UDP communication — details

- **Source port:** any — the reference C client picks one in 1024–2047, tik4net binds an ephemeral port.
  20561 is only the router's port.
- **Destination port:** always 20561
- **Destination IP:** subnet broadcast. The protocol allows a client to latch onto the IP the
  server's first reply came from and continue unicast, but **RouterOS does not offer one**:
  measured on 7.23.2, every reply arrives with source `0.0.0.0:20561`, on a router that has an
  IP address as much as on one that has none. A client that knows the router's IP by other means
  (it was told one) can address it directly — the server accepts unicast it never advertised —
  and a client that does not stays on broadcast for the whole session.
- **Idle:** the router sends `PING`, which the client answers with `PONG` echoing its counter. RouterOS logs
  an idle MAC console out after ~30 s of no traffic in either direction; traffic the client originates
  itself does not extend the session (see [findings-winbox.md](findings-winbox.md) §18).
- **Retry:** an unacknowledged DATA packet is resent. The reference C client backs off
  `[15, 20, 30, 50, 90, 170, 330, 660, 1000]` ms; tik4net resends the oldest unacknowledged packet at most every
  400 ms, up to 8 times ([findings-mactelnet.md](findings-mactelnet.md) §9).

**Counter:** a cumulative **byte offset** into each direction's stream, not a packet number. A DATA packet
carries the offset of its first byte; its ACK carries the offset **past** it — `counter + payload length`.
Acknowledging the bare counter makes the router retransmit the packet indefinitely
([findings-mactelnet.md](findings-mactelnet.md) §1).

**Duplicate detection:** the receiver ignores packets with a counter below the offset it has already
consumed (except on wrap-around), but still acknowledges them.

---

## After the login: the console

After `END_AUTH` the server sends raw **VT100/xterm** output. How tik4net negotiates the terminal size,
acknowledges and de-duplicates that stream and turns it into rows is in
[findings-mactelnet.md](findings-mactelnet.md) and [findings-cli.md](findings-cli.md).

---

## WinBox over the MAC layer

The same MAC layer also carries WinBox (`WinboxCliMac`, `WinboxNativeMac`). The router serves it from a separate
service, `/tool mac-server mac-winbox`.

| | MAC-Telnet | WinBox over MAC |
|---|---|---|
| **Transport** | UDP 20561 | UDP 20561 |
| **Client type** | `0x0015` | `0x0f90` |
| **Login** | control packets (`BEGINAUTH`/`PASSSALT`/`PASSWORD`) | the WinBox EC-SRP5 handshake frames (below), as DATA payload |
| **After the login** | raw VT100, in clear | encrypted M2 frames (below), as DATA payload |

The MAC layer underneath is the one described above — header, counter, ACK, `END` — unchanged. On top of it
WinBox carries exactly what it carries over TCP 8291: the same length-prefixed handshake, the same chunked and
encrypted frames, byte-for-byte the same M2 messages. Session-level behaviour is in
[findings-winbox.md](findings-winbox.md) §8–§9.

**Firewall note:** blocking UDP 20561 in the IP firewall does **not** block either service — the packets travel
as layer-2 broadcast, so IP rules never see them. Use a bridge filter, or restrict `allowed-interface-list` on
`/tool mac-server` and `/tool mac-server mac-winbox`.

---

## The WinBox wire format (M2)

Shared by every WinBox transport, TCP and MAC alike. Field-level semantics of the native CRUD protocol
(handlers, commands, record keys, error codes) are in [winbox-native-m2-protocol.md](winbox-native-m2-protocol.md);
the catalog that maps a RouterOS menu to a handler is in [jg-catalog-format.md](jg-catalog-format.md).

**Sources.** MikroTik publishes no specification; the format is known from reverse engineering and from
MikroTik's own webfig JavaScript:

| Project | Language | Scope |
|---|---|---|
| [subixonfire/winbox-terminal-protocol](https://github.com/subixonfire/winbox-terminal-protocol) | Python | EC-SRP5 and MD5 login, stream keys, M2 serialization, the `mepty` terminal (MIT) |
| [tenable/routeros – common/](https://github.com/tenable/routeros/tree/master/common) | C++ | `WinboxMessage` serialization + `WinboxSession` (archived 2024) |
| [vulncheck-oss/go-exploit – mikrotik](https://pkg.go.dev/github.com/vulncheck-oss/go-exploit/protocol/mikrotik) | Go | M2 message types, WinBox and WebFig sessions |
| [Cisco-Talos/Winbox_Protocol_Dissector](https://github.com/Cisco-Talos/Winbox_Protocol_Dissector) | Lua (Wireshark) | M2 decoder, all field types |
| [MarginResearch/mikrotik_authentication](https://github.com/MarginResearch/mikrotik_authentication) | Python | EC-SRP5, WinBox and MAC-Telnet clients |
| [Margin Research – Pulling MikroTik into the Limelight](https://margin.re/2022/06/pulling-mikrotik-into-the-limelight/) | blog | M2, the handler routing system |
| [Tenable – Make It Rain with MikroTik](https://medium.com/tenable-techblog/make-it-rain-with-mikrotik-c90705459bc6) | blog | `WinboxMessage` routing, system keys, the mproxy file handler |

### Authentication (EC-SRP5, RouterOS ≥ 6.43)

Happens **before** the M2 layer, as a binary handshake (not wrapped in M2) — straight on the TCP socket, or as
the payload of MAC-layer DATA packets for WinBox over MAC. A router too old for EC-SRP5 stays silent or answers with
the wrong tag; tik4net then falls back to the legacy login below only when the caller opts in, and only for
WinBox native over TCP ([findings-winbox.md](findings-winbox.md) §6).

```
Client → [len 1B][0x06][username\0][pubkey_x 32B][parity 1B]
Server → [len 1B][0x06][srv_pubkey_x 32B][srv_parity 1B][salt 16B]
Client → [len 1B][0x06][client_confirmation 32B  (SHA256)]
Server → [len 1B][0x06][server_confirmation 32B  (SHA256)]
```

**Key derivation** (after successful auth, from the shared secret `z`):
```python
magic_send    = b"On the client side, this is the send key; on the server side, it is the receive key."
magic_receive = b"On the client side, this is the receive key; on the server side, it is the send key."

txEnc = SHA1(z + b'\x00'*40 + magic_send    + b'\xf2'*40)[:16]  # send AES key (base)
rxEnc = SHA1(z + b'\x00'*40 + magic_receive + b'\xf2'*40)[:16]  # recv AES key (base)
# Final keys via HKDF (custom, 2 iterations of HMAC-SHA1):
send_aes_key, send_hmac_key     = HKDF(txEnc)[:16], HKDF(txEnc)[16:32]
receive_aes_key, receive_hmac_key = HKDF(rxEnc)[:16], HKDF(rxEnc)[16:32]
```

### Authentication (Legacy MD5, RouterOS < 6.43)

Happens directly over **unencrypted M2 messages** (tag 0x01), and the session after it stays in clear; no
terminal can be opened on it. Flow:
1. M2 `SYS_TO=[2,2]`, `SYS_CMD=7`, `key_1="list"` → obtain `SESSION_ID`
2. M2 `SYS_TO=[2,2]`, `SYS_CMD=5`, `SESSION_ID` → setup challenge
3. M2 `SYS_TO=[13,4]`, `SYS_CMD=4` → obtain salt (`key_9`, raw 16B)
4. M2 `SYS_TO=[13,4]`, `SYS_CMD=1`, `key_1=user`, `key_9=salt`, `key_10=\x00+MD5(\x00+password+salt)` → login

---

### Frame format (chunk-based, same for both encrypted and plain)

```
Chunk: [chunk_len 1B][tag 1B][payload: chunk_len bytes]

First chunk: tag = 0x06 (enc) or 0x01 (plain), chunk_len = payload length
Continuation:  tag = 0xFF, chunk_len = 0xFF (255B, continues) or < 0xFF (last)
```

An encrypted frame also ends once its declared length (`enc_length + 18`, below) has arrived: the router
sends no zero-length last chunk after a frame that is an exact multiple of 255 bytes
([findings-winbox.md](findings-winbox.md) §21).

**Assembled payload (encrypted, tag 0x06):**
```
[enc_length 2B big-endian][IV 16B][ciphertext]
```

**Assembled payload (unencrypted, tag 0x01):**
```
[body_length 2B big-endian][M2 message body]
```

**Encrypt (client→server), MAC-then-Encrypt:**
1. `hmac = HMAC-SHA1(send_hmac_key, plaintext)` → 20 bytes
2. `pad_byte = 0x0F - ((len(plaintext+hmac)) % 0x10)`
3. Append `(pad_byte + 1)` bytes of value `pad_byte` (note: NOT PKCS7 — a custom scheme; the result
   is always block-aligned and no byte exceeds `0x0F`)
4. `ciphertext = AES-128-CBC(send_aes_key, random_IV, plaintext + hmac + padding)`

**Decrypt (server→client):** the reverse with the receive keys — AES-128-CBC with `receive_aes_key`, strip the
padding, then check the trailing 20 bytes against `HMAC-SHA1(receive_hmac_key, plaintext)`. RouterOS HMACs every
frame this way: measured on 7.25, 7.21.5 and 6.49.21, over TCP and over the MAC layer, with no mismatch in tens of
thousands of frames. A frame whose HMAC does not match is refused (a broken stream on TCP, a dropped frame on MAC).

---

### M2 message — TLV format

Every M2 message starts with the magic `4D 32` ("M2"), followed by TLV records:

```
TLV record: [key_low 1B][key_high 1B][namespace 1B][type 1B][value...]
full_key = (namespace << 16) | (key_high << 8) | key_low
```

**Namespaces:**

| Namespace | Hex | Purpose |
|---|---|---|
| System | `0xFF` | Routing, commands, request IDs, error codes |
| Generic | `0xFE` | Record id / session id, record lists, the generic CRUD commands — see [winbox-native-m2-protocol.md](winbox-native-m2-protocol.md) |
| User | `0x00` | Handler-specific data (terminal, parameters) |

**Data types:**

| Type | Hex | Data size | Note |
|---|---|---|---|
| bool_false | `0x00` | 0 B | False value |
| bool_true | `0x01` | 0 B | True value |
| u32 | `0x08` | 4 B LE | |
| u8 | `0x09` | 1 B | |
| u64 | `0x10` | 8 B LE | |
| string_l | `0x20` | 2B LE len + data | length > 255 |
| string_s | `0x21` | 1B len + data | length ≤ 255 |
| raw_l | `0x30` | 2B LE len + data | length > 255 |
| raw_s | `0x31` | 1B len + data | length ≤ 255 |
| msg_l | `0x28` | 2B LE len + "M2"+data | nested M2 |
| msg_s | `0x29` | 1B len + "M2"+data | nested M2, length ≤ 255 |
| u32_array | `0x88` | 2B LE count + count×4B LE | |
| str_array | `0xA0` | 2B LE count + (2B LE len + data)× | |
| msg_array | `0xA8` | 2B LE count + (2B LE len + data)× | |

**System keys:**

| Key | full_key | Type | Description |
|---|---|---|---|
| SYS_TO | `0xFF0001` | u32_array | Target handler path, e.g. `[76]` or `[13,4]` |
| SYS_FROM | `0xFF0002` | u32_array | Source handler path, e.g. `[0, src_id]` |
| SYS_REQUEST | `0xFF0005` | bool | True = a reply is expected |
| SYS_REQID | `0xFF0006` | u8/u32 | Request/response correlation |
| SYS_CMD | `0xFF0007` | u8/u32 | Operation code |
| SYS_ERRNO | `0xFF0008` | u8/u32 | Error code (absent or 0 = OK) |
| SYS_ERRSTR | `0xFF0009` | string | Error text, optional |
| SESSION_ID | `0xFE0001` | u8/u32 | Session or file handle — u8 up to 255, u32 above ([findings-winbox.md](findings-winbox.md) §1) |

The authoritative list, with each constant's encoding, is `tik4net/Winbox/WinboxM2Protocol.cs`
([findings-winbox.md](findings-winbox.md) §11).

---

### Handlers used by the login, the terminal and the catalog

| Handler path | Name | Commands |
|---|---|---|
| `[13, 4]` | system info | `7` read version/board/identity; legacy login: `4` salt, `1` login |
| `[76]` | mepty (terminal PTY) | `0x0A0065` open a terminal, `0x0A0067` data, `0x0A0066` close |
| `[2, 2]` | mproxy (file proxy) | `7` open a file under `/home/web/webfig/`, `4` read a chunk, `5` legacy-login setup; `1` create, `2` write, `3` open for reading and `5` cancel a file of `/file` |

Every other handler and command — the whole configuration tree — is named by the router's own `.jg`
catalog, which tik4net downloads at open: [jg-catalog-format.md](jg-catalog-format.md),
[findings-winbox-catalog.md](findings-winbox-catalog.md), [winbox-native-m2-protocol.md](winbox-native-m2-protocol.md).

---

### Terminal session flow (mepty)

```
1. M2: SYS_TO=[13,4], SYS_CMD=7          → capabilities, learn src_id
2. M2: SYS_TO=[76], SYS_CMD=0x0A0065     → meptyLogin (cols, rows, password, term="vt102")
   Response: SESSION_ID from [76]
3. M2: SYS_TO=[76], SYS_CMD=0x0A0067     → ready signal (key_3=0, no key_2)
4. Server → M2: SYS_FROM=[76], key_2=<VT102 bytes>   → terminal output
5. Client → M2: SYS_TO=[76], SYS_CMD=0x0A0067, key_2=<keystroke>, key_3=<bytes received so far>
6. Client pulls more output: meptyData with no key_2, key_3=<bytes received so far>
7. Either side ends it: SYS_CMD=0x0A0066
```

`key_3` on meptyData is a cumulative acknowledgement of terminal-output **bytes** the client has received, not
a message counter; the router keeps at most ~8 KB unacknowledged
([findings-mepty-byte-ack.md](findings-mepty-byte-ack.md)). On meptyLogin the same key is the column count.

---

### Byte-level example: Initial Request

```
4d 32                           -- M2 header
01 00 ff 88 02 00               -- SYS_TO: u32_array[2]
  0d 00 00 00 04 00 00 00       --   = [13, 4]
02 00 ff 88 02 00               -- SYS_FROM: u32_array[2]
  00 00 00 00 01 00 00 00       --   = [0, 1]
05 00 ff 01                     -- SYS_REQUEST: bool true
06 00 ff 09 00                  -- SYS_REQID: u8 = 0
07 00 ff 09 07                  -- SYS_CMD: u8 = 7
```

### Byte-level example: Keystroke 't' (meptyData)

```
4d 32
01 00 ff 88 01 00 4c 00 00 00  -- SYS_TO = [76]
02 00 ff 88 02 00 00 00 00 00 ad 01 00 00  -- SYS_FROM = [0, 429]
03 00 00 08 98 02 00 00        -- key_3 (user): u32 = 664
01 00 fe 09 1c                 -- SESSION_ID: u8 = 28
07 00 ff 08 67 00 0a 00        -- SYS_CMD: u32 = 0x0A0067
02 00 00 31 01 74              -- key_2 (user): raw_s, len=1, data=0x74='t'
```

---
