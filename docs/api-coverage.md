# UnityEngine API coverage

This page tracks which UnityEngine API types and members the game bundles call, and whether the port has a shim for each one.

## How it is populated

Run the audit against a bundle:

```sh
uwp api-audit <bundle.unity3d>                       # human-readable report
uwp api-audit <bundle.unity3d> --json               # machine-readable report
uwp api-audit <bundle.unity3d> --markdown docs/api-coverage.md
```

The audit opens every `.dll` entry embedded in the bundle with `System.Reflection.Metadata` (no code is loaded or run). It collects `TypeReference` and `MemberReference` rows whose resolution scope is `UnityEngine` or a `UnityEngine.*` assembly, groups members by type, and records the arity of each method (fields have no arity). It also lists the referenced assemblies with versions (for example `mscorlib 2.0.0.0`) and the game's own `MonoBehaviour`-derived types.

`--markdown <path>` **appends** a new dated section to the file, creating it if needed. Each run adds its own section, so re-running on the same bundle produces duplicate rows; remove the older section first. Edit the `Shim status` column by hand as shims land.

## Table template

Each section uses this table:

| Type | Member | Used by bundles | Shim status |
|------|--------|-----------------|-------------|
| UnityEngine.Debug | Log/1 | bundle.unity3d:Assembly-CSharp.dll | unreviewed |

- **Type**: fully qualified UnityEngine type (nested types use `+`).
- **Member**: method as `Name/arity`, or a field name.
- **Used by bundles**: `<bundle>:<game assembly>` pairs that reference the member.
- **Shim status**: `unreviewed` (generated default), `missing`, `partial`, or `done`.

## Notes

- Member call sites are not counted; the table reflects which members are referenced, not how often.
- Generic instantiations (`TypeSpec` parents) are not resolved and are not listed.
- Entries that are not valid managed PE images are reported as skipped in the command output.

## Sections

_No audits recorded yet. Run `uwp api-audit <bundle.unity3d> --markdown docs/api-coverage.md` to populate._
