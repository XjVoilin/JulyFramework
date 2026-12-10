using System;
using System.Collections.Generic;
using July.TalentTree;
using NUnit.Framework;

namespace July.TalentTree.Tests
{
    [TestFixture]
    public sealed class TalentTreeRuntimeTests
    {
        private sealed class FakeConditionEvaluator : ITalentConditionEvaluator
        {
            private readonly Dictionary<int, int> _blockedReasonByNode = new Dictionary<int, int>();

            public void Block(int nodeId, int reasonCode) => _blockedReasonByNode[nodeId] = reasonCode;
            public void Unblock(int nodeId) => _blockedReasonByNode.Remove(nodeId);

            public bool Evaluate(int nodeId, out int reasonCode)
            {
                if (_blockedReasonByNode.TryGetValue(nodeId, out reasonCode))
                {
                    return false;
                }

                reasonCode = 0;
                return true;
            }
        }

        private sealed class FakeCostProvider : ITalentCostProvider
        {
            public int Currency;
            public int CostPerLevel = 10;
            public bool ForceConsumeFailure;
            public int TryConsumeCallCount;

            public bool CanAfford(int nodeId, int currentLevel)
            {
                return Currency >= CostPerLevel;
            }

            public bool TryConsume(int nodeId, int currentLevel)
            {
                TryConsumeCallCount++;
                if (ForceConsumeFailure || Currency < CostPerLevel)
                {
                    return false;
                }

                Currency -= CostPerLevel;
                return true;
            }
        }

        [Test]
        public void TryUpgrade_MultiLevelNode_TransitionsAvailableToMaxed()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .Build();
            var cost = new FakeCostProvider { Currency = 25, CostPerLevel = 10 };
            var runtime = new TalentTreeRuntime(graph, costProvider: cost);

            Assert.AreEqual(1, runtime.CountAvailableNodes());
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(1, runtime.GetLevel(1));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(1).State);

            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(2, runtime.GetLevel(1));
            Assert.AreEqual(TalentNodeState.Maxed, runtime.GetNodeSnapshot(1).State);
            Assert.AreEqual(0, runtime.CountAvailableNodes());

