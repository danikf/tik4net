# WinBox `.jg` catalog — how it is fetched

How the WinBox native transports obtain the router's `.jg` plugin catalog over the M2 channel. What the
catalog contains is in [jg-catalog-format.md](jg-catalog-format.md); how it differs between RouterOS versions,
and what it says about entity defaults and applicability, is in
[winbox-native-m2-protocol.md](winbox-native-m2-protocol.md) §34.

Code: `tik4net/Winbox/WinboxJgCatalog.Load.cs`, `WinboxMproxyClient.cs`, `WinboxPluginList.cs`. Live coverage:
`WinboxJgFetchTest`.

---

## 1. The file proxy: mproxy `[2,2]`

The catalog travels through the mproxy file handler `[2,2]`, on the authenticated, encrypted session — the same
one every native call uses, over TCP or the MAC layer.

| Command | What it does |
|---|---|
| `7` | open a static file under `/home/web/webfig/` by name (user key 1); the reply carries a file handle |
| `4` | read the next chunk of an open handle (user key 2 = maximum bytes, 32768); a short or empty chunk is the end |
| `1`, `2`, `3`, `5` | the user's own files (`/file`): create, write, open for reading, cancel — [winbox-native-m2-protocol.md](winbox-native-m2-protocol.md) §25.8 |

The handle is a `SESSION_ID` (`0xFE0001`) and can exceed 255, so it must go back as u32 above that: encoded as u8 it
is truncated, the read targets another handle and comes back empty ([findings-winbox.md](findings-winbox.md) §1).

## 2. The plugin list

`open "list"` + reads returns one line per plugin the router serves:

```
{ crc: 164562873, size: 1149, name: "advtool.jg", unique: "advtool-fc1932f6809e.jg", version: "6.39.3" }
```

The set depends on the installed packages (7.21.4 serves 18 plugins, `container`, `iot`, `userman5` and `dude`
among them), so it is always fetched — about 2 KB, one round trip — and never hard-coded.

## 3. A plugin: the `unique` name, gzip-compressed

The file on disk is **`<unique>.gz`** — the version-stamped `unique` name from the list plus `.gz`, e.g.
`roteros-33a7039ff432.jg.gz`. Its content is gzip (magic `1F 8B`); unpacked it is the plain-text JS object literal
described in [jg-catalog-format.md](jg-catalog-format.md).

**The stable `name` is a trap.** mproxy opens `roteros.jg.gz` and even reports the right size, but the read never
answers and takes the whole M2 channel down with it, so every later plugin fails too. Only the `unique` name is
read. (Over HTTP webfig the plain name works; see [jg-catalog-format.md](jg-catalog-format.md).)

## 4. Caching and failure

- Plugin **bodies** are cached on disk under their `unique` name, so a cached body is exactly that version's; an
  upgraded router advertises new `unique` names and they are fetched afresh. A parsed catalog is shared in
  memory between connections that see the same plugin set.
- The plugin **list** is remembered per router (host or MAC). When a live `list` fails, the remembered set is
  used — its bodies are already cached, so no mproxy traffic is needed.
- `roteros.jg` is fetched first: every router serves it, it holds the core windows, and it is the largest.
- A channel that stops answering during the fetch does not recover — not even for a 26-byte `list` — while a new
  connection to the same router works at once. The fetch stops there, and the open is retried on a new
  connection; the plugins fetched before the stop are cached, so the retry starts from disk and gets further.
- No list and none remembered, no plugin that parses, or a channel that stopped and kept stopping through the
  retries fails the open with `TikConnectionLoginException` rather than opening on the built-in seed table, which
  would answer plausible wrong data.

## 5. Not used

- `/nova/etc/loader/system.x3` (and a `*.x3` per package) map RouterOS binaries to handler ids inside the router.
  It is internal to RouterOS process spawning, not served to WinBox, and not needed: the `.jg` catalog names the
  handler of every window.
- Before the CVE-2018-14847 fix, mproxy opened files without authentication and with path traversal
  (Tenable, "Make It Rain with MikroTik"). On every router tik4net supports, the catalog is read only after login.
