---
name: chr-test-router-init
description: >
  Initialize or re-provision the virtual CHR MikroTik test router that the tik4net integration suite
  runs against, bringing a bare router up to the state the suite assumes. Use when the test router was
  reset, restored, netinstalled or recreated in HyperV; when the user says it is "fresh", "clean",
  "back to defaults", or that they had to reset its password; when the router needs its full package
  set, NTP and timezone, or its RouterOS services turned on; when API-SSL or REST-SSL fail because
  there is no certificate; when the router's IP, MAC or identity no longer match App.config; when an
  MNDP scan is needed to work out which MikroTik on the segment is the test box; or when checking that
  the RouterOS version promised in README and the wiki still matches the live router. Covers MNDP
  discovery and coordinate reconciliation, the package set, NTP and timezone, every service the
  transports need, self-signed certificates for api-ssl and www-ssl, a fallback recovery account, an
  11-transport smoke matrix, and the docs/version reconciliation. This skill sets up the ROUTER — for
  installing the tik4net MCP server, use tik4net-mcp-install instead.
---

# CHR test-router initialization (tik4net)

Brings a **freshly restored CHR** back to the state the integration suite assumes. Runs top to bottom;
every step ends in a live verification, not just a "command accepted".

> **Router coordinates are read from `tik4net.integrationtests/App.config`** — that file is the single
> source of truth (`host`, `user`, `pass`, `routerMac`). Never hardcode an IP, MAC or credential in
> this skill or in a command; read the current values from `App.config` at the start of the run and
> keep them in shell variables for the session:
>
> ```bash
> # from tik4net.integrationtests/App.config
> ROUTER_HOST=…   ROUTER_USER=…   ROUTER_PASS=…   ROUTER_MAC=…
> ```

All router calls go through the **tik4net MCP** (`mikrotik_call`) — see the `mikrotik` skill. Using our
own library to provision the router is deliberate: it smoke-tests the transports as a side effect.

---

## Step 0a — Check the VM's vCPU count before anything else

Ask the maintainer what the CHR VM is given, and if it is wide, say so: **2 vCPUs, not 16.**

A 16-vCPU CHR on a laptop host wedged large API reads about once every six to eight, for weeks, in a
way that looked exactly like a router that stops answering — sentences arriving and then nothing for
30 s, on a session the router was still executing writes for. Two vCPUs cleared it: 40 reads, no
stalls. A wide VM is harder for the hypervisor to place, and while it waits nothing inside runs,
including the timers that would retransmit. Also turn Dynamic Memory off; RouterOS expects its memory
to be there.

The measurement is `tik4net.integrationtests/ApiLargeReadStallProbe.cs` (`TIK_PROBE=1`), and the full
story is in [Docs/findings-router-throughput-ceiling.md](../../../Docs/findings-router-throughput-ceiling.md).

## Step 0 — MNDP scan: find the router and let the user confirm which one it is