            Assert.IsFalse(runtime.TryUpgrade(1, out var failState));
            Assert.AreEqual(TalentNodeState.Maxed, failState);
            Assert.AreEqual(5, cost.Currency);
        }

        [Test]
        public void Prerequisites_AllAndAnyModesWithMinLevel_EvaluateCorrectly()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .AddNode(2, maxLevel: 2)
                .AddNode(3, maxLevel: 1, TalentPrereqMode.All, new[]
                {
                    new TalentPrerequisite(1, 2),
                    new TalentPrerequisite(2, 1)
                })
                .AddNode(4, maxLevel: 1, TalentPrereqMode.Any, new[]
                {
                    new TalentPrerequisite(1, 2),
                    new TalentPrerequisite(2, 2)
                })
                .Build();

            var runtime = new TalentTreeRuntime(graph);

            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(3).State);
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(4).State);

            // Upgrade 1 to level 1 -> neither 3 nor 4 unlocked yet.
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(3).State);
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(4).State);

            // Upgrade 1 to level 2 -> node 4 (Any) unlocks, node 3 (All) still locked waiting on node 2.
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(3).State);
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(4).State);

            // Upgrade 2 to level 1 -> node 3 (All) unlocks.
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(3).State);
        }

        [Test]
        public void ExclusiveGroup_BlocksOtherMembersAndResetsCleanly()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 2, prerequisites: new[] { new TalentPrerequisite(1, 1) }, exclusiveGroupId: 7)
                .AddNode(3, maxLevel: 2, prerequisites: new[] { new TalentPrerequisite(1, 1) }, exclusiveGroupId: 7)
                .Build();

            var runtime = new TalentTreeRuntime(graph);
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(2, runtime.CountAvailableNodes());

            // Pick node 2 -> node 3 becomes Excluded, node 2 remains upgradeable.
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(2).State);
            Assert.AreEqual(TalentNodeState.Excluded, runtime.GetNodeSnapshot(3).State);
            Assert.AreEqual(1, runtime.CountAvailableNodes());

            Assert.IsFalse(runtime.TryUpgrade(3, out var failState));
            Assert.AreEqual(TalentNodeState.Excluded, failState);

            // Node 2 can finish leveling to Maxed.
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(TalentNodeState.Maxed, runtime.GetNodeSnapshot(2).State);

            // ResetAll clears levels and exclusion.
            runtime.ResetAll();
            Assert.AreEqual(0, runtime.GetLevel(1));
            Assert.AreEqual(0, runtime.GetLevel(2));
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(3).State);
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(3).State);
        }

        [Test]
        public void TryUpgrade_RejectsAllNonAvailableStatesAndUnknownId()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();

            var cond = new FakeConditionEvaluator();
            var cost = new FakeCostProvider { Currency = 0, CostPerLevel = 10 };
            var runtime = new TalentTreeRuntime(graph, cond, cost);

            // Unknown node
            Assert.IsFalse(runtime.TryUpgrade(999, out var fail));
            Assert.AreEqual(TalentNodeState.Locked, fail);

            // Locked prerequisite
            Assert.IsFalse(runtime.TryUpgrade(2, out fail));
            Assert.AreEqual(TalentNodeState.Locked, fail);

            // ConditionFailed with reasonCode
            cond.Block(1, reasonCode: 42);
            var condSnap = runtime.GetNodeSnapshot(1);
            Assert.AreEqual(TalentNodeState.ConditionFailed, condSnap.State);
            Assert.AreEqual(42, condSnap.ConditionReasonCode);
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.ConditionFailed, fail);

            // InsufficientCost (CanAfford == false)
            cond.Unblock(1);
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.InsufficientCost, fail);

            // TryConsume fails even when CanAfford == true
            cost.Currency = 10;
            cost.ForceConsumeFailure = true;
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(1).State);
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.InsufficientCost, fail);
            Assert.AreEqual(0, runtime.GetLevel(1));
        }

        [Test]
        public void AdjacentFogVisibilityRule_ThreeStateFogAndProgressiveReveal()
        {
            // Chain: 1 -> 2 -> 3 -> 4 -> 5
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(4, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .AddNode(5, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(4, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(
                graph,
                visibilityRule: new AdjacentFogVisibilityRule(visibleHops: 1, silhouetteHops: 2));

            // Initial (nothing purchased): root Visible, depth 1-2 Silhouette, depth 3-4 Hidden.
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(1).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(3).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, runtime.GetNodeSnapshot(4).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, runtime.GetNodeSnapshot(5).Visibility);

            // Buy 1 -> 2 clarifies to Visible, 3 stays Silhouette, 4 still Hidden (3 hops from 1).
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(3).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, runtime.GetNodeSnapshot(4).Visibility);

            // Buy 2 -> 3 clarifies to Visible, 4 reveals from Hidden to Silhouette (2 hops from 2), 5 stays Hidden.
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(3).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(4).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, runtime.GetNodeSnapshot(5).Visibility);
        }

        [Test]
        public void AdjacentFogVisibilityRule_DefaultInfiniteSilhouetteAndZeroSilhouetteModes()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .Build();

            // Default (1, int.MaxValue): root Visible, everything deeper Silhouette until parent bought.
            var infiniteSil = new TalentTreeRuntime(graph, visibilityRule: new AdjacentFogVisibilityRule());
            Assert.AreEqual(TalentVisibility.Visible, infiniteSil.GetNodeSnapshot(1).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, infiniteSil.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, infiniteSil.GetNodeSnapshot(3).Visibility);
            Assert.IsTrue(infiniteSil.TryUpgrade(1, out _));
            Assert.AreEqual(TalentVisibility.Visible, infiniteSil.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, infiniteSil.GetNodeSnapshot(3).Visibility);

            // Zero silhouette (1, 0): unpurchased non-roots are Hidden until 1 hop from purchased.
            var noSil = new TalentTreeRuntime(graph, visibilityRule: new AdjacentFogVisibilityRule(1, 0));
            Assert.AreEqual(TalentVisibility.Visible, noSil.GetNodeSnapshot(1).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, noSil.GetNodeSnapshot(2).Visibility);
            Assert.IsTrue(noSil.TryUpgrade(1, out _));
            Assert.AreEqual(TalentVisibility.Visible, noSil.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, noSil.GetNodeSnapshot(3).Visibility);

            Assert.Throws<ArgumentOutOfRangeException>(() => new AdjacentFogVisibilityRule(-1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AdjacentFogVisibilityRule(1, -1));
        }

        [Test]
        public void AdjacentFogVisibilityRule_MultiHopVisibleAndDiamondShortestPath()
        {
            // 1 -> 2 -> 3 -> 4 (length 3)
            // 1 -> 5 -> 4 (length 2)
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(5, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(4, maxLevel: 1, TalentPrereqMode.Any, new[]
                {
                    new TalentPrerequisite(3, 1),
                    new TalentPrerequisite(5, 1)
                })
                .Build();

            var runtime = new TalentTreeRuntime(
                graph,
                visibilityRule: new AdjacentFogVisibilityRule(visibleHops: 2, silhouetteHops: 2));

            // Before purchase: 4 is 2 hops from root 1 via node 5 -> Silhouette.
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(4).Visibility);

            // Buy root 1 -> 4 is 2 hops from purchased 1 via shortest branch (1->5->4) -> Visible!
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(4).Visibility);
        }

        [Test]
        public void ExportAndImportSnapshot_CleanRoundTripAndDirtySaveSanitization()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 3)
                .AddNode(2, maxLevel: 2, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(graph);
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.IsTrue(runtime.TryUpgrade(2, out _));

            var exported = runtime.ExportSnapshot();
            CollectionAssert.AreEqual(new[] { 1, 2 }, exported.NodeIds);
            CollectionAssert.AreEqual(new[] { 2, 1 }, exported.Levels);

            var restored = new TalentTreeRuntime(graph);
            restored.ImportSnapshot(exported, out bool sanitized);
            Assert.IsFalse(sanitized);
            Assert.AreEqual(2, restored.GetLevel(1));
            Assert.AreEqual(1, restored.GetLevel(2));

            // Dirty save: orphan id 99, over-max level 10 for id 1, negative level -3 for id 2, duplicate id 1.
            var dirty = new TalentTreeSnapshot(
                new[] { 99, 1, 2, 1 },
                new[] { 5, 10, -3, 1 });
            restored.ImportSnapshot(dirty, out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(3, restored.GetLevel(1));
            Assert.AreEqual(0, restored.GetLevel(2));
            Assert.AreEqual(0, restored.GetLevel(99));

            // Mismatched lengths
            var mismatched = new TalentTreeSnapshot(new[] { 1, 2 }, new[] { 1 });
            restored.ImportSnapshot(mismatched, out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(1, restored.GetLevel(1));
            Assert.AreEqual(0, restored.GetLevel(2));

            // Null snapshot
            restored.ImportSnapshot(null, out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(0, restored.GetLevel(1));
        }

        [Test]
        public void EmptyGraph_AllRuntimeApis_BehaveSafely()
        {
            var graph = new TalentGraphBuilder().Build();
            var cost = new FakeCostProvider { Currency = 100, CostPerLevel = 10 };
            var runtime = new TalentTreeRuntime(graph, costProvider: cost, visibilityRule: new AdjacentFogVisibilityRule());

            Assert.AreEqual(0, runtime.GetLevel(1));
            Assert.AreEqual(0, runtime.CountAvailableNodes());

            var snap = runtime.GetNodeSnapshot(1);
            Assert.AreEqual(TalentVisibility.Hidden, snap.Visibility);
            Assert.AreEqual(TalentNodeState.Locked, snap.State);

            Assert.IsFalse(runtime.TryUpgrade(1, out var fail));
            Assert.AreEqual(TalentNodeState.Locked, fail);
            Assert.AreEqual(0, cost.TryConsumeCallCount);

            runtime.ResetAll();
            var exported = runtime.ExportSnapshot();
            Assert.AreEqual(0, exported.NodeIds.Length);
            Assert.AreEqual(0, exported.Levels.Length);

            runtime.ImportSnapshot(exported, out bool sanitized);
            Assert.IsFalse(sanitized);
        }

        [Test]
        public void MultiRootForestAndDiamondAndOrMix_EvaluatesIndependently()
        {
            // Forest A: 1 -> (2, 3) -> 4 (All: 2@1, 3@1)
            // Forest B: 10 -> 11, 20 -> 11 (Any: 10@1 or 20@2)
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(4, maxLevel: 1, TalentPrereqMode.All, new[]
                {
                    new TalentPrerequisite(2, 1),
                    new TalentPrerequisite(3, 1)
                })
                .AddNode(10, maxLevel: 1)
                .AddNode(20, maxLevel: 2)
                .AddNode(11, maxLevel: 1, TalentPrereqMode.Any, new[]
                {
                    new TalentPrerequisite(10, 1),
                    new TalentPrerequisite(20, 2)
                })
                .Build();

            var runtime = new TalentTreeRuntime(graph);
            Assert.AreEqual(3, runtime.CountAvailableNodes()); // roots 1, 10, 20

            // Upgrade 20 to 1 -> 11 still Locked (needs 20@2 or 10@1)
            Assert.IsTrue(runtime.TryUpgrade(20, out _));
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(11).State);

            // Upgrade 10 to 1 -> 11 unlocks via Any
            Assert.IsTrue(runtime.TryUpgrade(10, out _));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(11).State);

            // Upgrade 1 -> 2 -> 4 still Locked until 3 is also upgraded
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(TalentNodeState.Locked, runtime.GetNodeSnapshot(4).State);
            Assert.IsTrue(runtime.TryUpgrade(3, out _));
            Assert.AreEqual(TalentNodeState.Available, runtime.GetNodeSnapshot(4).State);
        }

        [Test]
        public void AdjacentFogVisibilityRule_ResetAllRestoresInitialFog()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(4, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(graph, visibilityRule: new AdjacentFogVisibilityRule(1, 2));

            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.IsTrue(runtime.TryUpgrade(3, out _));
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(4).Visibility);

            runtime.ResetAll();
            Assert.AreEqual(TalentVisibility.Visible, runtime.GetNodeSnapshot(1).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(2).Visibility);
            Assert.AreEqual(TalentVisibility.Silhouette, runtime.GetNodeSnapshot(3).Visibility);
            Assert.AreEqual(TalentVisibility.Hidden, runtime.GetNodeSnapshot(4).Visibility);
        }

        [Test]
        public void TryUpgrade_NeverInvokesTryConsume_WhenRejectedBeforeCostConsumption()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) }, exclusiveGroupId: 5)
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) }, exclusiveGroupId: 5)
                .Build();

            var cond = new FakeConditionEvaluator();
            var cost = new FakeCostProvider { Currency = 0, CostPerLevel = 10 };
            var runtime = new TalentTreeRuntime(graph, cond, cost);

            // Unknown id
            Assert.IsFalse(runtime.TryUpgrade(999, out var fail));
            Assert.AreEqual(TalentNodeState.Locked, fail);
            Assert.AreEqual(0, cost.TryConsumeCallCount);

            // Locked
            Assert.IsFalse(runtime.TryUpgrade(2, out fail));
            Assert.AreEqual(TalentNodeState.Locked, fail);
            Assert.AreEqual(0, cost.TryConsumeCallCount);

            // ConditionFailed
            cond.Block(1, 77);
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.ConditionFailed, fail);
            Assert.AreEqual(0, cost.TryConsumeCallCount);

            // InsufficientCost (CanAfford == false)
            cond.Unblock(1);
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.InsufficientCost, fail);
            Assert.AreEqual(0, cost.TryConsumeCallCount);

            // Buy 1 and 2 (2 consumes total)
            cost.Currency = 100;
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            Assert.AreEqual(2, cost.TryConsumeCallCount);

            // Maxed & Excluded must NOT invoke TryConsume
            Assert.IsFalse(runtime.TryUpgrade(1, out fail));
            Assert.AreEqual(TalentNodeState.Maxed, fail);
            Assert.IsFalse(runtime.TryUpgrade(3, out fail));
            Assert.AreEqual(TalentNodeState.Excluded, fail);
            Assert.AreEqual(2, cost.TryConsumeCallCount);
        }

        [Test]
        public void ImportSnapshot_SanitizesZeroLevelBrokenPrereqsAndExclusiveGroupConflicts()
        {
            // 1(max 2) -> 2(needs 1@2, excl=9) -> 4(needs 2@1)
            // 1(max 2) -> 3(needs 1@1, excl=9) -> 5(needs 3@1)
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 2) }, exclusiveGroupId: 9)
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) }, exclusiveGroupId: 9)
                .AddNode(4, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(5, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(graph);

            // 1) rawLevel == 0 marks sanitized = true
            runtime.ImportSnapshot(new TalentTreeSnapshot(new[] { 1 }, new[] { 0 }), out bool sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(0, runtime.GetLevel(1));

            // 2) Broken prerequisite & insufficient parent level cascade:
            //    Node 1 is level 1 (needs 2 for node 2), node 2 is 1, node 4 is 1 -> both 2 and 4 must cascade to 0!
            runtime.ImportSnapshot(
                new TalentTreeSnapshot(new[] { 1, 2, 4 }, new[] { 1, 1, 1 }),
                out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(1, runtime.GetLevel(1));
            Assert.AreEqual(0, runtime.GetLevel(2));
            Assert.AreEqual(0, runtime.GetLevel(4));

            // 3) Disconnected child (root 1 missing/0, child 3=1, grandchild 5=1) -> both 3 and 5 cleared
            runtime.ImportSnapshot(
                new TalentTreeSnapshot(new[] { 3, 5 }, new[] { 1, 1 }),
                out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(0, runtime.GetLevel(3));
            Assert.AreEqual(0, runtime.GetLevel(5));

            // 4) Exclusive group double activation (1=2, 2=1, 3=1, 4=1, 5=1):
            //    Keeps first valid member in topological order, clears the conflicting sibling AND cascades its child!
            runtime.ImportSnapshot(
                new TalentTreeSnapshot(new[] { 1, 2, 3, 4, 5 }, new[] { 2, 1, 1, 1, 1 }),
                out sanitized);
            Assert.IsTrue(sanitized);
            Assert.AreEqual(2, runtime.GetLevel(1));
            bool keptTwo = runtime.GetLevel(2) == 1 && runtime.GetLevel(4) == 1 && runtime.GetLevel(3) == 0 && runtime.GetLevel(5) == 0;
            bool keptThree = runtime.GetLevel(3) == 1 && runtime.GetLevel(5) == 1 && runtime.GetLevel(2) == 0 && runtime.GetLevel(4) == 0;
            Assert.IsTrue(keptTwo || keptThree, "Exactly one exclusive branch must be retained and the conflicting branch cascaded to 0.");
        }
    }
}
