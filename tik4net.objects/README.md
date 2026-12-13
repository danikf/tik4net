# tik4net.objects (O/R mapper)

The high-level, attribute-driven O/R mapper over [`tik4net`](../tik4net/README.md) — strongly typed
entities with full CRUD, change tracking and list merging.

| | |
|---|---|
| Target | `netstandard2.0;net10.0` |
| Ships as | part of the **`tik4net`** NuGet package (with `tik4net`) |
| Packable on its own | **No** — `IsPackable=false`; [`tik4net.package`](../tik4net.package/README.md) assembles the package |
| Runtime namespaces | `tik4net.Objects` — note the capital **O**, which differs from the project folder name; `tik4net.Link` for TikLink |

In 3.6.0 this shipped as a separate `tik4net.entities` package (the assembly was already
`tik4net.objects.dll`). Since 4.0 it is part of `tik4net` itself; consumers upgrading from 3.6.0 must **remove**
any `PackageReference` to `tik4net.entities`. The `tik4net.objects` ID on nuget.org is a third-party
republication, not this project.

## What is in here

- Entity classes (177 of them, listed in [`Docs/entity-catalog.md`](../Docs/entity-catalog.md)) under domain folders — `Ip/`, `Interface/`, `TikSystem/`, `Tool/`, `Ppp/`, …
- `TikEntityAttribute`, `TikPropertyAttribute`, `TikEnumAttribute` — the mapping surface.
- `TikEntityMetadataCache` → `TikEntityMetadata` → `TikEntityPropertyAccessor` — reflection is done
  once and cached; value conversion lives in the accessor.
- `TikConnectionExtensions` — `LoadAll`/`LoadList`/`LoadSingle`/`LoadById`/`Save`/`Delete`/`Move`, the
  async and monitor variants, and the bulk `SaveListDifferences`/`CreateMerge` pair.
- `TikListSyncPlanner` / `TikListSync` — the ordering pass both list writers share: minimal `/move`s, new
  rows created in place with `place-before`, dynamic rows left alone.
- `Link/` — **TikLink**, the menu tree over the mapper (`connection.Link.Ip.Firewall.Filter.LoadAll()`): the node
  types, and in `Link/Tree/` one file of C# 14 extension members per top-level menu, with the command verbs
  (`Link.Tool.Ping.Execute(…)`). Each verb is one call of the mapper. The whole tree is listed in
  [`Docs/link-tree.md`](../Docs/link-tree.md); see [ARCHITECTURE.md](../ARCHITECTURE.md#tiklink--tik4netobjectslink).
- `Tracking/` — `TikChangeTracker` and `TikSnapshot` attach proplist-aware snapshots to loaded entities
  through a `ConditionalWeakTable`, so `Save` sends only the fields that changed.

## Adding an entity

Prefer the **`entity-generator` skill** — it scaffolds from a live router and applies the conventions.
They are documented in [ARCHITECTURE.md](../ARCHITECTURE.md#adding-an-entity).

Three rules that cause failures when missed:

- `Id` is always `[TikProperty(".id", IsReadOnly = true, IsMandatory = true)]`.
- Every other mapped property is a `TikField<T?>` or a `TikNegatableField<T?>`; anything else is refused when the
  entity is first used.
- A RouterOS 7 entity gets its node in the TikLink tree; `LinkTreeTests` fails until it has one.

## Careful

`TikChangeTracker` and the `Save` default-versus-unset rules encode deliberate, non-obvious semantics.
A tidy-up there changes observable behaviour.
