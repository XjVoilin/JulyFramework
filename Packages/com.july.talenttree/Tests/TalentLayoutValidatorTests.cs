using July.TalentTree;
using July.TalentTree.Editor;
using July.TalentTree.UI;
using NUnit.Framework;
using UnityEngine;

namespace July.TalentTree.Tests
{
    [TestFixture]
    public sealed class TalentLayoutValidatorTests
    {
        [Test]
        public void LayoutData_SetGetRemoveAndSanitizeNonFinite()
        {
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(100f, -50f));
            Assert.IsTrue(layout.TryGetPosition(1, out var pos));
            Assert.AreEqual(new Vector2(100f, -50f), pos);

            layout.SetPosition(1, new Vector2(float.NaN, float.PositiveInfinity));
            Assert.IsTrue(layout.TryGetPosition(1, out pos));
            Assert.AreEqual(Vector2.zero, pos);

            Assert.IsTrue(layout.RemovePosition(1));
            Assert.IsFalse(layout.TryGetPosition(1, out _));
        }

        [Test]
        public void LayoutData_SetPosition_DeduplicatesExistingDuplicateIdsAndMatchesTryGet()
        {
            var layout = new TalentTreeLayoutData();
            layout.nodes.Add(new TalentNodePositionEntry(1, 10f, 10f));
            layout.nodes.Add(new TalentNodePositionEntry(2, 200f, 0f));
            layout.nodes.Add(new TalentNodePositionEntry(1, 30f, 30f));

            // Before SetPosition, TryGetPosition reads last entry (30, 30) and Validator detects duplicate 1.
            Assert.IsTrue(layout.TryGetPosition(1, out var beforePos));
            Assert.AreEqual(new Vector2(30f, 30f), beforePos);

            // SetPosition updates AND removes extra duplicates so TryGetPosition returns the exact updated value.
            layout.SetPosition(1, new Vector2(88f, -44f));
            Assert.IsTrue(layout.TryGetPosition(1, out var afterPos));
            Assert.AreEqual(new Vector2(88f, -44f), afterPos);
            Assert.AreEqual(2, layout.nodes.Count);

            var report = TalentTreeLayoutValidator.Validate(new[] { 1, 2 }, layout, minSpacing: 50f);
            Assert.IsTrue(report.IsValid);
        }

        [Test]
        public void LayoutData_ResolvePosition_HandlesAllMissingDeepChainUnknownIdNullGraphAndInvalidSpacing()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(4, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .Build();

            var emptyLayout = new TalentTreeLayoutData();
            Vector2 p1 = emptyLayout.ResolvePosition(graph, 1, fallbackSpacing: 0f);
            Vector2 p2 = emptyLayout.ResolvePosition(graph, 2, fallbackSpacing: -1f);
            Vector2 p3 = emptyLayout.ResolvePosition(graph, 3, fallbackSpacing: float.NaN);
            Vector2 p4 = emptyLayout.ResolvePosition(graph, 4, fallbackSpacing: float.PositiveInfinity);

            float d = TalentTreeLayoutData.DefaultFallbackSpacing;
            Assert.AreEqual(new Vector2(0f, 0f), p1);
            Assert.AreEqual(new Vector2(0f, d), p2);
            Assert.AreEqual(new Vector2(0f, d * 2f), p3);
            Assert.AreEqual(new Vector2(0f, d * 3f), p4);

            Assert.AreEqual(Vector2.zero, emptyLayout.ResolvePosition(graph, 999));
            Assert.AreEqual(Vector2.zero, emptyLayout.ResolvePosition(null, 1));
        }

        [Test]
        public void LayoutData_ResolvePosition_FallsBackRelativeToParentAndFansOutSiblings()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(4, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .Build();

            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(10f, 20f));

            Vector2 p1 = layout.ResolvePosition(graph, 1, fallbackSpacing: 100f);
            Vector2 p2 = layout.ResolvePosition(graph, 2, fallbackSpacing: 100f);
            Vector2 p3 = layout.ResolvePosition(graph, 3, fallbackSpacing: 100f);
            Vector2 p4 = layout.ResolvePosition(graph, 4, fallbackSpacing: 100f);

