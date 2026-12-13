# Koto Engine: file formats

Every asset a person or Claude edits is text: JSON with a JSON Schema (draft 2020-12) in `engine/schemas/`. Each file
names its format and version in `format`, such as `koto.scene/0`; a breaking change bumps the number and ships a
migration. Files may carry a `$schema` path so editors such as VS Code and Rider check them as you type.

Everything is named by GUID (lower-case, 8-4-4-4-12). References between files use `{ "guid": "...", "path": "..." }`:
the GUID is the truth, the path is a hint for people. Public files refer to canon content by GUID or path only.

## Schemas in M0

| Extension | Schema | Holds |
|---|---|---|
| `.kotoproj` | `kotoproj.schema.json` | Project: name, version, startup scene, scripts project, content roots (`canon/` is optional), build targets, input map, sim tick rate |
| `.kscene` | `kscene.schema.json` | Scene: settings (seed, gravity field, land), entities, prefab instances with overrides |
| `.kprefab` | `kprefab.schema.json` | Prefab: root, entity tree, nested prefab instances, variant base and its overrides |
| `.kmat` | `kmat.schema.json` | Material: a WGSL shader or a `.kgraph`, never both; parameters; textures by GUID |
| `.kphys` | `kphys.schema.json` | Physics material, SI units: density, stiffness, yield, break, friction, restitution, viscosity, field response |
| — | `common.schema.json` | Shared: guid, asset reference, vec3, quat, transform, entity, components, override, prefab instance |

Entities hold components by type name (`Transform`, `RigidBody`...). The schema checks the shape and the `Transform`;
each component's own fields are checked by its C# type when it exists (M1 onwards).

A prefab instance in a scene stores only what it changes: `overrides` (entity id inside the prefab, component, field
path, value), `removedEntities` and `addedEntities`. Changing the prefab changes every scene that uses it.

## Later formats

`.kgraph` (operator graphs), `.gfield` (gravity and wind field), `.kland` (land chunks), `.meta` (import sidecar),
`.krep` (replay), `.kreport` (session report), `.kpak` (cooked build data) and the net protocol get their schemas or
layouts in the milestone that first reads them.

## Bars

`engine/tests/Koto.Formats.Tests` loads every schema, validates every Koto file under `game/` against its schema,
checks that ids are unique, and checks that each file in its `invalid/` folder is rejected. Add a schema and a
valid test file and an invalid one together.
