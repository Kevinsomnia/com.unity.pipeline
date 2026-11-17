using System.Collections.Generic;
using Unity.Pipeline.Commands;
using Unity.Pipeline.Editor.Authoring;
using Unity.Pipeline.Models;
using UnityEditor;
using UnityEngine;
using static Unity.Pipeline.Editor.Commands.CommandFailure;

namespace Unity.Pipeline.Editor.Commands.GameObjects
{
    /// <summary>
    /// Reads a transform in both spaces, lists children and siblings, and reorders a GameObject among its siblings.
    /// Sibling order decides uGUI draw and layout order, so an agent building UI needs it to put an object in the right place.
    /// </summary>
    static class TransformCommands
    {
        const string Group = "gameobject";

        // `component get_properties` gives local values and a raw quaternion.
        // This gives both spaces as Euler angles, in the shape `gameobject set_transform` takes back.
        [CliGroupCommand(Group,
            "Read a GameObject's local and world position/rotation(euler)/scale, its parent, sibling index and child count.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.ReadOnly)]
        internal static ExitCode GetTransform(CommandContext cmd,
            [CliArg("target", "Handle of the GameObject to read.", Required = true)] ObjectRef target)
        {
            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var go, out var error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);

            var transform = go.transform;
            cmd.Result.Write(new TransformStateResult
            {
                Target = ObjectResolver.Describe(go),
                Parent = transform.parent != null ? ObjectResolver.Describe(transform.parent.gameObject) : null,
                SiblingIndex = transform.GetSiblingIndex(),
                ChildCount = transform.childCount,
                LocalPosition = ToArray(transform.localPosition),
                LocalRotation = ToArray(transform.localEulerAngles),
                LocalScale = ToArray(transform.localScale),
                Position = ToArray(transform.position),
                Rotation = ToArray(transform.eulerAngles),
                LossyScale = ToArray(transform.lossyScale)
            });
            return ExitCode.Success;
        }

        // No world scale: Unity only exposes the read-only lossyScale, and dividing out the parent's scale is wrong under a rotated parent.
        [CliGroupCommand(Group,
            "Set a GameObject's world position/rotation(euler). Omitted channels are left unchanged. World scale is read-only in Unity; use " + CommandNames.GameobjectSetTransform + " for local scale. A GameObject in a prefab asset is saved to the prefab file; Ctrl+Z reverts it in memory, not the saved file.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.Idempotent, Revertible = true)]
        internal static ExitCode SetWorldTransform(CommandContext cmd,
            [CliArg("target", "Handle of the GameObject to modify.", Required = true)] ObjectRef target,
            [CliArg("position", "World position as [x,y,z].")] float[] position = null,
            [CliArg("rotation", "World rotation as Euler angles [x,y,z] in degrees.")] float[] rotation = null)
        {
            var error = GameObjectCommands.ValidateVector(position, "position") ?? GameObjectCommands.ValidateVector(rotation, "rotation");
            if (error != null)
                return Fail(cmd, ExitCode.InvalidUsage, error);

            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var go, out error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);

            var refusal = AssetTargets.Refusal(CommandNames.GameobjectSetWorldTransform, go);
            if (refusal != null)
                return Fail(cmd, ExitCode.InvalidUsage, refusal);

            using (new AuthoringUndoScope("Set World Transform"))
            {
                var transform = go.transform;
                Undo.RegisterCompleteObjectUndo(transform, "Set World Transform");

                if (position != null)
                    transform.position = GameObjectCommands.ToVector3(position);
                if (rotation != null)
                    transform.eulerAngles = GameObjectCommands.ToVector3(rotation);

                GameObjectCommands.MarkDirty(go);
                cmd.Result.Write(ObjectResolver.Describe(go));
            }
            AssetTargets.SaveIfAsset(go);

            return ExitCode.Success;
        }

        [CliGroupCommand(Group,
            "List a GameObject's direct children in sibling order, or its whole subtree, depth first, with recursive=true.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.ReadOnly)]
        internal static ExitCode GetChildren(CommandContext cmd,
            [CliArg("target", "Handle of the parent GameObject.", Required = true)] ObjectRef target,
            [CliArg("recursive", "Include every descendant, depth first, rather than only direct children. Default false.")] bool recursive = false,
            [CliArg("include-inactive", "Include children whose GameObject is inactive. Default true.")] bool includeInactive = true)
        {
            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var go, out var error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);

            WriteChildren(cmd, go.transform, recursive, includeInactive);
            return ExitCode.Success;
        }

        // The target stays in the listing, so one call answers both what the order is and where the target sits in it.
        [CliGroupCommand(Group,
            "List the GameObjects sharing a parent with the target, itself included, in sibling order. A scene root's siblings are the other roots of its scene.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.ReadOnly)]
        internal static ExitCode GetSiblings(CommandContext cmd,
            [CliArg("target", "Handle of the GameObject to list siblings around.", Required = true)] ObjectRef target,
            [CliArg("include-inactive", "Include siblings whose GameObject is inactive. Default true.")] bool includeInactive = true)
        {
            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var go, out var error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);

            foreach (var sibling in EnumerateSiblings(go.transform))
            {
                if (includeInactive || sibling.gameObject.activeSelf)
                    cmd.Result.WriteRecord(Describe(sibling));
            }

            return ExitCode.Success;
        }

        // The result reports the index the move landed on, so a clamped move is visible to the caller.
        [CliGroupCommand(Group,
            "Move a GameObject to a position among its siblings (uGUI draw and layout order). -1, or any index past the end, moves it last. Works on scene roots too.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.Idempotent, Revertible = true)]
        internal static ExitCode SetSiblingIndex(CommandContext cmd,
            [CliArg("target", "Handle of the GameObject to move.", Required = true)] ObjectRef target,
            [CliArg("index", "Zero-based position among its siblings. -1 (or past the end) moves it last.", Required = true)] int index)
        {
            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var go, out var error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);
            error = GameObjectCommands.AssetRestructureRefusal(go);
            if (error != null)
                return Fail(cmd, ExitCode.InvalidUsage, error);
            error = GameObjectCommands.InstanceRestructureRefusal(go);
            if (error != null)
                return Fail(cmd, ExitCode.Failed, error);

            using (new AuthoringUndoScope("Set Sibling Index"))
            {
                ApplySiblingIndex(go.transform, index);
                GameObjectCommands.MarkDirty(go);
            }

            cmd.Result.Write(Describe(go.transform));
            return ExitCode.Success;
        }

        // One call instead of one set_sibling_index per child, whose indexes would each depend on the moves before it.
        [CliGroupCommand(Group,
            "Reorder a GameObject's children by naming them in their new order. Children left out keep their relative order and follow the named ones.",
            Tags = new[] { "gameobjects" },
            Effect = CommandEffect.Idempotent, Revertible = true)]
        internal static ExitCode SetChildOrder(CommandContext cmd,
            [CliArg("target", "Handle of the parent GameObject.", Required = true)] ObjectRef target,
            [CliArg("children", "Child handles (path/guid/globalId/instanceId) in the order they should end up. Every entry must already be a child of the target.", Required = true)] string[] children)
        {
            var code = GameObjectCommands.TryResolveGameObject(target, "target", out var parent, out var error);
            if (code != ExitCode.Success)
                return Fail(cmd, code, error);
            error = GameObjectCommands.AssetRestructureRefusal(parent);
            if (error != null)
                return Fail(cmd, ExitCode.InvalidUsage, error);
            if (children == null || children.Length == 0)
                return Fail(cmd, ExitCode.InvalidUsage, "'children' must name at least one child to order.");

            // Resolve every entry before moving anything, so a bad handle leaves the order untouched.
            var orderedChildren = new List<Transform>(children.Length);
            for (int i = 0; i < children.Length; i++)
            {
                var argName = $"children[{i}]";
                code = GameObjectCommands.TryResolveGameObject(ObjectRefConverter.FromString(children[i]), argName, out var childGo, out error);
                if (code != ExitCode.Success)
                    return Fail(cmd, code, error);

                var child = childGo.transform;
                if (child.parent != parent.transform)
                    return Fail(cmd, ExitCode.InvalidUsage, $"'{argName}' ({child.name}) is not a child of {parent.name}.");
                if (orderedChildren.Contains(child))
                    return Fail(cmd, ExitCode.InvalidUsage, $"'{argName}' ({child.name}) is named more than once.");
                error = GameObjectCommands.InstanceRestructureRefusal(childGo);
                if (error != null)
                    return Fail(cmd, ExitCode.Failed, error);
                orderedChildren.Add(child);
            }

            using (new AuthoringUndoScope("Set Child Order"))
            {
                // Front to back: each move settles one slot, so the children already placed never shift.
                for (int i = 0; i < orderedChildren.Count; i++)
                    ApplySiblingIndex(orderedChildren[i], i);
                GameObjectCommands.MarkDirty(parent);
            }

            WriteChildren(cmd, parent.transform, recursive: false, includeInactive: true);
            return ExitCode.Success;
        }

        /// <summary>Move a transform among its siblings, with Undo. A negative index moves it last.</summary>
        internal static void ApplySiblingIndex(Transform transform, int index) =>
            Undo.SetSiblingIndex(transform, index < 0 ? int.MaxValue : index, "Set Sibling Index");

        // A scene root's siblings are the roots of its scene, which Unity returns in sibling order.
        static IEnumerable<Transform> EnumerateSiblings(Transform transform)
        {
            var parent = transform.parent;
            if (parent != null)
            {
                for (int i = 0; i < parent.childCount; i++)
                    yield return parent.GetChild(i);
                yield break;
            }

            var scene = transform.gameObject.scene;
            if (!scene.IsValid())
            {
                yield return transform;
                yield break;
            }

            foreach (var root in scene.GetRootGameObjects())
                yield return root.transform;
        }

        static void WriteChildren(CommandContext cmd, Transform parent, bool recursive, bool includeInactive)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (!includeInactive && !child.gameObject.activeSelf)
                    continue;

                cmd.Result.WriteRecord(Describe(child));
                if (recursive)
                    WriteChildren(cmd, child, true, includeInactive);
            }
        }

        static TransformNodeResult Describe(Transform transform)
        {
            var identity = ObjectResolver.Describe(transform.gameObject);
            return new TransformNodeResult
            {
                GlobalId = identity.GlobalId,
                AssetPath = identity.AssetPath,
                Guid = identity.Guid,
                FileId = identity.FileId,
                InstanceId = identity.InstanceId,
                HierarchyPath = identity.HierarchyPath,
                Type = identity.Type,
                Name = transform.name,
                SiblingIndex = transform.GetSiblingIndex(),
                ActiveSelf = transform.gameObject.activeSelf,
                ChildCount = transform.childCount
            };
        }

        static float[] ToArray(Vector3 value) => new[] { value.x, value.y, value.z };
    }
}