            Assert.AreEqual(new Vector2(10f, 20f), p1);
            Assert.AreEqual(new Vector2(-40f, 120f), p2);
            Assert.AreEqual(new Vector2(60f, 120f), p3);
            Assert.AreEqual(new Vector2(-40f, 220f), p4);
        }

        [Test]
        public void Validator_ValidLayout_PassesWithNoIssues()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();

            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(100f, 0f));
            layout.SetPosition(3, new Vector2(-100f, 0f));

            var report = TalentTreeLayoutValidator.Validate(graph, layout, minSpacing: 100f);
            Assert.IsTrue(report.IsValid);
            Assert.AreEqual(0, report.DuplicateNodeIds.Count);
            Assert.AreEqual(0, report.OrphanNodeIds.Count);
            Assert.AreEqual(0, report.MissingNodeIds.Count);
            Assert.AreEqual(0, report.Overlaps.Count);
        }

        [Test]
        public void Validator_DetectsDuplicatesOrphansMissingAndOverlaps()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, maxLevel: 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();

            var layout = new TalentTreeLayoutData();
            layout.nodes.Add(new TalentNodePositionEntry(1, 0f, 0f));
            layout.nodes.Add(new TalentNodePositionEntry(1, 10f, 0f)); // duplicate id 1
            layout.nodes.Add(new TalentNodePositionEntry(2, 40f, 0f)); // distance 30 from node 1 (< 100)
            layout.nodes.Add(new TalentNodePositionEntry(99, 500f, 500f)); // orphan
            // node 3 intentionally missing

            var report = TalentTreeLayoutValidator.Validate(graph, layout, minSpacing: 100f);

            Assert.IsFalse(report.IsValid);
            CollectionAssert.AreEqual(new[] { 1 }, report.DuplicateNodeIds);
            CollectionAssert.AreEqual(new[] { 99 }, report.OrphanNodeIds);
            CollectionAssert.AreEqual(new[] { 3 }, report.MissingNodeIds);
            Assert.AreEqual(1, report.Overlaps.Count);
            Assert.AreEqual(1, report.Overlaps[0].NodeIdA);
            Assert.AreEqual(2, report.Overlaps[0].NodeIdB);
            Assert.AreEqual(30f, report.Overlaps[0].Distance, 0.01f);
        }

        [Test]
        public void Validator_NullLayout_ReportsAllGraphNodesAsMissing()
        {
            var graph = new TalentGraphBuilder()
                .AddNode(1, maxLevel: 1)
                .AddNode(2, maxLevel: 1)
                .Build();

            var report = TalentTreeLayoutValidator.Validate(graph, null, minSpacing: 100f);
            Assert.IsFalse(report.IsValid);
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, report.MissingNodeIds);
        }

        [Test]
        public void Validator_SpacingBoundaryAndDuplicateExpectedIds()
        {
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(100f, 0f));

            // Exact boundary dist == minSpacing (100f) passes without overlap.
            var exactReport = TalentTreeLayoutValidator.Validate(new[] { 1, 2 }, layout, minSpacing: 100f);
            Assert.IsTrue(exactReport.IsValid);
            Assert.AreEqual(0, exactReport.Overlaps.Count);

            // Slightly below minSpacing (99.9f < 100f) detects overlap.
            layout.SetPosition(2, new Vector2(99.9f, 0f));
            var overlapReport = TalentTreeLayoutValidator.Validate(new[] { 1, 2 }, layout, minSpacing: 100f);
            Assert.IsFalse(overlapReport.IsValid);
            Assert.AreEqual(1, overlapReport.Overlaps.Count);
            Assert.AreEqual(99.9f, overlapReport.Overlaps[0].Distance, 0.01f);

            // Duplicate expected IDs in caller list do not produce duplicate MissingNodeIds.
            var dupExpectedReport = TalentTreeLayoutValidator.Validate(new[] { 1, 3, 3, 2 }, layout, minSpacing: 50f);
            CollectionAssert.AreEqual(new[] { 3 }, dupExpectedReport.MissingNodeIds);
        }

        [Test]
        public void EdgeTrimEndpoints_TrimsByRadiusAndGapAndRejectsOverlappingNodes()
        {
            bool ok = UIBatchEdgeRenderer.TryTrimEndpoints(
                new Vector2(0f, 0f),
                new Vector2(200f, 0f),
                fromRadius: 30f,
                toRadius: 20f,
                edgeGap: 5f,
                out var start,
                out var end);

            Assert.IsTrue(ok);
            Assert.AreEqual(35f, start.x, 0.001f);
            Assert.AreEqual(0f, start.y, 0.001f);
            Assert.AreEqual(175f, end.x, 0.001f);
            Assert.AreEqual(0f, end.y, 0.001f);

            // Nodes closer than sum of radii + gaps should be skipped.
            bool overlap = UIBatchEdgeRenderer.TryTrimEndpoints(
                new Vector2(0f, 0f),
                new Vector2(50f, 0f),
                fromRadius: 30f,
                toRadius: 20f,
                edgeGap: 5f,
                out _,
                out _);
            Assert.IsFalse(overlap);

            // Non-finite input safely rejected.
            bool nan = UIBatchEdgeRenderer.TryTrimEndpoints(
                new Vector2(float.NaN, 0f),
                new Vector2(100f, 0f),
                10f,
                10f,
                2f,
                out _,
                out _);
            Assert.IsFalse(nan);
        }
    }
}
