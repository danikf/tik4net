---
name: entity-generator
description: >
  Generate a tik4net.objects O/R-mapper entity (C# class) for a MikroTik object/path — decorated with
  [TikEntity]/[TikProperty], correctly typed, R/O vs R/W resolved, documented (including WinBox-native
  GUI names), with connection-extension verb methods, a ToString override where appropriate, and its node in
  the TikLink menu tree (`connection.Link.…`, including command verbs). Use
  whenever the user wants to add/create/scaffold an entity for a `/some/api/path`, port a MikroTik menu
  into tik4net.objects, or update an existing entity from the wiki or a live router. This is the
  maintained replacement for the two WinForms generators deleted in 4.0 — it reads the router over every
  transport, not just the plain API.
---

# tik4net entity code generator

Goal: produce a finished, idiomatic entity class under `tik4net.objects/` for a given MikroTik API path
(e.g. `/ip/dhcp-server/lease`). This replaces the two legacy WinForms helpers — you do the same work
they did, but with better sources (live router via MCP **and** the wiki) and you finish the code (the old
tools always produced a draft that a human had to clean up).

The division of labour those tools established still holds: **the router is the source of truth for
what fields exist and their live values; the documentation is the source of truth for types, defaults,
the read-only split and descriptions.** Use both and reconcile.

The tools themselves are gone (deleted in 4.0, after this skill replaced them). Everything they knew that
is still worth knowing is in this file; if you need to see how they did something, `git log` them under
`Tools/tik4net.entitygenerator/` and `Tools/tik4net.entityWikiImporter/`.

## When to use / inputs

Trigger when the user names a MikroTik path or menu and wants a tik4net entity for it. The only required
input is the **API path** (`/ip/.../...`). If the user gives a WinBox menu name instead, translate it to
the API path first (lowercase, slash-separated).

## Step 1 — Namespace and class name (convention)

From `High-level-API-custom-entities` wiki page. **Class name = last two parts of the API path**, camelized:

```
/ip/firewall/filter   → namespace tik4net.Objects.Ip.Firewall   class FirewallFilter
/interface/vlan       → namespace tik4net.Objects.Interface      class InterfaceVlan
/ip/dns               → namespace tik4net.Objects.Ip             class IpDns
```

- **Sub-namespace** when the sub-path will hold more than one class:
  `/ip/dns` → `Ip.IpDns`, `/ip/dns/cache` → `Ip.Dns.DnsCache`.
- **Three-part names** when a hypothetical sub-namespace would hold only one class:
  `/ip/hotspot/user` → `Ip.Hotspot.HotspotUser`, `/ip/hotspot/user/profile` → `Ip.Hotspot.HotspotUserProfile`.
- **A menu named like a .NET root namespace takes the `Tik` prefix**: `/system/*` → `tik4net.Objects.TikSystem`
  (folder `TikSystem/`), class names unchanged (`SystemIdentity`). A namespace `System` inside `tik4net.Objects`
  hides .NET's `System` in every `tik4net.Objects.*` namespace. Never write `global::System` to work around a name
  clash — rename the namespace instead.
- **Namespace segments are PascalCase, never all-caps**, and the folder matches them exactly: `Routing/Bgp/` →
  `tik4net.Objects.Routing.Bgp`.
- **A top-level menu with a single entity lives at the project root** in `tik4net.Objects`: `/log` → `Log.cs`,
  class `Log`. A `Log` namespace holding a `Log` class would force callers to write `Log.Log`.
- Property names: MikroTik field → PascalCase (`add-mac-cookie` → `AddMacCookie`). Camelization drops
  `-` and `.` and title-cases (see `GeneratorHelper.Camelize`).
- Enum member names: MikroTik value → PascalCase (`reply-only` → `ReplyOnly`), value carried by `[TikEnum("reply-only")]`.

**File location**: place the `.cs` file in the folder matching the namespace, e.g.
`tik4net.objects/Ip/Firewall/FirewallFilter.cs`. Match the namespace casing `tik4net.Objects.*` (note the
capital **O** — the runtime namespace differs from the `tik4net.objects` project/folder name). Look at a
neighbouring file in the target folder and copy its `using`/namespace header verbatim.

Before writing, **check the entity doesn't already exist** (Glob the folder / Grep for the path string) —
if it does, update it rather than duplicating.

## Step 2 — Resolve the field list (two sources, reconciled)

### 2a. Live router via MCP (authoritative field names + values)

Use `mcp__tik4net-mcp__mikrotik_call` (the `mikrotik` skill). Read the test router's coordinates
(`host`, `user`, `pass`) from `tik4net.integrationtests/App.config`; use transport `Api`.

```
command: /ip/dhcp-server/lease/print
parameters: []                    # the API prints every field; =detail= adds nothing
```

- Take the **union of field keys across all returned rows** — different rows expose different optional fields.
- If the menu is empty on the test router, create one throwaway entry first (or pick a router that has data),
  otherwise you get no fields. Clean up anything you add.
- Singletons (e.g. `/system/resource`) return a single record and have **no `.id`** → set `IsSingleton = true`.
- The live **values** drive type inference and reveal which fields are dynamic/R-O (see Steps 3–4).
- **Duplicate-key suffixes**: some menus emit the *same* word twice (e.g. `/interface/list` sends
  `=dynamic=false` twice — confirm with `includeRawTrace: true`). A JSON object can't hold duplicate keys,
  so the MCP losslessly renames the second to `dynamic2`. Map the field **once** under its real name and
  ignore any `<name>2` phantom — it is not a separate property.

**Use more than `Api` — this is the big advantage over the old WinForms `tik4net.entitygenerator`, which
could only talk plain API.** The MCP runs the *same* `command`/`parameters` over 9 transports, so run the
print over several and diff the JSON to learn things one transport alone won't tell you:

- **`Api`** — baseline field set and live values (type/R-O inference). Source of truth for names.
- **`WinboxNative`** (with `includeRawTrace: true`) — gives you the **WinBox GUI names** for free (Step 6):
  the `.jg`-mapped field names in the trace are exactly the GUI labels. Diffing WinboxNative vs Api also
  surfaces fields WinBox exposes under a different key. (Singletons/ordered lists are the usual mismatch
  spots — see the `mikrotik` skill.)
- **`Rest`** (RouterOS 7.1+) — REST often returns fields with their canonical names and JSON-native types,
  a useful cross-check on whether a field is really boolean/number vs string.
- **CLI (`Telnet`/`WinboxCli`)** — `print detail` over CLI can expose a slightly different column set; and
  fields that only appear under `print stats` (counters) tell you to set `IncludeCliStats = true`.

Pick the transports that add signal for the menu at hand — at minimum `Api` for the field set and
`WinboxNative` when you want GUI names. Don't run all 9 blindly; each is a router round-trip.

### 2b. MikroTik wiki (types, defaults, R/O split, descriptions)

The wiki page for the path (e.g. `https://help.mikrotik.com/docs/...` or the legacy
`wiki.mikrotik.com/wiki/Manual:...`) has property tables. Fetch with WebFetch and read:
- **"Properties"** / "Property Description" table → writable properties.
- **"Read-only properties"** table → R/O properties.
- The "Summary" paragraph → entity-level `///` doc.
- Each row is `field-name (type; Default: x)` + a description column — exactly what
  `HtmlParserExtensions.ParseFieldText` parses. Use the documented **type** and **default**.

Reconcile: field exists on router but not wiki → keep it (R/O string, note "undocumented"); field in wiki
but not on router → likely version-specific, keep it but verify. The router is truth for **names**, the
wiki is truth for **types/defaults/docs**.

#### 2b-bis. CLI reference — the fastest R/O split, keyed by the API path

`https://manual.mikrotik.com/docs/cli-reference/<path>` mirrors the RouterOS menu tree **1:1**, so the
URL falls straight out of the `[TikEntity]` path — `/tool/ip-scan` →
<https://manual.mikrotik.com/docs/cli-reference/tool/ip-scan/>. Try this **before** hunting for a help.mikrotik.com
page: it is terser, it is per-menu, and it splits exactly the way the entity attributes do.

Each page gives:
- **Arguments** → writable properties, with the type in italics (`iface_enum`, `ipRange`, `num`, `macAddr`, …).
- **Read-only Arguments** → these are your `IsReadOnly = true` fields, already separated for you.
- **Flags** → the single-letter status flags (`D` / *dhcp*), which are usually R/O bools.
- Header metadata: **Package:** (e.g. `advanced-tools`) and **Conditions:** (e.g. `!smips`) — worth
  carrying into the entity `///` doc, because a missing package is the usual reason a path 404s on a
  live router and a test goes Inconclusive.

Caveat: this reference does **not** print default values. For those you still need the wiki page (2b) or
the `add ` tab-completion (2c). Types here are CLI type names, not the wiki's prose types — map them with
the type table below, and keep honouring "keep typed-looking fields as `string`".

### 2c. CLI Tab-completion via MCP — the writable-field enumerator

`mcp__tik4net-mcp__mikrotik_cli_complete` drives RouterOS terminal **Tab-completion** and returns the
tokens the router offers. This is the most reliable router-side source for the **writable field set** and
for **walking the whole menu tree** (it lists parameters that have no value on any current row, which a
`print` cannot show). It runs over a CLI transport (Telnet by default).

```
input: "/interface/vlan add "   → tokens: arp, arp-timeout, comment, copy-from, disabled, interface,
                                   loop-protect, …, mtu, mvrp, name, use-service-tag, vlan-id   ← WRITABLE fields
input: "/interface "            → tokens: child menus (vlan, bridge, ethernet, …) + verbs (print, set, …)
input: "/system/resource "      → tokens: cpu, hardware, irq, export, get, monitor, print
```

Usage rules (match RouterOS completion semantics exactly):
- **Include the trailing space** in `input` — it tells RouterOS to list the *next* word. `"/interface/vlan add "`
  lists the addable parameters; `"/interface/vlan add"` (no space) tries to complete the verb itself.
- For the **writable field set**, complete after `add ` (or `set ` on an existing item): `"<path> add "`.
- **Drop the meta-helpers** the `add ` completion always lists but which are *not* persisted properties —
  never map them: `copy-from` (clone-an-existing-row helper) and `from`/`to`/`place-before` style position
  args on ordered menus. They show up in completion but no entity in the project maps them (verify with a
  Grep for `copy-from`). `comment`/`disabled` *are* real and kept.
- For the **menu tree**, complete after the path: `"/ip "`, `"/ip/firewall "`. Tokens mix child menus and
  command verbs (print/set/add/remove/…) — the non-verbs are the sub-menus to recurse into.
- **Long names are column-truncated** by RouterOS (e.g. `connection-...`, `per-connection-classifier` may
  appear cut). Treat completion as the authoritative *set* of fields; get each field's full name + type from
  `print detail` (2a) and the wiki (2b).
- Supported on all CLI terminal transports (Telnet — the default, WinboxCli, MacTelnet, WinboxCliMac).
  `Api`/`Rest`/`WinboxNative` are rejected: no terminal to complete on.

Recommended resolution flow: **completion (2c) for the authoritative field/menu set → `print detail` (2a)
for real names/values/types → wiki (2b) for types, defaults, R/O split and docs.** A field present in the
`add ` completion but absent from the wiki "Read-only" table is writable; a field that appears only in
`print` output (never in `add ` completion) is read-only.

> Implementation: the tool is backed by `ITikCliCompletion.CompleteCli` on the CLI transports
> (`tik4net/Cli/ITikCliCompletion.cs`, driven from `CliConnectionBase`). It sends `<input><Tab>`, reads the
> listing on a settle window, then `Ctrl-C` to clear the line. `?` is **not** used — it emits nothing over a
> RouterOS PTY (verified live); Tab is the only key that lists.

## Step 3 — Field types

**Every mapped property except `.id` is a `TikField<T?>`** (the 5.0 entity value model, enforced in CI by
`EntityStructureConventionTests.EveryMappedPropertyExceptTheIdIsATikField`). The value records whether the router
printed the field (`Absent`), what it printed (`Present`), or a word `T` cannot hold (`Unparsed`, kept in
`RawValue` and written back). Choose `T` with the precedence the legacy tools use
(`GeneratorHelper.DetermineFieldType` / `DetermineFieldTypeFromDocumentation`):

| Field / signal                                              | C# type |
|-------------------------------------------------------------|---------|
| `.id`                                                       | `string?` (always `[TikProperty(".id", IsReadOnly = true, IsMandatory = true)]`, `{ get; private set; }`) |
| `comment`                                                   | `TikField<string?>` |
| `disabled`, `invalid`, `active`, `dynamic`, `running`       | `TikField<bool?>` |
| value is `true/false/yes/no`, or wiki type `yes \| no`      | `TikField<bool?>` |
| wiki type `integer`, or value parses as a whole number      | `TikField<int?>` / `TikField<long?>` |
| a duration (`10s`, `00:00:10`, `none`)                      | `TikField<TikDuration?>` — see ARCHITECTURE.md *Adding an entity* rule 6 |
| a paired rate (`1M/2M`)                                     | `TikField<TikRatePair?>`; one rate: `TikField<TikDataRate?>` |
| a comma list (ports, servers, states, `vlan-ids`) — the `.jg` UI type is `multi*`, `set`, `numberrangelist`, `multitristate` | `TikField<TikValueList<T>?>` — `T` an enum, `string`, `TikPortRange` (ports) or `TikNumberRange`; never a comma-joined string or a `[Flags]` enum. Declare a whole-value `!` as `TikNegatableField<…>` and a per-member `!` (UI type `multitristate*`) as `TikNegatableValue<T>` items, from the catalog's VALUES section (`EntityJgCatalogProbe`) — ARCHITECTURE.md *Adding an entity* rule 8 |
| a documented enumerated set of values                       | `TikField<TheEnum?>` with a nested `enum` (see below) |
| wiki type `string`, MAC/IP-ish values, anything else        | `TikField<string?>` — annotate intent inline: `TikField<string?> /*MAC*/ Foo` |

Important conventions:
- **The value type is always nullable** (`TikField<int?>`, never `TikField<int>` — the mapper refuses it), and
  that is the whole add-path story: **an add sends exactly what the caller assigned.** No `IsMandatory` on a
  `TikField` property (refused at metadata build); assigning `null` unsets a field on update. There is no longer a "fresh entity sends its CLR default" trap to design around.
- **`DefaultValue` is documentation of the ROUTER's default**, in its wire spelling — `"no"`/`"yes"` for a bool,
  never `"false"`/`"true"` (`EntityDefaultValueConventionTests` checks the spelling). It does not act at run time.
  Take it from the router, not the wiki: `EntityJgCatalogProbe` compares it with the WinBox catalog `def`, and a
  freshly created row (`add` with only the required fields, then `print`) is the tie-breaker — the catalog `def` is
  the WinBox dialog's pre-fill and is occasionally not the router's `add` default.
- **`WinboxLabel`**: the field's label in the router's `.jg` catalog (`WinboxLabel = "New Packet Mark"`, qualified
  as `"pcq: Rate"` where a label repeats in a window). Generate it — `EntityJgCatalogProbe` prints a `LABELS`
  section (`type|property|field|label`) for every property it can pair — rather than typing it.
- **A field the router requires on add** even though it documents a default (`/interface/wifi/provisioning
  action`): the caller must assign it — document that in the property's `<summary>`, and assign it in the
  entity's Add test.
- **Valueless presence-flags** (e.g. `/routing/table fib`): the "on" state reads back as `field=` (empty). Mark
  the property `IsPresenceFlag = true`; it then reads `true` when printed and `Absent` when not (the router omits
  an off flag) — test it with `== true`.
- **R/O properties use a private setter**: `public TikField<string?> Foo { get; private set; }`. Read-only
  status fields may stay `TikField<string?>` even when the doc names a richer type.

### Enums

When a field has a fixed value set, declare a nested enum decorated with `[TikEnum("wire-value")]` and a
`TikField<TheEnum?>` property; `<seealso cref="...">` the enum from the property. A word the enum does not know reads
`Unparsed`, and the rest of the row and menu still read. Pattern (copy from `InterfaceVlan.Arp` or
`FirewallFilter.ActionType`):

```csharp
public enum ArpMode
{
    /// <summary>disabled - the interface will not use ARP</summary>
    [TikEnum("disabled")] Disabled,
    [TikEnum("reply-only")] ReplyOnly,
}

/// <summary>arp - Address Resolution Protocol setting</summary>
/// <seealso cref="ArpMode"/>
[TikProperty("arp", DefaultValue = "enabled", WinboxLabel = "ARP")]
public TikField<ArpMode?> Arp { get; set; }
```

**Take the member list from the router, not from the wiki, and add it to the vocabulary table.** An unknown word
no longer fails the read, but it reads `Unparsed` — a value the caller cannot switch on. Ask
`mikrotik_cli_complete("<menu> add <field>=")` — completion lists what the menu ACCEPTS, while reading rows
only ever shows what the lab happens to use — then add a row to `EntityEnumVocabularyTests` in
`tik4net.unittests`, which fails when a new enum property has no measured list. `EnumVocabularySweepProbe`
(integration, `[Ignore]`d) re-measures every enum at once on a new RouterOS and prints the table.

Three answers completion gives that are not vocabulary: where every value shares a prefix it completes
inline and lists nothing (`tokens` is empty and `raw` is the completed line, e.g. `frame-types=admit-`;
re-ask with that prefix, and never prepend it to the values the listing then gives, which already carry it); a long list is elided as `stem-...` (ask for the stem); and what a menu **accepts** is not what it
**sends** — `/interface/pppoe-client` takes `yes`/`no` and reads back `true`/`false`.

## Step 4 — Read-only vs read-write

- Always R/O + mandatory: `.id`.
- Always R/O: `invalid`, `dynamic` (and read-only status fields like `running`, `*-status`, counters
  `rx-byte`/`tx-byte`/`bytes`/`packets`, `last-seen`, `uptime`, `mac-address` when reported, etc.).
- Everything in the wiki **"Read-only properties"** table → `IsReadOnly = true`.
- R/O properties use a **private setter**: `public TikField<string?> Foo { get; private set; }`.
- `DefaultValue` as in Step 3 — the router's default, verified, in wire spelling.

## Step 5 — `[TikEntity(...)]` attribute parameters

| Situation                                                              | Set |
|-----------------------------------------------------------------------|-----|
| Default list menu                                                      | `[TikEntity("/path")]` |
| Ordered list where `move` is meaningful (firewall rules, queues)      | `IsOrdered = true` |
| Single-instance menu, no `.id` (`/system/resource`, `/ip/dns`)        | `IsSingleton = true` |
| Whole menu is read-only (`/log`, monitor outputs)                     | `SupportedOperations = TikEntityOperations.None` |
| Menu the router builds but whose rows can be dropped (`/ppp/active`, `/ip/hotspot/active`, the registration tables) | `SupportedOperations = TikEntityOperations.Remove` |
| Menu with only some verbs (`/routing/ospf/neighbor` — `set`, no `add`/`remove`) | `SupportedOperations = TikEntityOperations.Set` (and mark every field the verb does **not** accept `IsReadOnly = true`) |
| Live counter fields only present in CLI `print stats`                 | `IncludeCliStats = true` |
| Action-style command, not a list (ping, monitor, torch)              | `LoadCommand = "", LoadDefaultParameterFormat = TikCommandParameterFormat.NameValue, SupportedOperations = TikEntityOperations.None, IncludeProplist = false` (see `ToolPing`) |
| Need explicit `.proplist` field list                                  | `IncludeProplist = true` |

> **Never set `IncludeDetails`** — it is `[Obsolete]`. The binary API prints every field with or without
> `=detail=` (measured over every built-in table menu on 7.25.1, 7.21.5 and 6.49.21), the CLI transports add
> `detail` themselves, and many singletons trap the word (`unknown parameter detail`). Some singletons
> return `!empty` (no `!re` row) from `print` on certain ROS versions — `LoadSingle` then throws "no such item"; fall back to `LoadAll`
> (assert non-null) in the test and document why (see `Interface/Vpn/OvpnServer.cs`).

### Which RouterOS releases have it — `MinRouterOs` / `MaxRouterOs`

A menu or field that is not in every lab release carries the bound the lab measured, on `[TikEntity]` or
`[TikProperty]`. **Measure it, never guess it**: describe the menu on all three lab routers (`mikrotik_cli_complete`
with `<menu> add ` / `<menu> set ` over WinBox CLI, the space form `/ip firewall filter add ` on RouterOS 6 — the
router profiles are in `tik4net.integrationtests/App.config`), or run `VersionPresenceProbe`, which does every mapped
menu at once. Then:

| Present on 7.25 / 7.21.5 / 6.49.13 | Bound |
|---|---|
| yes / yes / no | `MinRouterOs = "7"` |
| yes / no / no | `MinRouterOs = "7.22"` |
| no / no / yes | `MaxRouterOs = "6"` |
| no / yes / (no menu) | `MaxRouterOs = "7.21"` |

A field of a menu that itself carries a bound needs none of its own for the same releases. A menu missing because a
**package** is not installed (wifi, container) or because the board lacks it (`/system/routerboard` on CHR) is not a
version bound. The grammar cannot prove a field absent — a field the router prints but does not name to `get` looks
missing — so check a bound against printed rows (`VersionPresenceProbe.TheRowsAgreeWithEveryBound`, which needs a row
in the menu). Add the measured line to `EntityRouterOsRangeTests.Measured` in `tik4net.unittests`: it fails on a bound
with no measurement behind it, and on a measurement no bound says. The entity's bound shows in `Docs/entity-catalog.md` — regenerate it, as AGENTS.md *Adding an entity* says.

## Step 6 — Documentation, including WinBox-native names

- **Entity `///`**: the wiki "Summary" paragraph (multi-line allowed). If absent, at least put the path.
- **Property `///`**: the wiki description for that field. The legacy generator's bare style was
  `/// field-name: description` — prefer a real sentence from the wiki when you have it.
- **WinBox-native (GUI) names**: when a field's WinBox GUI label differs from the API name, note it in the
  `///` so users who know the GUI can find the property. To discover the mapping:
  - Run the same print over the `WinboxNative` transport with `includeRawTrace: true` and compare the
    `.jg`-mapped names (see the `mikrotik` skill's "WinboxNative RAW TRACE" section), **or**
  - Inspect a `.jg` catalog directly — the field catalogs the resolver reads
    (`tik4net/Winbox/WinboxJgCatalog.cs`). The `winbox-native-dev` skill has the locations and the
    analyzer.
  - Example doc line: `/// keepalive-timeout — WinBox: "Keepalive Timeout"`.
  GUI labels fold to API names by replacing space/underscore with `-` and dropping abbreviation dots
  (`WinboxFieldResolver`), so only call out labels that genuinely differ beyond that folding.

## Step 7 — connection-extension methods (domain verbs)

Add these **in the same file** as the entity (after the class, in the same namespace), following
`ToolPingConnectionExtensions`:

- For **action/tool entities** (ping, monitor, torch, etc.) that aren't a plain CRUD list, add a
  `static class <Entity>ConnectionExtensions` with a discoverable verb method (`Ping`, `Monitor`, …) that
  builds the `NameValue` parameters and calls `LoadList<T>`/`LoadAll<T>`. The entity class itself carries no
  verbs, static or instance (ARCHITECTURE *Adding an entity* rule 12): a verb on one row is
  `connection.<Verb>(entity)`, a verb on the menu `connection.<Verb><Noun>()`.
- For **ordinary CRUD entities**, you usually need **no** extra methods — `LoadAll<T>/Save<T>/Delete<T>`
  already work. Only add a helper when there's a natural typed query (e.g. `LoadByName`, a filtered list)
  or a domain action the menu exposes.
- A RouterOS 7 action entity also gets a verbs block on its `TikLinkCommand<T>` node that forwards to these helpers —
  Step 9b; write the helper first.
- Decide from the wiki/menu: if the path documents an **action** (parameters in, rows out, nothing
  persisted), it wants a connection-extension verb; if it's a **table**, it doesn't.

```csharp
public static class FooConnectionExtensions
{
    public static IEnumerable<Foo> GetFoo(this ITikConnection connection, string something)
        => connection.LoadList<Foo>(
            connection.CreateParameter("param", something, TikCommandParameterFormat.NameValue));
}
```

## Step 8 — `ToString()` override

Add a `ToString()` when there's an obvious human-readable identity (name, address, host→value). Keep it
short and null-safe. Skip it for entities with no natural single-line summary. Example (`ToolPing`):
`return string.Format("{0} ....... {1}", Host, Time);`

## Step 9 — Write the file and validate

1. Write the `.cs` into the namespace-matching folder. SDK-style project auto-includes new files — no
   `.csproj` edit needed (confirm the project uses globbed compile items; these do).
2. Build: `dotnet build tik4net.objects/tik4net.objects.csproj`.
3. If a live router is available, smoke-test with the `mikrotik-tests` skill: a `LoadAll<NewEntity>()`
   round-trip (and a create/delete if writable), cleaning up after.
4. Show the user the generated class and note any fields you left as `string` that could be tightened, plus
   anything you couldn't resolve from wiki/router.

## Step 9b — Put it in the TikLink tree

TikLink is the menu tree over the mapper: `connection.Link.Ip.Firewall.Filter.LoadAll()` is
`connection.LoadAll<FirewallFilter>()`. Every RouterOS 7 entity gets its node there (ARCHITECTURE.md *Adding an entity*
rule 13; the design is in ARCHITECTURE.md *TikLink*). The tree is hand-maintained C# 14 extension members, and
`LinkTreeTests` holds every rule below, so a missing or wrong node fails the build.

**Which entities.** Every entity without `MaxRouterOs = "6"`. An entity only RouterOS 6 has gets **no** node — callers
reach it through `connection.Link.OfList<T>()` / `OfOrderedList<T>()` / `OfSingle<T>()`. Never park a RouterOS 7 entity
in `LinkTreeTests.NotYet`; it must stay empty.

**Finish Steps 4–5 first.** The node type is a public return type derived from the attributes, so `IsSingleton`,
`IsOrdered`, `SupportedOperations` and `LoadCommand` must be measured before you add the node — changing them later is a
breaking API change.

### What to create — the node type comes from the attributes

Take the first row that matches (the same order as `LinkTreeTests.RuleType`):

| `[TikEntity]` says | Property returns | `<summary>` wording |
|---|---|---|
| `LoadCommand = ""` (action: ping, monitor, torch) | `TikLinkCommand<T>` + a verbs block (below) | `The <c>/path</c> command; a result row is <see cref="T"/>.` |
| `IsSingleton`, `Set` supported | `TikLinkSingleton<T>` | `The <c>/path</c> settings, <see cref="T"/>.` |
| `IsSingleton`, no `Set` | `TikLinkReadOnlySingleton<T>` | `The <c>/path</c> settings, <see cref="T"/>.` |
| no Add / Set / Remove (`None`) | `TikLinkReadOnlyList<T>` | `The <c>/path</c> menu, rows of <see cref="T"/>.` |
| `Remove` alone | `TikLinkDeletableList<T>` | same as a list |
| `Set` alone | `TikLinkSettableList<T>` | same as a list |
| `IsOrdered` | `TikLinkOrderedList<T>` | same as a list |
| anything else (incl. Set + Remove without Add) | `TikLinkList<T>` | same as a list |

### Where it goes

- **File**: `tik4net.objects/Link/Tree/TikLink<TopMenu>Extensions.cs`, one per top-level menu (`/ip` →
  `TikLinkIpExtensions.cs`), namespace `tik4net.Link`. Add the entity's namespace to the file's `using`s.
- **Block**: inside the static class, the `extension(<parent node> <param>)` block of the **parent menu**. Properties in
  a block are in alphabetical order. The receiver depends on what the parent is:
  - a plain menu with no rows (`/ip/firewall`) → its sealed menu class: `extension(TikLinkIpFirewallMenu firewall)`;
  - a menu that has rows itself (`/interface`, `/ip/dhcp-server`, `/tool/romon`) → the parent entity's **closed node
    type**: `extension(TikLinkList<IpDhcpServer> dhcpServer)`, `extension(TikLinkSingleton<ToolRomon> romon)`;
  - the root (a new top-level menu) → `extension(TikLink link)`.
  The parameter is the parent's last segment in camelCase (`interfaceMenu` where the plain name is a keyword).
- **Missing parent menu** (no node for `/x/y` yet, and `/x/y` has no entity of its own): add, at the top of the same
  file, a `public sealed class TikLink<Chain>Menu : TikLinkMenu` — `<Chain>` is the PascalCase path joined with no dots
  (`/ip/ipsec/key` → `TikLinkIpIpsecKeyMenu`) — with the constructor and XML docs copied from a neighbouring menu class,
  its own router path in `base(connection, "/x/y")`;
  hang it on *its* parent as `public TikLink<Chain>Menu Y => new(x.InnerConnection);` with
  `<summary>The <c>/x/y</c> menu.</summary>`, and open an `extension(TikLink<Chain>Menu y)` block for its children.
  A menu class must lead to at least one entity or command and appear in the tree exactly once.
- **New top-level menu**: a new file `TikLink<Top>Extensions.cs`; copy `TikLinkPppExtensions.cs` as the template (header
  comment, menu class, `extension(TikLink link)` block, children block).

### The property

```csharp
/// <summary>The <c>/ip/firewall/raw</c> menu, rows of <see cref="FirewallRaw"/>.</summary>
public TikLinkOrderedList<FirewallRaw> Raw => new(firewall.InnerConnection);
```

- **Name** = the last path segment in PascalCase, `-` and `.` dropped (`registration-table` → `RegistrationTable`,
  `e-mail` → `EMail`) — the tree path must equal the `[TikEntity]` path segment by segment.
- **No hiding**: the name must not equal a member or verb of the node it hangs on (`InnerConnection`, `LoadAll`, `Save`,
  …) nor a sibling from another file (`NoChildHidesAMemberOfItsParent`). If it would, stop and ask the maintainer.
- **Aliases** (a node at a path other than the entity's) exist only in `LinkTreeTests.Aliases`, with the reason as a
  comment; `Tool.Ping` → `/ping` is the only one. Don't add one without the maintainer.
- The node adds **no behaviour**: `=> new(parent.InnerConnection)`, nothing else.

### Commands — the verbs block

A `TikLinkCommand<T>` node is useless without verbs. Add, in the same tree file, an
`extension(TikLinkCommand<T> <name>)` block (`<summary>The verbs of the <c>/path</c> command.</summary>`) whose
methods each forward **one-to-one** to the entity's `<Entity>ConnectionExtensions` helper from Step 7:

| Verb | Returns | Forwards to |
|---|---|---|
| `Execute(...)` | what the helper returns (`IList<T>` or one `T`) | the sync helper (`Ping`) |
| `ExecuteAsync(..., CancellationToken cancellationToken = default(CancellationToken))` | `Task<…>` | the `…Async` helper |
| `StreamAsync(..., CancellationToken)` inside `#if NET8_0_OR_GREATER` | `IAsyncEnumerable<T>` | the `…StreamAsync` helper — only for a monitor; `<remarks>` says it needs `TikConnectionCapability.Listen` |

Each verb carries `[RequiresUnreferencedCode(TikTrimming.MapperMessage)]` and
`[RequiresDynamicCode(TikTrimming.DynamicCodeMessage)]` (it goes through the mapper), the same parameters and
`<param>`/`<exception>` docs as the helper, and a `<summary>` ending in `<see cref="Helper.Method"/>`. **A verb the
helper lacks is added to the helper first**, never implemented in the tree. Copy `TikLinkCommand<ToolPing>` or
`TikLinkCommand<EthernetMonitor>`.

**A command with no entity** (`/system/reboot`, `/tool/wol`) is either a plain `TikLinkCommand` (no parameters, no
result: `new(parent.InnerConnection, "/path", static c => c.Verb(), static (c, ct) => c.VerbAsync(ct))`) or its own
`TikLink<Chain>Command` class (`InnerConnection` + `internal string CommandPath => "/path"`) with a verbs block. Add its
path to `LinkTreeTests.EntitylessCommands`. A helper class named `<Chain>CommandExtensions` must have its node
(`EveryCommandHelperClassHasItsNode`).

### Verify and publish

1. Regenerate the tree record and run the rules:
   ```bash
   TIK4NET_UPDATE_DOCS=1 dotnet test tik4net.unittests/tik4net.unittests.csproj --filter LinkTreeTests
   dotnet test tik4net.unittests/tik4net.unittests.csproj --filter "LinkTreeTests|TikLinkNodeTests|TikLinkCommandTests"
   ```
   Read the `Docs/link-tree.md` diff: one new row per node, the type you expected, nothing else changed.
2. A plain node needs no wiki edit (the wiki's *TikLink* page links `Docs/link-tree.md`). **New command verbs** are
   public API: show one in the *Run a command* section of the wiki's `TikLink.md` when the command is new in kind, and
   run `WikiSampleCompilationTests`.
3. No new integration test is needed for a node of an existing kind — `TikLinkTest` covers each node type on every
   transport. Add a case there only when you introduce a new kind of node or command.

## Step 10 — Add the two standard tests

Every new entity gets a minimal integration test so a router round-trip is exercised. **The `mikrotik-tests`
skill owns the test harness** — guards, cleanup, folder layout, how to run one transport or the matrix.
Follow it rather than reconstructing any of that here. Only the entity-specific conventions live below.

Two tests per entity, named for the entity:

| Test | Shape |
|---|---|
| `List<Entity>sWillNotFail` | `EnsureCommandAvailable("/api/path")`, then `LoadAll<T>()` is non-null |
| `Add<Entity>WillNotFail` | create with a `t4n`+GUID marker, reload by id, assert, delete in a `finally` |

For a **read-only or singleton** entity write only the List test — `LoadSingle<T>()` for a singleton,
`LoadAll<T>()` otherwise.

Guard with `EnsureCommandAvailable` first; a plain CRUD entity usually needs nothing else. Add a
capability or version guard only when the specific test depends on that feature — for a version, the measured bound:
`EnsureRouterOsHas<Entity>(nameof(Entity.Field))`, not a hand-written major version. There is deliberately no
transport-name skip — see the guard table in `mikrotik-tests`.

```powershell
Tools/probes/run-integration-tests.ps1 -Transport api -Filter "ClassName=tik4net.integrationtests.<Entity>Test"
```


## Output skeleton

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace tik4net.Objects.<Domain>
{
    /// <summary>
    /// <wiki summary, multi-line ok>
    /// </summary>
    [TikEntity("/<api/path>" /*, IsOrdered/IsSingleton/SupportedOperations as needed */)]
    public class <EntityName>
    {
        /// <summary>.id — primary key of row</summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>name</summary>
        [TikProperty("name", WinboxLabel = "Name")]
        public TikField<string?> Name { get; set; }

        // … writable properties (TikField<T?>, public get/set), enums where applicable …
        // … read-only properties (TikField<T?>, public get; private set;) …

        /// <summary>comment</summary>
        [TikProperty("comment")]
        public TikField<string?> Comment { get; set; }

        /// <summary>Human-readable identity.</summary>
        public override string? ToString() => Name.Value;
    }

    // Only when the menu is an action or needs a typed query:
    /// <summary>Connection extension class for <see cref="<EntityName>"/></summary>
    public static class <EntityName>ConnectionExtensions
    {
        // public static IEnumerable<EntityName> ... (this ITikConnection connection, ...) { ... }
    }
}
```

## Reference files

- Conventions: wiki `High-level-API-custom-entities`, `High-level-API-tools`.
- Attributes: `tik4net.objects/TikEntityAttribute.cs`, `TikPropertyAttribute.cs`, `TikEnumAttribute.cs`.
- Good entity exemplars: `Interface/InterfaceVlan.cs` (enums, R/O, defaults),
  `Ip/Firewall/FirewallFilter.cs` (ordered, big enum), `Tool/ToolPing.cs` (action entity + verb
  extension + ToString), `Log.cs` (read-only singleton-ish).
- MCP/router access: `mikrotik` skill (`mikrotik_call`) and `mikrotik_cli_complete` (Tab-completion /
  field+menu enumeration, backed by `tik4net/Cli/ITikCliCompletion.cs`); WinBox names: `mikrotik` skill
  RAW-TRACE section, or a `.jg` catalog via the `winbox-native-dev` skill.
- TikLink tree: ARCHITECTURE.md *TikLink* and rule 13; `tik4net.objects/Link/Tree/TikLinkPppExtensions.cs` (small
  branch template), `TikLinkToolExtensions.cs` (commands with verbs, entity-less command), `TikLinkInterfaceExtensions.cs`
  (children on a closed node type); rules in `tik4net.unittests/Objects/LinkTreeTests.cs`; record `Docs/link-tree.md`.
- Tests: `mikrotik-tests` skill; `tik4net.integrationtests/TestBase.cs` (guards), `tik4net.integrationtests/Interface/Bridge/InterfaceBridgeTest.cs` (List/Add shape).
</content>
</invoke>
