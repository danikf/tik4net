# AGENTS.md

Entry point for AI coding agents working in this repository. Everything here is either
**non-obvious** (you would get it wrong by default) or a **pointer** to the document that holds the
detail. Nothing is duplicated from the documents it links to — follow the link rather than assuming.

Language: this is a public open-source project, so **all documentation in this repository is English**,
including agent-facing files.

## What this is

tik4net is a .NET library for talking to MikroTik RouterOS devices. It is **not** an API-only library:
as of 4.0 it ships 11 transports (binary API, REST, and a family of CLI/WinBox/MAC-layer channels)
behind one connection contract, plus an attribute-driven O/R mapper on top. The five shipping projects
multi-target `netstandard2.0;net10.0` — netstandard2.0 is kept deliberately (Unity/Xamarin/.NET Framework
reach), and the net10.0 leg is where the modern surface lives, e.g. the `IAsyncEnumerable` streaming reads.
The unit tests run on both (net10.0, and net48 on Windows, which executes the netstandard2.0 build); the
integration tests are net48 and the tools net10.0.

## Reference map — read the right file, don't guess

| Question | Read |
|---|---|
| How the code is laid out; layers, transports, capability model, O/R mapper internals, where the risk is | [ARCHITECTURE.md](ARCHITECTURE.md) |
| What the router actually does on the wire (per-transport protocol ground truth) | [Docs/README.md](Docs/README.md) — index of the `Docs/` findings |
| What the project is, for humans; packages, features, install | [README.md](README.md) |
| Why something is the way it is today; superseded diagnoses; dated incidents | [Docs/HISTORY.md](Docs/HISTORY.md) |
| What a shipping or non-shipping project does | that project's own `README.md` |
| End-user usage documentation | the [wiki](https://github.com/danikf/tik4net/wiki) (cloned next to this repo — ask the maintainer for its local path) |

**Read ARCHITECTURE.md before any non-trivial change.** It maps the transport family and tells you
which code is reverse-engineered and must not be refactored opportunistically.

## Build

```bash
dotnet build tik4net.sln
```

Pack (output to `./Build/`): `tik4net.package`, `tik4net.testing`, `tik4net.ssh`; the MCP server
`Tools/tik4net.mcp` is the fourth published package, a .NET tool. `tik4net/` and
`tik4net.objects/` are `IsPackable=false` — the single `tik4net` package is assembled by
`tik4net.package/`, which also carries the `tik4net.analyzers` assembly in `analyzers/dotnet/cs/`. If you
touch a packaging project, unzip the resulting `.nupkg` and check `lib/`, `analyzers/` and the `.nuspec` dependencies: a wrong `ProjectReference` silently produces a package that depends
on a nonexistent ID.

**Warnings are errors in CI**, with no exclusions. The solution is warning-clean and must stay that way.
CI (`.github/workflows/build.yml`) builds on Windows and Linux, runs the unit tests, and validates `dotnet pack`.
That includes **CA1502 at cyclomatic complexity 40** in the shipping projects (`shipping.globalconfig`, threshold in
`CodeMetricsConfig.txt`): split a method that crosses it into named stages, and suppress only a flat dispatch table,
at the method, with the reason. **CA2007 is on there too: every `await` in a shipping project carries
`ConfigureAwait(false)`**, because each synchronous entry point blocks on its async implementation.

**The language is C# 14, and building needs the .NET 10 SDK or newer.** CI builds on SDK 10. `<LangVersion>14</LangVersion>`
is pinned, not `latest`, which is C# 15 on SDK 11, so a local build on SDK 11 compiles the same language as CI. A
project that does not set it targets net10.0 only, where C# 14 is the default.

**Nullable reference types are on** (`<Nullable>enable</Nullable>`)
in all four shipping projects — `tik4net`, `tik4net.objects`, `tik4net.ssh`, `tik4net.testing`. Every
mapped `[TikEntity]` property except `.id` is a `TikField<T?>` (`.id` is `string?`; see
[Adding an entity](#adding-an-entity) below); write new code nullable-clean rather than adding `#nullable
disable`.

## Tests

Two projects, split by whether they need hardware.

```bash
dotnet test tik4net.unittests/tik4net.unittests.csproj          # router-free, net10.0 + net48, runs in CI
dotnet test tik4net.integrationtests/tik4net.integrationtests.csproj   # needs a live router, net48
```

When adding a test, **ask first whether it actually needs a router**. If it doesn't, it belongs in
`tik4net.unittests` where CI runs it on every PR.

The integration suite is driven by the **`mikrotik-tests` skill** — transport selection, interpreting
Inconclusive skips, orphan cleanup, and which subset to run for a given change size. Use it rather
than reconstructing the commands.

For any non-trivial change: unit tests, plus a full integration pass on the binary API and a smoke
subset on the other transports. Reserve the full 11-transport matrix for transport-specific changes
and release prep.

### Never just report a pre-existing failure

"That test was already red" is not an outcome. Either fix it in the current change, or write up the
**diagnosis** — not just the symptom — and hand it to the maintainer as work scheduled immediately
after what's in flight.

**Always consider orphaned router state first.** A test that fails on an unexpected `.id`, a name
collision, or a stale count is usually reacting to residue left by an earlier run, not to a code
defect. When that is the cause, the fix belongs in **the test that leaves the residue** — deleting
the orphans by hand just resets the clock until the next run.

## Working rules

### Capabilities are fail-closed

Transports differ in what they can do. Never assume a feature works everywhere: guard entry points
with `connection.Require(TikConnectionCapability.X, "feature")` and check with `connection.Supports(...)`.
A connection not implementing `ITikConnectionCapabilities` supports **nothing**. When adding a
transport, declare its flags explicitly.

### Assume feature parity across transports until the router proves otherwise

A gap in one transport is a **bug in our client until the router proves otherwise**, not an accepted
limitation. CLI and WinBox are interchangeable in function, differing only in delivery style, and REST
is expected to match them. When a path works on one transport and not another, probe the router
directly (curl for REST, the `mikrotik-cli-probe` skill for CLI/PTY) and confirm what it actually
accepts. An Inconclusive skip is legitimate only once the router itself has refused a correctly-formed
request.

Note the asymmetry with the rule above: fail-closed capability *flags* are about what we promise
callers at runtime; this rule is about what we assume while diagnosing. **Never use a capability flag
to paper over an unproven gap.**

### One entry point, and one place an option is applied

`TikConnectionSetup` is the entry point; `ConnectionFactory` is a compatibility shim over the same
registry that hands out connections with their own defaults and no options, and its create/open members
are `[Obsolete]` (warning). Tests that need a bare transport call `TikConnectionRegistry.Create`. **Apply options through
`TikConnectionSetup.ApplyTo` rather than copying properties by hand** — a transport declares what it can
honour by implementing `ITikTlsConnection` / `ITikMacLayerConnection` / `ITikCancellationModeConnection`,
and the option matrix in `tik4net.unittests` fails when a new option or transport skips that route.
Adding an option means adding it to the matrix in the same change, and checking *what* the value is
applied to, not just that it is read.

### Public API changes require wiki + XML-doc updates

If a change touches public API surface (new/renamed/removed public types, members, or behavior),
update **both** the XML doc comments in the source and the corresponding wiki page(s) in the same
change. Don't leave docs to a follow-up.

**The samples are compiled, so a rename cannot quietly rot them.** `WikiSampleCompilationTests` builds
every C# block on the wiki and in `README.md` against the current library; the README half runs in CI, and
the wiki half runs for anyone who has the wiki cloned beside this repository (or sets `TIK4NET_WIKI_DIR`).
Run it after changing public API:

```bash
dotnet test tik4net.unittests/tik4net.unittests.csproj --filter WikiSampleCompilationTests
```

A block that cannot compile by design carries `<!-- no-compile: why -->` on the line above its fence, and a
companion test fails when such a marker is no longer needed. The `wiki-cleanup` skill has the details.

### Commit directly to master

This project commits straight to `master` — no feature branches. When incorporating a PR, preserve
the original author (prefer `gh pr merge`; otherwise add a `Co-Authored-By` trailer).

Released versions are serviced on **release-train branches** named `<major>.<minor>` (`3.6`, `4.0`), cut
from `master` at the release. `master` carries the next version. A fix for a shipped version lands on
`master` first and is cherry-picked onto the train (`git cherry-pick -x`); a patch release is a
`v<major>.<minor>.<patch>` tag on the train, which the publish workflow picks up like any other tag.
Bump `VersionPrefix` on the train for a patch, and on `master` when it starts the next minor.

### High-risk areas — do not refactor opportunistically

`Crypto/` (EC-SRP5, WinBox stream cipher), `WinboxNative*/` and `MacTelnet/` are reverse-engineered
and have no deterministic test coverage. `ApiConnection`'s reader/tag multiplexing (`ApiSentenceDispatcher`,
`TagSequence`) is subtle; it is covered against a fake router in `tik4net.unittests/Api/`, so write the red
test there first. Change any of them only with live-router verification.

Inside `Crypto/`, watch for `someArray.Reverse()`: under the current `LangVersion` it binds to
`MemoryExtensions.Reverse`, a `Span` extension that reverses **in place and returns void**, not
`Enumerable.Reverse`. Spell it out as `Enumerable.Reverse(x)`. A call whose result is discarded compiles
either way but silently corrupts the buffer with the wrong one.

`TikChangeTracker` and the `Save` default-vs-unset rules encode deliberate, non-obvious semantics — a
tidy-up there changes observable behaviour.

### Adding an entity

Prefer the **`entity-generator` skill** over hand-writing — it scaffolds from a live router and applies
the documented conventions.

**A new entity is not finished until it is published.** `Docs/entity-catalog.md` is generated from the
`[TikEntity]` attributes and `EntityCatalogTests` fails when it drifts, so regenerate it in the same
change (`TIK4NET_UPDATE_DOCS=1 dotnet test tik4net.unittests/tik4net.unittests.csproj --filter
EntityCatalogTests`) and paste the block into the wiki's *Entity reference* page. A RouterOS 7 entity also gets
its node in the TikLink tree (`LinkTreeTests`, `Docs/link-tree.md`; ARCHITECTURE rule 13). A helper class is
named after the entity it serves (`ToolPingConnectionExtensions` for `ToolPing`) — the same test holds
that, because a misnamed one silently drops its verbs out of the catalog. The conventions themselves are in
[ARCHITECTURE.md](ARCHITECTURE.md#adding-an-entity), including the entity value model: every mapped property
except `.id` is a `TikField<T?>`, and `DefaultValue` documents the router's default without acting on it.

### Secrets and local paths

No credentials, router addresses, MAC addresses, or machine-local absolute paths in tracked files —
this repository is public. Router coordinates belong in `tik4net.integrationtests/App.config`, and
docs and skills must **read** them from there rather than restating them. Maintainer-local material
(working notes, vendor assets, the wiki clone) lives outside the repository; reference it by role, and
say how to obtain or regenerate it, not by a path only one machine has.

**`App.config` is the one exception, and only it.** The lab router's host, credentials and `routerMac`
live there by design — that file *is* the single place router coordinates are allowed to be, and its MAC
is a deliberate, accepted disclosure. Everywhere else the same value is a finding, including in a `//`
comment, a prose example in `Docs/`, or test data where the value is arbitrary. Use `AA:BB:CC:DD:EE:FF`
(the placeholder already used ~60 times in this repository) rather than pasting what a capture happened to
contain: a real address in a comment is no less published than one in code, and it teaches the next reader
that pasting captures is fine.

**The lab subnet and login are not secrets.** `192.168.4.x` — the lab routers' own addresses included — and
`admin` with an empty password, or `pass` on CHR3, are the published lab setup. They may appear anywhere: test data, comments,
`Docs/`, the examples' `App.config`. Do not flag them and do not replace them; the rule above is about real
MACs, real credentials and machine-local paths.

### Documentation is present-tense

Reference documentation describes **how things work now**. It does not narrate how they used to be
broken. Dated incidents, superseded diagnoses and "this used to fail because…" belong in the history
files, and in exactly two places: [Docs/HISTORY.md](Docs/HISTORY.md) — the index, the transferable
lessons and the pinned measurements — or a `<doc>-history.md` sitting beside the document whose subject
it covers (`findings-winbox-history.md`, `findings-cli-history.md`, …). Each fact lives in one of them,
never both; [Docs/README.md](Docs/README.md) states the rule in full. Everywhere else is present-tense.

## Skills

Project skills live in `.claude/skills/`. Invoke them by name rather than reconstructing their content:

| Skill | Use for |
|---|---|
| `mikrotik` | Query/modify a router over any transport (via the tik4net MCP server); wire tracing |
| `mikrotik-tests` | Run and debug the integration suite; transports, skips, orphans |
| `mikrotik-cli-probe` | Ground truth for what the router emits over the CLI/PTY layer |
| `winbox-native-dev` | Structured-M2 transport work: `.jg` catalog, wire encodings, field mapping |
| `entity-generator` | Scaffold O/R mapper entities |
| `chr-test-router-init` | Re-provision the CHR test router after a restore/reset |
| `tik4net-mcp-install` | Refresh the MCP server after changing it — the in-repo dev launcher, or the global tool |
| `wiki-cleanup` | Review/clean the end-user wiki: truth, as-is phrasing, examples, page scope and placement |
| `pre-release-check` | Pre-tag review: the gates that can be automated and the judgement reviews that cannot |

`Docs/` holds transport ground truth established by live probing; source XML docs cite these files by
name. Read the relevant one before changing a transport, and update it when live behaviour contradicts
it. Standalone diagnostic and harness scripts live in [`Tools/probes/`](Tools/probes/README.md).

The phased architecture review and roadmap are the maintainer's local working notes, outside this
repository — ask if a structural change needs to land in a particular phase.
