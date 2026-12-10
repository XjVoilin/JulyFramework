using System;
using System.Collections.Generic;
using July.TalentTree;
using NUnit.Framework;

namespace July.TalentTree.Tests
{
    [TestFixture]
    public sealed class TalentGraphTests
    {
        [Test]
        public void Build_EmptyGraph_Succeeds()
        {
            var graph = new TalentGraphBuilder().Build();

            Assert.AreEqual(0, graph.NodeCount);
            Assert.AreEqual(0, graph.Nodes.Count);
            Assert.AreEqual(0, graph.TopologicalOrder.Count);
            Assert.AreEqual(0, graph.RootNodeIds.Count);
            Assert.IsFalse(graph.ContainsNode(1));
        }

        [Test]
        public void Build_DiamondDag_ProducesValidTopologyAndAdjacency()
        {
            //   1
            //  / \
            // 2   3
            //  \ /
            //   4
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 3)
                .AddNode(2, maxLevel: 2, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 2, prerequisites: new[] { new TalentPrerequisite(1, 2) })
                .AddNode(4, maxLevel: 1, prerequisites: new[]
                {
                    new TalentPrerequisite(2, 1),
                    new TalentPrerequisite(3, 1)
                })
                .Build();

            Assert.AreEqual(4, graph.NodeCount);
            CollectionAssert.AreEqual(new[] { 1 }, graph.RootNodeIds);
            CollectionAssert.AreEquivalent(new[] { 2, 3 }, graph.GetDependents(1));
            CollectionAssert.AreEqual(new[] { 4 }, graph.GetDependents(2));
            CollectionAssert.AreEqual(new[] { 4 }, graph.GetDependents(3));
            Assert.AreEqual(0, graph.GetDependents(4).Count);

            // Verify topological ordering: every prerequisite appears before its dependent.
            var indexById = new Dictionary<int, int>();
            for (int i = 0; i < graph.TopologicalOrder.Count; i++)
            {
                indexById[graph.TopologicalOrder[i]] = i;
            }

            Assert.AreEqual(4, indexById.Count);
            Assert.Less(indexById[1], indexById[2]);
            Assert.Less(indexById[1], indexById[3]);
            Assert.Less(indexById[2], indexById[4]);
            Assert.Less(indexById[3], indexById[4]);
        }

        [Test]
        public void Build_DuplicateNodeId_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(1, maxLevel: 2);

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_SelfReferencePrerequisite_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) });

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_MissingPrerequisiteTarget_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(999, 1) });

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_DuplicatePrerequisiteOnSameNode_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .AddNode(2, maxLevel: 1, prerequisites: new[]
                {
                    new TalentPrerequisite(1, 1),
                    new TalentPrerequisite(1, 2)
                });

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_TwoNodeCycle_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) });

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_ThreeNodeCycle_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) });

            Assert.Throws<InvalidOperationException>(() => builder.Build());
        }

        [Test]
        public void Build_InvalidMaxLevel_ThrowsInvalidOperationException()
        {
            var builder = new TalentGraphBuilder().AddNode(1, maxLevel: 0);
            Assert.Throws<InvalidOperationException>(() => builder.Build());

            var negBuilder = new TalentGraphBuilder().AddNode(1, maxLevel: -2);
            Assert.Throws<InvalidOperationException>(() => negBuilder.Build());
        }

        [Test]
        public void Build_InvalidPrerequisiteMinLevel_ThrowsInvalidOperationException()
        {
            var zeroMin = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 0) });
            Assert.Throws<InvalidOperationException>(() => zeroMin.Build());

            var exceedMax = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 2)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 3) });
            Assert.Throws<InvalidOperationException>(() => exceedMax.Build());
        }

        [Test]
        public void CollectAncestors_DiamondGraph_CollectsAllUniqueAncestorsExcludingSelf()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(4, maxLevel: 1, prerequisites: new[]
                {
                    new TalentPrerequisite(2, 1),
                    new TalentPrerequisite(3, 1)
                })
                .AddNode(5, maxLevel: 1)
                .Build();

            var ancestors = new HashSet<int>();
            graph.CollectAncestors(4, ancestors);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, ancestors);

            ancestors.Clear();
            graph.CollectAncestors(1, ancestors);
            Assert.AreEqual(0, ancestors.Count);

            graph.CollectAncestors(999, ancestors);
            Assert.AreEqual(0, ancestors.Count);

            Assert.Throws<ArgumentNullException>(() => graph.CollectAncestors(4, null));
        }
    }
}
