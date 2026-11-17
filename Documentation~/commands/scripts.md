---
uid: scripts
---
# Script commands

Explore commands to create and attach C# scripts, and read and write serialized fields.

Commands for creating C# script files, attaching MonoBehaviours to GameObjects, and reading/writing serialized fields. Writing a `.cs` file does not make its type available — Unity must import and compile it (a domain reload) first. The flow is: `script create` → `script recompile` → poll `script recompile_status` (until completed/up_to_date) → `script attach`.

### `script create`
Create a new C# script (default base class MonoBehaviour) from a template under the authoring root. NOTE: the type does not exist until a recompile completes — to attach it, call recompile, poll `script recompile_status`, then `script attach`.

| **Parameter** | **Required** | **Default** | **Description** |
| :--- | :--- | :--- | :--- |
| `name` | Yes | None | Class/file name without extension, for example, PlayerController. Must be a valid C# identifier. |
| `path` | No | `–` | Folder (relative to the authoring root; the Assets/ prefix is optional) to write the .cs into. Defaults to the authoring root. |
| `namespace` | No | `–` | Optional namespace to wrap the class in. Omit for the global namespace. |
| `base-class` | No | `MonoBehaviour` | Base class to derive from. Defaults to MonoBehaviour. |
| `overwrite` | no | `false` | Overwrite the file if it already exists. Defaults to false (an existing file is an error). |

**Returns:** `AuthoringResult` of the new `MonoScript` asset (with `assetPath`).
**Fails:** `InvalidUsage` for an empty or invalid class name, or a `path` outside the authoring root; `NotFound` when the destination folder doesn't exist; `Failed` when the file exists and `overwrite` is false.
**Notes:** Does not trigger a recompile; the created type is not usable until a recompile completes (poll `script recompile_status`).

### `script attach`
Add a MonoBehaviour to a GameObject by its (compiled) type name OR by its script asset path. Provide exactly one of 'type' or 'script'. If the type isn't compiled yet, returns a recoverable error: recompile, poll `script recompile_status`, then retry.

| **Parameter** | **Required** | **Default** | **Description** |
| :--- | :--- | :--- | :--- |
| `target` | Yes | None | Reference to the GameObject to add the component to (globalId/path/guid/instanceId/hierarchyPath). |
| `type` | No | `–` | Component type name to add, for example, PlayerController or Game.Player.PlayerController. Must already be compiled. Mutually exclusive with 'script'. |
| `script` | No | `–` | Script asset path, for example, 'Assets/Pool/Scripts/CueShooter.cs'. The backing class is resolved via MonoScript.GetClass(), so the class name may differ from the filename. Mutually exclusive with 'type'. |

**Returns:** `AuthoringResult` of the new component.
**Fails:** `InvalidUsage` when both or neither of `type` and `script` are given, or `target` isn't a GameObject; `NotFound` when `target` doesn't resolve or no `MonoScript` is at `script`; `Failed` when the type isn't compiled yet (the error says to recompile, poll `script recompile_status`, then retry), isn't a concrete MonoBehaviour, or Unity refuses the component.
**Notes:** Undo-able. Provide exactly one of `type` or `script`.

### `component set_field`
Set a serialized field on a component/asset. Supports primitives, enums, Vector/Color/Rect/Bounds and their Int variants, LayerMask, RenderingLayerMask, Hash128, object references (value = an ObjectRef: asset by guid/fileId/path or scene object by instanceId/hierarchyPath), [Serializable] structs/classes (value = an object of their fields), whole arrays/lists, and array elements via 'name.Array.data[i]' (or 'name.Array.size' to resize). An asset target is saved to its file; Ctrl+Z reverts the value in memory, not the saved file.

| **Parameter** | **Required** | **Default** | **Description** |
| :--- | :--- | :--- | :--- |
| `target` | Yes | None | Reference to the component or asset to modify (globalId/path/guid/instanceId/hierarchyPath). May be a GameObject when 'component' is given. |
| `field` | Yes | None | SerializedProperty path, for example, 'speed', 'settings.speed', or 'waypoints.Array.data[0]'. |
| `value` | Yes | None | JSON value to assign. Vectors, colors and rects as {"x":1,"y":2}, [1,2] or "1,2" (whole numbers for the Int variants). A struct/class as an object of the fields to change. Enums by name ([Flags]: "A\|B") or underlying value. A LayerMask or RenderingLayerMask by layer names ("Default\|UI") or its bits. A char as a one-character string, a Hash128 as its 32 hex digits. For object references pass an ObjectRef object (or null to clear). |
| `component` | No | `–` | Component type name on the target GameObject, such as `Rigidbody`. Use when 'target' is a GameObject; omit when 'target' is already a component handle. |

**Returns:** `AuthoringResult` of the modified component or asset.
**Fails:** `NotFound` when `target`, the `component` type, a matching component, or `field` doesn't exist; `InvalidUsage` when `target` is a GameObject and `component` is omitted, has several components of that type (the error lists their instanceIds), or is an asset given a `component`, or is an asset outside the authoring root, or is an asset inside a transactional `job batch` (`not_batchable_transactional`), or when an object reference doesn't resolve or its type doesn't fit the field (the error names both types). Nothing changes when it fails.
**Notes:** Undo-able. An asset target (a `.asset` file, or a component on a prefab asset) is saved to its file, and only that file; a scene object's scene is marked dirty and left for you to save. On an asset target, Ctrl+Z restores the previous value in memory only: the file keeps the edited value until the asset is saved again. An object reference to an asset whose main asset doesn't fit the field takes the one sub-asset at that path that does, so a texture's path fills a Sprite field with its Sprite; when several fit (a sliced sprite sheet), it fails and lists each one's `guid` and `fileId`. A `target` path of the form `Assets/UI/Screen.prefab:Canvas/Header` addresses a GameObject inside a prefab asset; refer to [Receiving objects](../authoring-commands.md#receiving-objects-objectref).

### `component get_fields`
Read serialized fields of a component/asset. Returns each top-level field's name, type and value (object references are returned as re-usable handles). Pass 'field' to read a single SerializedProperty path. Pass detail='value' to return just the value(s) — a token-efficient read for scalars.

| **Parameter** | **Required** | **Default** | **Description** |
| :--- | :--- | :--- | :--- |
| `target` | Yes | None | Reference to the component or asset to read (globalId/path/guid/instanceId/hierarchyPath). May be a GameObject when 'component' is given. |
| `field` | No | `–` | Optional single SerializedProperty path to read, such as `speed` or `items.Array.data[0]`. Omit to read all top-level fields. |
| `component` | No | `–` | Component type name on the target GameObject, such as `Rigidbody`. Use when 'target' is a GameObject; omit when 'target' is already a component handle. |
| `detail` | No | `full` | `full` for a descriptor per field `{name,path,propertyType,isArray,arrayLength,value}`; `value` for just the value(s): the raw value for a single `field`, or a `{name: value}` map for all fields. |

**Returns:** depends on `field` and `detail`:

| **Field** | **`detail=full` (default)** | **`detail=value`** |
| :--- | :--- | :--- |
| With `field` | One descriptor `{ name, path, propertyType, isArray, arrayLength, value }` | The raw value |
| Without `field` | One descriptor record per top-level field | One `{ name: value }` map |

**Fails:** as `component set_field`, and `NotFound` when `field` doesn't exist.
**Notes:** A LayerMask or RenderingLayerMask reads as its layer names, such as `"Default, UI"`, or as its bits when a layer in it has no name, as in Everything; `component set_field` takes either.

## Additional resources

- [Command reference](../command-reference.md)
- [Connectivity](../connectivity.md)