**Start here, before touching `App.config` or assuming any IP.** After a VM rebuild the IP, the MAC and
the identity can all have changed, and there is usually **more than one** MikroTik reachable (the
developer's own home router shares the segment). Never guess which one is the test box.

MNDP is a broadcast listen — no credentials, no IP needed. Use the **`mikrotik_discover`** MCP tool:

```
mikrotik_discover  timeoutSeconds: 6
```

Leave `stopWhenFirstFound` off: it returns whichever device broadcast first, and the whole point here is
to CHOOSE between the routers on the segment. Zero rows usually means the host firewall is blocking the
inbound UDP 5678 broadcast, not that the router is dead — it fails silently and looks exactly like an
empty segment. A router on another subnet is invisible too; MNDP does not cross a router.

Typical output — note that guessing here would be a coin flip:

```json
{ "count": 2, "routers": [
  { "identity": "home_rtr", "ipv4": "10.0.0.1", "mac": "AA:BB:CC:DD:EE:FF",
    "version": "7.17rc3 (testing) …", "boardName": "RB4011iGS+5HacQ2HnD" },
  { "identity": "CHR",      "ipv4": "10.0.0.2", "mac": "AA:BB:CC:DD:EE:01",
    "version": "7.23.2 (stable) …",  "boardName": "CHR" } ] }
```

**Then ask the user which entry is the test router** (`AskUserQuestion`, one option per discovered
router, labelled `Identity — IP — BoardName`). `BoardName=CHR` is a strong hint but not proof: there can
be several CHRs, and the old test router may still be running alongside its replacement. If MNDP finds
nothing, fall back to asking for the IP directly.

### Then reconcile all three coordinates with `App.config`

With the router confirmed, compare and **update `tik4net.integrationtests/App.config`** so the suite
targets it:

| `App.config` key | Source of truth | Note |
|---|---|---|
| `host` | chosen router's `IP` | all IP transports |
| `routerMac` | chosen router's `Mac` | a recreated VM gets a **new MAC**, and the 3 MAC-layer transports (`mactelnet`, `winboxclimac`, `winboxnativemac`) then can't find the router at all |
| `routerIdentity` | chosen router's `Identity` | see below |

On an **identity mismatch, ask which side is right** — don't assume. A fresh CHR reports `CHR` while
`App.config` says `MikroTik`, and either answer is legitimate:

> MNDP reports the router's identity as `CHR`, but `App.config` expects `MikroTik`. Rename the router to
> `MikroTik` (`/system/identity/set =name=MikroTik`), or update `App.config` to `CHR`?

> ℹ️ `routerIdentity` is currently a **dead key** — nothing in `tik4net.integrationtests/` reads it, so a
> mismatch breaks no test *today*. Still worth resolving so the config isn't lying, but don't let it
> block the run.

Finally confirm the box over the API and capture the version:

```
mikrotik_call /system/resource/print   → version, board-name, free-hdd-space  (need ≥ ~15 MB)
mikrotik_call /interface/print  =.proplist=name,mac-address   → confirms the MNDP MAC
```

Record the **live version** — Steps 1 and 7 both need it.

---

## Step 1 — Full package set

A fresh CHR ships only the `routeros` bundle. The suite wants the extras (notably `wireless`, so
`/interface/wireless` exists at all, and `user-manager`).

**The router cannot unzip, and `/tool/fetch` has no individual-npk URLs to pull** — so the archive is
downloaded and extracted on the dev box, then uploaded over FTP, then installed by a reboot.

⚠️ **The x86_64 CHR uses the archive named `x86`** — `all_packages-x86_64-<ver>.zip` is a **404**.

```bash
V=7.23.2   # the LIVE version from step 0 — never a different one, npk version must match routeros
SP="$SCRATCH"   # session scratchpad
curl -sI "https://download.mikrotik.com/routeros/$V/all_packages-x86-$V.zip" | grep -iE "^HTTP|content-length"
curl -s -o "$SP/all_packages-x86-$V.zip" "https://download.mikrotik.com/routeros/$V/all_packages-x86-$V.zip"
```

Extract (PowerShell `Expand-Archive -Force`), then upload every `.npk`:

Upload with the credentials read from `App.config` — never hardcode them:

```bash
for f in "$SP"/pkg/*.npk; do
  curl -sS --ftp-pasv -u "$ROUTER_USER:$ROUTER_PASS" -T "$f" "ftp://$ROUTER_HOST/$(basename "$f")"
done
```

Verify the uploads landed with the right byte counts (`/file/print =.proplist=name,size`), **then**:

```
mikrotik_call /system/reboot   executeMode=nonquery
```

Reboot takes ~40 s. Verify:

```
mikrotik_call /system/package/print  =.proplist=name,version,disabled
```

Expect **12 packages**, all at the live version, all `disabled=false`: `routeros`, calea, container,
dude, gps, iot, openflow, rose-storage, tr069-client, ups, user-manager, wireless. The `.npk` files are
consumed by the install and disappear from `/file` — if one is still there, it did not install (version
mismatch or truncated upload).

---

## Step 2 — NTP client + timezone

Tests compare router time against the dev box; a drifting clock produces confusing failures.

Use the **dev box's own timezone** and an NTP pool near it — the point is that router and dev box agree,
so a locale baked into this document would be wrong for anyone else. Read the host timezone
(`Get-TimeZone` on Windows) or ask the user, then:

```
mikrotik_call /system/clock/set      =time-zone-name=<IANA zone>  =time-zone-autodetect=no
mikrotik_call /system/ntp/client/set =enabled=yes =mode=unicast =servers=<pool>,<fallback pool>
```

Verify `/system/ntp/client/print` reaches **`status=synchronized`** (it reports `waiting` for a few
seconds first) and that `/system/clock/print` shows the intended zone with the right `gmt-offset`.

---

## Step 3 — Enable every service our transports need

```
mikrotik_call /ip/service/print =.proplist=.id,name,port,certificate,disabled,invalid
```

Required, all `disabled=false` **and** `invalid=false`:

| Service | Port | Used by |
|---|---|---|
| `api` | 8728 | `api` |
| `api-ssl` | 8729 | `apissl` — needs a certificate (step 4) |
| `www` | 80 | `rest` |
| `www-ssl` | 443 | `restssl` — needs a certificate (step 4) |
| `telnet` | 23 | `telnet`, and the `mikrotik-cli-probe` skill |
| `ssh` | 22 | `ssh` |
| `winbox` | 8291 | `winboxcli`, `winboxnative` |
| `discover` | 5678/udp | MNDP discovery for the MAC-layer transports |
| `ftp` | 21 | package upload in step 1 |

Enable with `/ip/service/set =.id=<id> =disabled=no`. Note `reverse-proxy` also sits on **443**
alongside `www-ssl`; on 7.23.2 they coexist fine — only disable `reverse-proxy` if `www-ssl` reports
`invalid=true`.

---

## Step 4 — Self-signed certificates for api-ssl / www-ssl

A restore wipes `/certificate`, leaving both SSL services with `certificate=none` → `apissl` and
`restssl` cannot connect at all. Build a CA and a server cert signed by it:

```
/certificate/add  =name=ca-tik4net =common-name=ca-tik4net =key-usage=key-cert-sign,crl-sign =days-valid=3650 =key-size=2048
/certificate/add  =name=server-tik4net =common-name=<host> =subject-alt-name=IP:<host> =days-valid=3650 =key-size=2048 =key-usage=digital-signature,key-encipherment,tls-server
/certificate/sign =.id=<ca id>     =ca-crl-host=<host>
/certificate/sign =.id=<server id> =ca=ca-tik4net
```

⚠️ **`/certificate/sign` streams progress rows** (`progress=…`, then `progress=done`). Over
`mikrotik_call` the default path returns them as `!re` rows — fine. With `executeMode=nonquery` it
raises `TikCommandUnexpectedResponseException: Single response sentence expected` **even though the
signing succeeded** — verify the certificate instead of trusting the error.

Bind and enable:

```
/ip/service/set =.id=<api-ssl id> =certificate=server-tik4net =disabled=no
/ip/service/set =.id=<www-ssl id> =certificate=server-tik4net =disabled=no
```

Verify via `/certificate/print =.proplist=name,private-key,trusted,issued,akid,skid`: the CA has
`private-key=true trusted=true`, and the server cert's `akid` == the CA's `skid` (that's the proof it
was really signed, not just created). Self-signed is fine — `App.config` sets
`restAllowInvalidCert=true`.

---

## Step 5 — Second full-privilege account (recovery escape hatch)

Create a second `full`-group account so the account in `App.config` is not the only way in. The lab
convention is the user `recovery` with an **empty password** — the same as CHR's and CHR2's lab account in `App.config`,
so there is no second secret to keep anywhere:

```
mikrotik_call /user/add  =name=recovery =password= =group=full =comment=tik4net-recovery
```

Verify it exists **and actually authenticates** — an account that was created but cannot log in is
worse than none, because it will be trusted in an emergency:

```
mikrotik_call /user/print =.proplist=name,group,disabled
mikrotik_call /system/identity/print   username=recovery  password=""    ← must succeed
```

> **Why this matters.** A desynchronised terminal once fed RouterOS's `new password>` nag and silently
> changed the primary account's password. With no second account, recovery needed an out-of-band
> configuration reset and the investigation stalled. See [`Docs/HISTORY.md`](../../../Docs/HISTORY.md).

An empty password makes RouterOS offer its change-password nag on a CLI login; the library answers it, so
every transport logs in, but a hand-driven terminal (the `mikrotik-cli-probe` skill) sees the prompt and
must decline it rather than type into it.

⚠️ **Lab router only.** A full-privilege recovery account must never exist on a device routable from
anywhere untrusted. The suite itself keeps using the credentials in `App.config` — leave those alone;
this is a fallback, not the test identity.

---

## Step 6 — 11-transport smoke matrix

Prove the box, not one transport. `/system/clock/print` over each:

```
Api  ApiSsl  Rest  RestSsl  Telnet  Ssh  MacTelnet  WinboxCli  WinboxCliMac  WinboxNative  WinboxNativeMac
```

- MAC transports need `routerMac=<mac>`.
- `ApiSsl` and `RestSsl` need `allowInvalidCertificate=true` — the certificate from step 4 is self-signed,
  and without it the handshake is refused however well the service is configured.
- **`WinboxNative` does not map `/system/clock`** — it answers "no M2 handler mapping for path". Use
  `/ip/address/print` instead. Reaching that error still proves auth + M2 worked.
- A `WinboxNative` success also confirms the **`.jg` catalog re-fetch** succeeded on the new RouterOS
  version — the most likely thing to break after a version bump.
- `Ssh` goes through the MCP server too (the satellite package is bundled into it), so the whole matrix
  runs from here.

---

## Step 7 — Reconcile the version we *promise* to test against ⭐

**Always do this after a version change — it is the step most easily forgotten.**

The claim lives in these places, and they must agree with the live router:

- [`README.md`](../../../README.md) — "Tested on RouterOS **x.y.z** on every transport, …" (no "latest stable": MikroTik ships point releases faster than we re-run the matrix)
- `.github/workflows/publish-nuget.yml` — the release-notes bullet "tested on x.y.z, …"
- The wiki's `Home.md` intro paragraph — "Tested on RouterOS x.y.z, …"
- The wiki's `RouterOS-versions.md` — the `(stable)` row of *Tested versions*
- The wiki's `History.md` — the newest section's "tested on RouterOS x.y.z", while that version is unreleased

The wiki is a **separate git clone kept outside this repository**; ask the user for its local path if
you do not have it. Search both for the claim:

```bash
grep -rn "Tested on RouterOS\|tested on [0-9]\|(stable)" README.md .github/workflows/publish-nuget.yml "$WIKI_PATH"/{Home,RouterOS-versions,History}.md
```

A version quoted as the place something was *measured* ("measured on 7.25.1", in code comments and `Docs/`) is
not a promise and stays as it is.

Compare with the live version from step 0. **If they differ, ask the user before editing** — bumping the
promise is a claim about what has actually been tested, so it is their call, and it may need to wait
until the suite has actually passed on the new version. Ask explicitly, e.g.:

> The router is now on RouterOS `<live>`, but README and the wiki still promise `<documented>`.
> Update both to `<live>` now, or leave the promise until the full test matrix has passed on it?

Then:

- Update **both** files together — per `CLAUDE.md`, doc changes land with the change, not as a follow-up.
- Also check whether `/system/package/print`-adjacent wiki pages state a minimum version
  (`Connection-types-and-capabilities.md`, `REST-connection.md`, `Safe-Mode.md` carry `7.1+` / `7.18+`
  feature floors). Those are **feature minimums, not the tested version** — leave them alone.
- **Do not bulk-update** the `7.x.y` mentions scattered through source XML docs and `Docs/`
  (`CliCommandBuilder.cs`, `M2Message.cs`, `BgpTest.cs`, …). Those are dated *"verified live against"*
  probe records — historical facts, still true of the version they name.
- The wiki is a separate git clone kept outside this repository — its commit is separate from the repo
  commit.

---

## Step 8 — Flag the version-bump fallout

A version bump silently invalidates version-pinned material. Tell the user, and note it in whatever
findings doc is in flight:

- **`mikrotik-tests` baseline failure catalog** is pinned to a specific RouterOS version — expect
  baseline drift on the first full run; a newly red test may be a router behaviour change, not a
  regression. (Per `CLAUDE.md`: never *just report* a pre-existing failure — fix it, or write up the
  diagnosis and hand it to the maintainer as scheduled work.)
- **Offline `.jg` dumps** are version-matched copies kept outside the repository. Re-dump before
  trusting them for `winbox-native-dev` work — that skill has the acquisition routes.
- **`user-manager` reinstalls the `um5files/*.html|css|js` tree**, which is what makes `/file/print`
  return `contents` full of `;` and `=` — the known CLI as-value shredding behind
  `ListFilesWillNotFail`. Expected, and useful to have reproducible.
- Topology assumptions in `TestConstants.cs` (`testInterface=ether1`, `testAddress=192.168.1.1/24`,
  `testWirelessInterface=wlan1`) come from `App.config`. On CHR `wlan1` never exists — wireless tests
  are expected to skip/fail regardless of the `wireless` package.

---

## Second router — CHR2: the RoMON target and the older RouterOS

The lab's second CHR, identity `CHR2`, has two roles: the RoMON target the suite reaches through the first router
(`RomonRelayTest` writes to it), and the router kept on an **older RouterOS** (6.49.21) for tests that must also
hold on RouterOS 6. Its role in the suite is described in `tik4net.integrationtests/README.md`, *The lab routers*.
Provision it with steps 0–6 like the first, with these differences:

- **Skip steps 7 and 8.** The version README promises is the first router's; CHR2 is on an older release on
  purpose, and its version is not a promise to reconcile.
- **Do not touch `host` / `routerMac` / `routerIdentity`** — they stay on the first router, which is the RoMON
  agent. The second one goes into the `romonTarget*` keys of `App.config`: `romonTargetId` (its
  `/tool/romon` `current-id`, i.e. its MAC once RoMON is on), `romonTargetHost` (its IP), `romonTargetUser`,
  `romonTargetPass`.
- **Give it a different identity** (the lab uses `CHR2`) — `RomonRelayTest` tells the routers apart by it and
  fails when both answer the same name.
- **Enable RoMON on both routers** (`/tool/romon/set =enabled=yes`, default empty secrets) and pin the target's
  id (`=id=<romonTargetId>`), then confirm from the agent: `/tool/romon/discover =duration=5` must list the
  target's id.
- **CHR3 is the RoMON target of the `chr2` profile** (CHR2 relays to it: a RouterOS 6 agent, a 7.x target), in
  `chr2.romonTarget*`. After re-provisioning CHR3, enable RoMON there and pin its id the same way.
- **CHR3's `admin` has a password** (`chr3.pass`, `chr2.romonTargetPass` in `App.config`): the
  production-like login of the lab. After re-provisioning it, set it again with `/user/set`; the `recovery` account stays
  without one.
- Verify with `run-integration-tests.ps1 -Router @('default','chr2') -Transport @('api') -Filter
  'FullyQualifiedName~RomonRelayTest'` — 40 tests per profile, three agent transports each, about 5 min.
- **The lab keeps it on RouterOS 6.49.21**, the oldest 6.x with the fixes for the September 2026 SSH
  vulnerabilities (CVE-2026-67277/-67279/-86060), so the RouterOS 6 paths run on the oldest 6.x a user should still
  run (`Docs/findings-routeros-6.md`). Do not upgrade it with the first one. Within 6.x it takes a package
  upgrade: `/tool/fetch` `routeros-x86-<ver>.npk` and `dude-<ver>.npk` from `download.mikrotik.com/routeros/<ver>/`,
  then reboot. The version is chosen by the **disk
  image**, not by a package: a CHR refuses any package older than its `factory-software`, so a 7.x-built VM given
  a 6.x `.npk` logs `omitting package … min RouterOS version is 7.1` and boots its old version again. Within one
  major version, `/system/package/downgrade` works — upload `routeros-<ver>.npk` and the
  `all_packages-x86-<ver>.zip` contents; a package the older version does not have aborts it with
  `missing package <name>` in the log, so `/system/package/uninstall` it first and re-upload the `.npk` files,
  which the aborted attempt consumed.
- **What RouterOS 6 needs differently** (measured provisioning 6.49.13):
  - Step 1: nothing to download. The 6.x CHR image already carries the whole bundle — `system`, `wireless`,
    `hotspot`, `mpls`, `routing`, `ppp`, `dhcp`, `security`, `advanced-tools`, `dude`, `ups` — except
    `user-manager`, which the suite does not need there. **`ipv6` ships disabled**: `/system/package/enable
    =numbers=ipv6`, then reboot.
  - Step 2: the NTP client has no `servers=`; set `=server-dns-names=<pool>,<pool>`. `/system/ntp/client/print`
    has no `status` — `last-update-from` filling in is the sign it synchronised.
  - Step 3: there is no `discover` row in `/ip/service` (MNDP is `/ip/neighbor/discovery-settings`, on by
    default). `www-ssl` ships disabled and `invalid`; step 4 fixes both.
  - Step 4 works unchanged, `sign` included.
  - Step 6: `Rest` and `RestSsl` fail to open — RouterOS 6 has no REST API, and the library says so. Everything else
    should answer. In the integration suite that refusal makes every REST test Inconclusive (`TestBase`).
- To run a test against it, use its `App.config` router profile: `run-integration-tests.ps1 -Router chr2`, e.g.
  with `CliFlagFieldsTest` (flags over every transport against the binary API). A re-provisioned CHR2 with a new
  address or MAC needs only its `chr2.*` entries updated.

### CHR2 topology — what the suite reads from the first router

Steps 0–6 give CHR2 the first router's packages and services, not the state the suite's tests find there. That
state was never provisioned on the first router either; it accumulated. Mirror it like this (measured against
the first router 2026-10-05), so a full-suite run on CHR2 fails only on RouterOS 6 gaps:

| What | On CHR2 | Why the suite needs it |
|---|---|---|
| A static address on `ether2` | the first router's `ether2` subnet, its own host number (ping it from the first router first: nothing may answer) | tests on `testSecondInterface` |
| A second DHCP client | `interface=ether2 add-default-route=yes default-route-distance=2` | the DHCP-client reads see two rows |
| One filter and one NAT rule | `chain=forward action=accept`, `chain=srcnat action=accept` | connection tracking `enabled=auto` stays off on 6.x until a rule exists — `FirewallConnectionIcmpTypeTest` then sees no connection |
| A text file with `;` and `=` | `/execute script="/file print file=lab-fill"`, then `/file set lab-fill.txt contents="key=value;other=1"` | `FileTest`; the first router's are the user-manager files, which 6.x has no package for |
| Mangle filler, 1676 rules | 49 `prerouting`, 47 `postrouting`, 1580 in an unused chain `lab-fill`; each `action=passthrough src-address=203.0.113.<n>`, `comment=lab-fill <n>` | the windowed-read tests need a table spanning many windows (`CliFilteredPagedReadTest` wants over 100 rows outside `prerouting`), and the MAC large-read cases its size |
| Queue-tree filler, 681 rows | `lab-fill-root` under `global`, 680 children `lab-fill-NNN` under it, no limits | the large-table reads, at the first router's size |

Both fillers go in with one `mikrotik_call` over `Api` (`/execute` runs it on the router in under a minute; then
check `count-only` reads 1676 and 681):

```
command: /execute
parameters: ["=script=:for i from=1 to=1676 do={:local c \"lab-fill\"; :if ($i<=49) do={:set c \"prerouting\"} else={:if ($i<=96) do={:set c \"postrouting\"}}; /ip firewall mangle add chain=$c action=passthrough src-address=(\"203.0.113.\" . ($i % 256)) comment=(\"lab-fill \" . $i)}; /queue tree add name=lab-fill-root parent=global; :for i from=1 to=680 do={:local n (\"00\" . $i); /queue tree add name=(\"lab-fill-\" . [:pick $n ([:len $n]-3) [:len $n]]) parent=lab-fill-root}"]
```

The first router's mangle and queue-tree tables are real customer data — never copy them; the filler only
matches their size and chain split. The `lab-fill` names keep the orphan sweep (`RunLease`'s prefixes) away from
them. Do not mirror netwatch, nor a disabled filter rule commented `tst`: both are test residue on the first
router, not topology.

---

## Final checklist

| # | Item | Verified by |
|---|---|---|
| 0 | Router **confirmed by the user** from the MNDP list; `host` + `routerMac` + `routerIdentity` reconciled in `App.config` | MNDP scan + `AskUserQuestion` + `/interface/print` |
| 1 | 12 packages, live version, enabled; no leftover `.npk` | `/system/package/print`, `/file/print` |
| 2 | NTP `synchronized`; timezone matches the dev box | `/system/ntp/client/print`, `/system/clock/print` |
| 3 | All services enabled, none `invalid` | `/ip/service/print` |
| 4 | CA + server cert signed (`akid`==CA `skid`), bound to api-ssl & www-ssl | `/certificate/print` |
| 5 | `recovery` (empty password, group `full`) exists **and logs in** | `/user/print` + a call authenticated as `recovery` |
| 6 | 11-transport smoke passes | `mikrotik_call` per transport |
| 7 | README **and** wiki version match live (or user decided to defer) | `grep` + asked |
| 8 | Version-bump fallout reported | — |

Then hand back to the `mikrotik-tests` skill for the real suite: a full `api.runsettings` pass plus the
smoke subset over the other transports.
