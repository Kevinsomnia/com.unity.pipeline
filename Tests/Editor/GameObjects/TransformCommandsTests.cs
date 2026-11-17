using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Pipeline.Commands;
using Unity.Pipeline.Editor.Commands.GameObjects;
using Unity.Pipeline.Models;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unity.Pipeline.Tests.Editor.GameObjects
{
    /// <summary>
    /// Sibling order decides uGUI draw and layout order, so the ordering cases assert the whole resulting order rather than one index.
    /// </summary>
    class TransformCommandsTests
    {
        private const string PrefabPath = "Assets/TransformCommandsTests.prefab";

        private readonly List<GameObject> m_Spawned = new List<GameObject>();

        private GameObject Track(GameObject go)
        {
            m_Spawned.Add(go);
            return go;
        }

        private static ObjectRef RefTo(Object obj) => new ObjectRef { InstanceId = PipelineUtils.GetObjectId(obj) };

        private static Object Resolve(AuthoringResult identity) => PipelineUtils.IdToObject(identity.InstanceId.Value);

        /// <summary>A parent with the named children, in the order given.</summary>
        private GameObject Family(string prefix, params string[] childNames)
        {
            var parent = Track(new GameObject(prefix));
            foreach (var childName in childNames)
            {
                var child = Track(new GameObject(childName));
                child.transform.SetParent(parent.transform);
            }

            return parent;
        }

        private GameObject PrefabAsset(params string[] childNames) => PrefabUtility.SaveAsPrefabAsset(Family("Prefab_CLI", childNames), PrefabPath);

        private GameObject PrefabInstance(params string[] childNames)
        {
            var instance = Track((GameObject)PrefabUtility.InstantiatePrefab(PrefabAsset(childNames)));
            instance.name = "Instance_CLI";
            return instance;
        }

        private static string[] ChildNames(Transform parent) =>
            Enumerable.Range(0, parent.childCount).Select(i => parent.GetChild(i).name).ToArray();

        private static string PathOf(GameObject parent, string childName) => $"/{parent.name}/{childName}";

        private static RecordingCommandHost Run(Func<CommandContext, ExitCode> command)
        {
            var host = new RecordingCommandHost();
            var exitCode = command(host.Context);
            Assert.AreEqual(ExitCode.Success, exitCode, string.Join("\n", host.LoggedErrors));
            return host;
        }

        private static RecordingCommandHost RunExpecting(ExitCode expected, Func<CommandContext, ExitCode> command)
        {
            var host = new RecordingCommandHost();
            Assert.AreEqual(expected, command(host.Context));
            Assert.IsNotEmpty(host.LoggedErrors, "a failure says why on the error log");
            return host;
        }

        private static TransformNodeResult[] Rows(RecordingCommandHost host) => host.Records.Cast<TransformNodeResult>().ToArray();

        private static string[] RowNames(RecordingCommandHost host) => Rows(host).Select(row => row.Name).ToArray();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in m_Spawned)
            {
                if (go != null)
                    Object.DestroyImmediate(go);
            }

            m_Spawned.Clear();
            AssetDatabase.DeleteAsset(PrefabPath);
        }

        [Test]
        public void GetTransform_ReportsBothSpacesAndHierarchy()
        {
            var parent = Track(new GameObject("XformParent_CLI"));
            var child = Track(new GameObject("XformChild_CLI"));
            // Parented first: SetParent preserves world values, so scaling the parent afterwards is what leaves the child scaled.
            child.transform.SetParent(parent.transform);
            parent.transform.position = new Vector3(10f, 0f, 0f);
            parent.transform.localScale = new Vector3(2f, 2f, 2f);
            child.transform.localPosition = new Vector3(1f, 0f, 0f);

            var state = (TransformStateResult)Run(cmd => TransformCommands.GetTransform(cmd, RefTo(child))).Result;

            Assert.AreEqual(1f, state.LocalPosition[0], 0.001f, "local position is reported as authored");
            Assert.AreEqual(12f, state.Position[0], 0.001f, "world position folds in the parent's scale and offset");
            Assert.AreEqual(2f, state.LossyScale[0], 0.001f);
            Assert.AreEqual(0, state.SiblingIndex);
            Assert.AreEqual(0, state.ChildCount);
            Assert.AreEqual(parent, Resolve(state.Parent), "the parent is named by identity");
        }

        [Test]
        public void GetTransform_SceneRoot_HasNoParent()
        {
            var go = Track(new GameObject("XformRoot_CLI"));

            var state = (TransformStateResult)Run(cmd => TransformCommands.GetTransform(cmd, RefTo(go))).Result;

            Assert.IsNull(state.Parent, "a scene root reports no parent rather than an empty identity");
        }

        [Test]
        public void SetWorldTransform_PositionAndRotation_Apply()
        {
            var parent = Track(new GameObject("WorldParent_CLI"));
            parent.transform.position = new Vector3(5f, 0f, 0f);
            var child = Track(new GameObject("WorldChild_CLI"));
            child.transform.SetParent(parent.transform);

            Run(cmd => TransformCommands.SetWorldTransform(cmd, RefTo(child),
                position: new[] { 1f, 2f, 3f },
                rotation: new[] { 0f, 90f, 0f }));

            Assert.AreEqual(new Vector3(1, 2, 3), child.transform.position);
            Assert.AreEqual(-4f, child.transform.localPosition.x, 0.001f, "the local value backs out the parent offset");
            Assert.AreEqual(90f, child.transform.eulerAngles.y, 0.01f);
        }

        [Test]
        public void SetWorldTransform_BadVector_ChangesNothing()
        {
            var go = Track(new GameObject("WorldBad_CLI"));

            RunExpecting(ExitCode.InvalidUsage, cmd => TransformCommands.SetWorldTransform(cmd, RefTo(go),
                position: new[] { 1f, 2f, 3f },
                rotation: new[] { 90f }));

            Assert.AreEqual(Vector3.zero, go.transform.position, "a bad channel is caught before the good one applies");
        }

        [Test]
        public void SetWorldTransform_IsUndone()
        {
            var go = Track(new GameObject("WorldUndo_CLI"));

            Run(cmd => TransformCommands.SetWorldTransform(cmd, RefTo(go), position: new[] { 7f, 7f, 7f }));
            Assert.AreEqual(new Vector3(7, 7, 7), go.transform.position);

            Undo.PerformUndo();
            Assert.AreEqual(Vector3.zero, go.transform.position, "Undo should revert the world move");
        }

        [Test]
        public void SetWorldTransform_PrefabAsset_SavesTheFile()
        {
            var prefab = PrefabAsset("A");

            Run(cmd => TransformCommands.SetWorldTransform(cmd, RefTo(prefab.transform.GetChild(0).gameObject), position: new[] { 7f, 0f, 0f }));

            Assert.IsFalse(EditorUtility.IsDirty(prefab.transform.GetChild(0)), "the change is on disk, not only in memory");
            StringAssert.Contains("m_LocalPosition: {x: 7, y: 0, z: 0}", File.ReadAllText(PrefabPath));
        }

        [Test]
        public void GetChildren_ListsDirectChildrenInSiblingOrder()
        {
            var parent = Family("Kids_CLI", "A", "B", "C");

            var host = Run(cmd => TransformCommands.GetChildren(cmd, RefTo(parent)));

            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, RowNames(host));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, Rows(host).Select(row => row.SiblingIndex).ToArray());
        }

        [Test]
        public void GetChildren_Recursive_WalksTheSubtreeDepthFirst()
        {
            var parent = Family("Deep_CLI", "A", "B");
            var grandchild = Track(new GameObject("A1"));
            grandchild.transform.SetParent(parent.transform.GetChild(0));

            var host = Run(cmd => TransformCommands.GetChildren(cmd, RefTo(parent), recursive: true));

            CollectionAssert.AreEqual(new[] { "A", "A1", "B" }, RowNames(host));
            Assert.AreEqual(1, Rows(host)[0].ChildCount, "a branch reports its child count");
        }

        [Test]
        public void GetChildren_CanSkipInactive()
        {
            var parent = Family("Skip_CLI", "A", "B");
            parent.transform.GetChild(0).gameObject.SetActive(false);

            var all = Run(cmd => TransformCommands.GetChildren(cmd, RefTo(parent)));
            var visible = Run(cmd => TransformCommands.GetChildren(cmd, RefTo(parent), includeInactive: false));

            Assert.AreEqual(2, all.Records.Count, "inactive children are listed by default");
            CollectionAssert.AreEqual(new[] { "B" }, RowNames(visible));
        }

        [Test]
        public void GetSiblings_ListsTheTargetAmongTheRest()
        {
            var parent = Family("Sibs_CLI", "A", "B", "C");
            var middle = parent.transform.GetChild(1).gameObject;

            var host = Run(cmd => TransformCommands.GetSiblings(cmd, RefTo(middle)));

            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, RowNames(host), "the target is listed rather than filtered out");
            Assert.AreEqual(1, Rows(host).Single(row => row.Name == "B").SiblingIndex);
        }

        [Test]
        public void GetSiblings_SceneRoot_ListsTheScenesRoots()
        {
            var go = Track(new GameObject("RootSib_CLI"));

            var host = Run(cmd => TransformCommands.GetSiblings(cmd, RefTo(go)));

            Assert.Contains("RootSib_CLI", RowNames(host), "a root's siblings are the scene's roots, the target among them");
        }

        [Test]
        public void SetSiblingIndex_MovesWithinTheParent()
        {
            var parent = Family("Move_CLI", "A", "B", "C");
            var last = parent.transform.GetChild(2).gameObject;

            var moved = (TransformNodeResult)Run(cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(last), 0)).Result;

            CollectionAssert.AreEqual(new[] { "C", "A", "B" }, ChildNames(parent.transform));
            Assert.AreEqual(0, moved.SiblingIndex, "the result reports where the move landed");
        }

        [Test]
        public void SetSiblingIndex_NegativeMovesLast()
        {
            var parent = Family("Last_CLI", "A", "B", "C");
            var first = parent.transform.GetChild(0).gameObject;

            Run(cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(first), -1));

            CollectionAssert.AreEqual(new[] { "B", "C", "A" }, ChildNames(parent.transform));
        }

        [Test]
        public void SetSiblingIndex_PastTheEndClampsRatherThanFailing()
        {
            var parent = Family("Clamp_CLI", "A", "B");
            var first = parent.transform.GetChild(0).gameObject;

            var moved = (TransformNodeResult)Run(cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(first), 99)).Result;

            Assert.AreEqual(1, moved.SiblingIndex, "the reported index is the one it landed on, not the one asked for");
            CollectionAssert.AreEqual(new[] { "B", "A" }, ChildNames(parent.transform));
        }

        [Test]
        public void SetSiblingIndex_IsUndone()
        {
            var parent = Family("MoveUndo_CLI", "A", "B", "C");

            Run(cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(parent.transform.GetChild(2).gameObject), 0));
            CollectionAssert.AreEqual(new[] { "C", "A", "B" }, ChildNames(parent.transform));

            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, ChildNames(parent.transform), "Undo should restore the order");
        }

        [Test]
        public void SetSiblingIndex_SceneRoot_IsUndone()
        {
            var first = Track(new GameObject("RootUndoA_CLI"));
            var second = Track(new GameObject("RootUndoB_CLI"));
            var firstIndex = first.transform.GetSiblingIndex();

            Run(cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(second), firstIndex));
            Assert.AreEqual(firstIndex, second.transform.GetSiblingIndex());

            Undo.PerformUndo();
            Assert.AreEqual(firstIndex, first.transform.GetSiblingIndex(), "Undo should restore the order of scene roots too");
        }

        [Test]
        public void SetSiblingIndex_PrefabAsset_IsRefused()
        {
            var prefab = PrefabAsset("A", "B");

            RunExpecting(ExitCode.InvalidUsage, cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(prefab.transform.GetChild(1).gameObject), 0));

            CollectionAssert.AreEqual(new[] { "A", "B" }, ChildNames(prefab.transform));
        }

        [Test]
        public void SetSiblingIndex_ChildInheritedFromPrefab_IsRefused()
        {
            var instance = PrefabInstance("A", "B");

            RunExpecting(ExitCode.Failed, cmd => TransformCommands.SetSiblingIndex(cmd, RefTo(instance.transform.GetChild(1).gameObject), 0));

            CollectionAssert.AreEqual(new[] { "A", "B" }, ChildNames(instance.transform));
        }

        [Test]
        public void SetChildOrder_PrefabInstance_MovesOnlyAddedChildren()
        {
            var instance = PrefabInstance("A", "B");
            Track(new GameObject("Added")).transform.SetParent(instance.transform);

            Run(cmd => TransformCommands.SetChildOrder(cmd, RefTo(instance), new[] { PathOf(instance, "Added") }));
            CollectionAssert.AreEqual(new[] { "Added", "A", "B" }, ChildNames(instance.transform));

            RunExpecting(ExitCode.Failed, cmd => TransformCommands.SetChildOrder(cmd, RefTo(instance), new[] { PathOf(instance, "Added"), PathOf(instance, "B") }));
            CollectionAssert.AreEqual(new[] { "Added", "A", "B" }, ChildNames(instance.transform));
        }

        [Test]
        public void SetChildOrder_NamedChildrenLeadAndTheRestFollow()
        {
            var parent = Family("Order_CLI", "A", "B", "C", "D");

            var host = Run(cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new[] { PathOf(parent, "C"), PathOf(parent, "A") }));

            CollectionAssert.AreEqual(new[] { "C", "A", "B", "D" }, ChildNames(parent.transform),
                "unnamed children keep their relative order behind the named ones");
            CollectionAssert.AreEqual(new[] { "C", "A", "B", "D" }, RowNames(host));
        }

        [Test]
        public void SetChildOrder_FullOrder_Applies()
        {
            var parent = Family("FullOrder_CLI", "A", "B", "C");

            Run(cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new[] { PathOf(parent, "B"), PathOf(parent, "C"), PathOf(parent, "A") }));

            CollectionAssert.AreEqual(new[] { "B", "C", "A" }, ChildNames(parent.transform));

            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, ChildNames(parent.transform), "one Undo step should revert every move");
        }

        [Test]
        public void SetChildOrder_RejectsANonChild()
        {
            var parent = Family("Reject_CLI", "A");
            var stranger = Track(new GameObject("Stranger_CLI"));

            RunExpecting(ExitCode.InvalidUsage, cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new[] { "/" + stranger.name }));
        }

        [Test]
        public void SetChildOrder_RejectsADuplicate()
        {
            var parent = Family("Dupe_CLI", "A", "B");

            RunExpecting(ExitCode.InvalidUsage,
                cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new[] { PathOf(parent, "A"), PathOf(parent, "A") }));
        }

        [Test]
        public void SetChildOrder_RejectsAnEmptyList()
        {
            var parent = Family("Empty_CLI", "A");

            RunExpecting(ExitCode.InvalidUsage, cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new string[0]));
        }

        // Every handle resolves before anything moves, so a bad one must leave the order untouched.
        [Test]
        public void SetChildOrder_BadHandle_LeavesTheOrderAlone()
        {
            var parent = Family("Atomic_CLI", "A", "B", "C");

            RunExpecting(ExitCode.NotFound,
                cmd => TransformCommands.SetChildOrder(cmd, RefTo(parent), new[] { PathOf(parent, "C"), "/__no_such_object__" }));

            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, ChildNames(parent.transform));
        }

        [Test]
        public void SetParent_WithSiblingIndex_LandsAtThatIndex()
        {
            var parent = Family("Adopt_CLI", "A", "B", "C");
            var newcomer = Track(new GameObject("New_CLI"));

            Run(cmd => GameObjectCommands.SetParent(cmd, RefTo(newcomer), RefTo(parent), siblingIndex: 1));

            CollectionAssert.AreEqual(new[] { "A", "New_CLI", "B", "C" }, ChildNames(parent.transform),
                "reparenting appends by default, so the index has to place it");

            Undo.PerformUndo();
            Assert.IsNull(newcomer.transform.parent, "one Undo step should revert the reparent and its placement");
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, ChildNames(parent.transform));
        }

        [Test]
        public void SetParent_WithoutSiblingIndex_StillAppends()
        {
            var parent = Family("Append_CLI", "A", "B");
            var newcomer = Track(new GameObject("Tail_CLI"));

            Run(cmd => GameObjectCommands.SetParent(cmd, RefTo(newcomer), RefTo(parent)));

            CollectionAssert.AreEqual(new[] { "A", "B", "Tail_CLI" }, ChildNames(parent.transform));
        }
    }
}
