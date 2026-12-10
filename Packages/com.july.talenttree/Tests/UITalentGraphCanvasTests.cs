using System.Collections.Generic;
using July.TalentTree;
using July.TalentTree.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace July.TalentTree.Tests
{
    [TestFixture]
    public sealed class UITalentGraphCanvasTests
    {
        private sealed class TestNodeView : UITalentNodeView
        {
            public string PrefabTag;
            public TalentNodeViewContext LastContext;
            public int RenderCount;
            public int RecycleCount;

            public override void OnRender(in TalentNodeViewContext ctx)
            {
                LastContext = ctx;
                RenderCount++;
            }

            protected override void OnRecycle()
            {
                RecycleCount++;
            }
        }

        private sealed class RecordingEdgeRenderer : ITalentEdgeRenderer
        {
            public readonly List<TalentEdgeRenderData> LastEdges = new List<TalentEdgeRenderData>();
            public int SetEdgesCalls;
            public int ClearCalls;

            public void SetEdges(IReadOnlyList<TalentEdgeRenderData> edges)
            {
                LastEdges.Clear();
                if (edges != null)
                {
                    LastEdges.AddRange(edges);
                }

                SetEdgesCalls++;
            }

            public void Clear()
            {
                LastEdges.Clear();
                ClearCalls++;
            }
        }

        private sealed class RuntimeViewSource : ITalentGraphViewSource
        {
            private readonly TalentTreeRuntime _runtime;
            private readonly Dictionary<int, string> _visualKeys;
            private readonly float _radius;

            public TalentGraph Graph => _runtime.Graph;

            public RuntimeViewSource(
                TalentTreeRuntime runtime,
                Dictionary<int, string> visualKeys = null,
                float radius = 32f)
            {
                _runtime = runtime;
                _visualKeys = visualKeys ?? new Dictionary<int, string>();
                _radius = radius;
            }

            public TalentNodeSnapshot GetNodeSnapshot(int nodeId) => _runtime.GetNodeSnapshot(nodeId);

            public string GetVisualKey(int nodeId)
            {
                return _visualKeys.TryGetValue(nodeId, out var key) ? key : string.Empty;
            }

            public float GetNodeRadius(int nodeId) => _radius;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        private UITalentGraphCanvas CreateCanvasRig(
            Vector2 viewportSize,
            out TestNodeView defaultPrefab,
            out TestNodeView corePrefab,
            out RecordingEdgeRenderer edgeRenderer)
        {
            var root = new GameObject("TestCanvasRig", typeof(RectTransform));
            _createdObjects.Add(root);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(UITalentGraphCanvas));
            viewportGo.transform.SetParent(root.transform, false);
            var viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.sizeDelta = viewportSize;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();

            var edgeLayerGo = new GameObject("EdgeLayer", typeof(RectTransform));
            edgeLayerGo.transform.SetParent(contentGo.transform, false);
            var edgeLayerRt = edgeLayerGo.GetComponent<RectTransform>();

            var nodeLayerGo = new GameObject("NodeLayer", typeof(RectTransform));
            nodeLayerGo.transform.SetParent(contentGo.transform, false);
            var nodeLayerRt = nodeLayerGo.GetComponent<RectTransform>();

            var defaultPrefabGo = new GameObject("DefaultPrefab", typeof(RectTransform), typeof(TestNodeView));
            defaultPrefabGo.SetActive(false);
            _createdObjects.Add(defaultPrefabGo);
            defaultPrefab = defaultPrefabGo.GetComponent<TestNodeView>();
            defaultPrefab.PrefabTag = "default";

            var corePrefabGo = new GameObject("CorePrefab", typeof(RectTransform), typeof(TestNodeView));
            corePrefabGo.SetActive(false);
            _createdObjects.Add(corePrefabGo);
            corePrefab = corePrefabGo.GetComponent<TestNodeView>();
            corePrefab.PrefabTag = "core";

            edgeRenderer = new RecordingEdgeRenderer();

            var canvas = viewportGo.GetComponent<UITalentGraphCanvas>();
            canvas.ConfigureContainers(viewportRt, contentRt, edgeLayerRt, nodeLayerRt, edgeRenderer);
            canvas.ConfigurePrefabs(defaultPrefab, new[] { new TalentKeyedPrefab("core", corePrefab) });
            return canvas;
        }

        [Test]
        public void BindAndRebind_ReusesPooledViewsByVisualKeyWithoutLeaking()
        {
            var canvas = CreateCanvasRig(new Vector2(1280f, 720f), out _, out _, out _);

            var graph = new TalentGraphBuilder()
                .AddNode(1, 1)
                .AddNode(2, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();
            var runtime = new TalentTreeRuntime(graph);
            var source = new RuntimeViewSource(runtime, new Dictionary<int, string>
            {
                { 1, "core" },
                { 2, "unknown_key" }
            });

            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(-150f, 120f));
            layout.SetPosition(3, new Vector2(150f, 120f));

            canvas.Bind(source, layout);

            Assert.AreEqual(3, canvas.ActiveNodeCount);
            Assert.AreEqual(0, canvas.PooledNodeCount);
            Assert.AreEqual(3, canvas.NodeLayer.childCount);

            Assert.IsTrue(canvas.TryGetNodeView(1, out var view1Before));
            Assert.IsTrue(canvas.TryGetNodeView(2, out var view2Before));
            Assert.AreEqual("core", ((TestNodeView)view1Before).PrefabTag);
            Assert.AreEqual("default", ((TestNodeView)view2Before).PrefabTag);

            // Rebind same graph -> all 3 views recycled and reused, zero extra instances spawned!
            canvas.Bind(source, layout);

            Assert.AreEqual(3, canvas.ActiveNodeCount);
            Assert.AreEqual(0, canvas.PooledNodeCount);
            Assert.AreEqual(3, canvas.NodeLayer.childCount);
            Assert.IsTrue(canvas.TryGetNodeView(1, out var view1After));
            Assert.AreSame(view1Before, view1After);
            Assert.AreEqual(1, ((TestNodeView)view1After).RecycleCount);

            // Bind null -> all 3 views return to pool cleanly.
            canvas.Bind(null, null);
            Assert.AreEqual(0, canvas.ActiveNodeCount);
            Assert.AreEqual(3, canvas.PooledNodeCount);
        }

        [Test]
        public void RefreshAll_EmitsAccurateDiffFlagsAndSuppressesWhenImmediate()
        {
            var canvas = CreateCanvasRig(new Vector2(1280f, 720f), out _, out _, out _);

            // 1 -> 2 -> 3 -> 4 with (visibleHops: 1, silhouetteHops: 2)
            var graph = new TalentGraphBuilder()
                .AddNode(1, 1)
                .AddNode(2, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .AddNode(4, 1, prerequisites: new[] { new TalentPrerequisite(3, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(
                graph,
                visibilityRule: new AdjacentFogVisibilityRule(visibleHops: 1, silhouetteHops: 2));
            var source = new RuntimeViewSource(runtime);
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(0f, 150f));
            layout.SetPosition(3, new Vector2(0f, 300f));
            layout.SetPosition(4, new Vector2(0f, 450f));

            canvas.Bind(source, layout);

            canvas.TryGetNodeView(1, out var v1);
            canvas.TryGetNodeView(2, out var v2);
            canvas.TryGetNodeView(4, out var v4);

            // Initial Bind is immediate: all Just* flags must be false.
            Assert.IsTrue(((TestNodeView)v1).LastContext.IsImmediate);
            Assert.IsFalse(((TestNodeView)v1).LastContext.JustUpgraded);
            Assert.IsFalse(((TestNodeView)v2).LastContext.JustClarified);

            // Upgrade node 1 -> node 1 JustUpgraded, node 2 JustClarified & JustUnlocked.
            Assert.IsTrue(runtime.TryUpgrade(1, out _));
            canvas.RefreshAll(isImmediate: false);

            var ctx1 = ((TestNodeView)v1).LastContext;
            var ctx2 = ((TestNodeView)v2).LastContext;
            Assert.IsFalse(ctx1.IsImmediate);
            Assert.IsTrue(ctx1.JustUpgraded);
            Assert.IsTrue(ctx2.JustClarified);
            Assert.IsTrue(ctx2.JustUnlocked);
            Assert.IsFalse(ctx2.JustRevealed);

            // Upgrade node 2 -> node 4 moves Hidden -> Silhouette => JustRevealed!
            Assert.IsTrue(runtime.TryUpgrade(2, out _));
            canvas.RefreshAll(isImmediate: false);

            var ctx4 = ((TestNodeView)v4).LastContext;
            Assert.IsTrue(ctx4.JustRevealed);
            Assert.IsFalse(ctx4.JustClarified);

            // RefreshAll(isImmediate: true) suppresses all Just* flags even after upgrade.
            Assert.IsTrue(runtime.TryUpgrade(3, out _));
            canvas.RefreshAll(isImmediate: true);
            canvas.TryGetNodeView(3, out var v3);
            Assert.IsTrue(((TestNodeView)v3).LastContext.IsImmediate);
            Assert.IsFalse(((TestNodeView)v3).LastContext.JustUpgraded);
        }

        [Test]
        public void Highlighting_PrerequisitesAndCustomPredicateHighlightNodesAndEdges()
        {
            var canvas = CreateCanvasRig(new Vector2(1280f, 720f), out _, out _, out var edgeRenderer);

            // 1 -> 2 -> 4, 1 -> 3
            var graph = new TalentGraphBuilder()
                .AddNode(1, 1)
                .AddNode(2, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(3, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .AddNode(4, 1, prerequisites: new[] { new TalentPrerequisite(2, 1) })
                .Build();

            var runtime = new TalentTreeRuntime(graph);
            var source = new RuntimeViewSource(runtime);
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(-150f, 150f));
            layout.SetPosition(3, new Vector2(150f, 150f));
            layout.SetPosition(4, new Vector2(-150f, 300f));

            canvas.Bind(source, layout);
            canvas.HighlightPrerequisites(4);

            canvas.TryGetNodeView(1, out var v1);
            canvas.TryGetNodeView(2, out var v2);
            canvas.TryGetNodeView(3, out var v3);
            canvas.TryGetNodeView(4, out var v4);

            Assert.IsTrue(((TestNodeView)v1).LastContext.IsHighlighted);
            Assert.IsTrue(((TestNodeView)v2).LastContext.IsHighlighted);
            Assert.IsTrue(((TestNodeView)v4).LastContext.IsHighlighted);
            Assert.IsFalse(((TestNodeView)v3).LastContext.IsHighlighted);
            Assert.IsTrue(((TestNodeView)v3).LastContext.IsDimmed);

            // Edge (1->3) must be Dimmed, edges (1->2) and (2->4) Highlighted.
            Assert.AreEqual(3, edgeRenderer.LastEdges.Count);
            foreach (var edge in edgeRenderer.LastEdges)
            {
                if (edge.FromNodeId == 1 && edge.ToNodeId == 3)
                {
                    Assert.AreEqual(TalentEdgeHighlight.Dimmed, edge.Highlight);
                }
                else
                {
                    Assert.AreEqual(TalentEdgeHighlight.Highlighted, edge.Highlight);
                }
            }

            // Custom predicate
            canvas.SetHighlightPredicate(id => id == 3);
            Assert.IsTrue(((TestNodeView)v3).LastContext.IsHighlighted);
            Assert.IsTrue(((TestNodeView)v1).LastContext.IsDimmed);

            // ClearHighlight restores Normal
            canvas.ClearHighlight();
            Assert.IsFalse(((TestNodeView)v1).LastContext.IsDimmed);
            Assert.IsFalse(((TestNodeView)v3).LastContext.IsHighlighted);
            foreach (var edge in edgeRenderer.LastEdges)
            {
                Assert.AreEqual(TalentEdgeHighlight.Normal, edge.Highlight);
            }
        }

        [Test]
        public void FitToViewportAndCenterOnNode_ClampZoomBoundsAndPositionCorrectly()
        {
            var canvas = CreateCanvasRig(new Vector2(1000f, 600f), out _, out _, out _);
            int viewportChangedEvents = 0;
            canvas.ViewportChanged += (_, _) => viewportChangedEvents++;

            // Tiny bounds -> fitZoom > maxZoom -> must clamp to maxZoom (1.0f)
            var smallGraph = new TalentGraphBuilder()
                .AddNode(1, 1)
                .AddNode(2, 1)
                .Build();
            var smallLayout = new TalentTreeLayoutData();
            smallLayout.SetPosition(1, new Vector2(100f, 50f));
            smallLayout.SetPosition(2, new Vector2(200f, 50f));

            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(smallGraph), radius: 20f), smallLayout);
            canvas.FitToViewport(minZoom: 0.75f, maxZoom: 1.0f, padding: 48f);

            Assert.AreEqual(1.0f, canvas.Zoom, 0.001f);
            Assert.AreEqual(-150f, canvas.PanPosition.x, 0.01f);
            Assert.AreEqual(-50f, canvas.PanPosition.y, 0.01f);
            Assert.GreaterOrEqual(viewportChangedEvents, 1);

            // CenterOnNode(2) at zoom 1.0 -> pan = (-200, -50)
            canvas.CenterOnNode(2);
            Assert.AreEqual(-200f, canvas.PanPosition.x, 0.01f);
            Assert.AreEqual(-50f, canvas.PanPosition.y, 0.01f);

            // Huge bounds -> fitZoom < minZoom -> must clamp to minZoom (0.75f)
            var hugeLayout = new TalentTreeLayoutData();
            hugeLayout.SetPosition(1, new Vector2(-2000f, -1500f));
            hugeLayout.SetPosition(2, new Vector2(2000f, 1500f));
            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(smallGraph), radius: 20f), hugeLayout);
            canvas.FitToViewport(minZoom: 0.75f, maxZoom: 1.0f, padding: 48f);

            Assert.AreEqual(0.75f, canvas.Zoom, 0.001f);

            // Non-finite inputs must never poison PanPosition or Zoom.
            canvas.SetViewportTransform(new Vector2(float.NaN, float.PositiveInfinity), float.NaN);
            Assert.IsFalse(float.IsNaN(canvas.Zoom));
            Assert.IsFalse(float.IsNaN(canvas.PanPosition.x));
            Assert.IsFalse(float.IsInfinity(canvas.PanPosition.y));
        }

        [Test]
        public void DragExceedingThreshold_SuppressesClickWhileNormalClickFires()
        {
            var canvas = CreateCanvasRig(new Vector2(1000f, 600f), out _, out _, out _);
            canvas.DragThresholdPx = 10f;

            var graph = new TalentGraphBuilder().AddNode(1, 1).Build();
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, Vector2.zero);
            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(graph)), layout);

            var clickedIds = new List<int>();
            canvas.NodeClicked += id => clickedIds.Add(id);

            canvas.TryGetNodeView(1, out var view);
            var pointer = new PointerEventData(null) { position = new Vector2(500f, 300f) };

            // Clean click (no drag) -> fires NodeClicked
            view.OnPointerDown(pointer);
            view.OnPointerClick(pointer);
            CollectionAssert.AreEqual(new[] { 1 }, clickedIds);

            // Drag exceeding DragThresholdPx -> pans canvas & suppresses click
            Vector2 panBeforeDrag = canvas.PanPosition;
            view.OnPointerDown(pointer);
            view.OnBeginDrag(pointer);
            pointer.delta = new Vector2(25f, 0f);
            pointer.position = new Vector2(525f, 300f);
            view.OnDrag(pointer);
            view.OnEndDrag(pointer);
            view.OnPointerClick(pointer);

            Assert.AreEqual(1, clickedIds.Count, "Click after drag exceeding threshold must be suppressed.");
            Assert.AreNotEqual(panBeforeDrag, canvas.PanPosition, "Canvas should pan when drag exceeds threshold.");

            // Subsequent clean click works normally
            pointer.delta = Vector2.zero;
            view.OnPointerDown(pointer);
            view.OnPointerClick(pointer);
            CollectionAssert.AreEqual(new[] { 1, 1 }, clickedIds);

            // Scroll over node routes to canvas zoom
            float zoomBeforeScroll = canvas.Zoom;
            pointer.scrollDelta = new Vector2(0f, 1f);
            view.OnScroll(pointer);
            Assert.Greater(canvas.Zoom, zoomBeforeScroll);
        }

        [Test]
        public void BatchEdgeRenderer_StraightAndBezierVertexCountsAndHiddenSkip()
        {
            var go = new GameObject("EdgeRenderer", typeof(RectTransform), typeof(UIBatchEdgeRenderer));
            _createdObjects.Add(go);
            var renderer = go.GetComponent<UIBatchEdgeRenderer>();

            var edges = new[]
            {
                new TalentEdgeRenderData(1, 2, new Vector2(0f, 0f), new Vector2(120f, 0f), TalentEdgeState.Active, TalentEdgeHighlight.Normal),
                new TalentEdgeRenderData(2, 3, new Vector2(120f, 0f), new Vector2(240f, 0f), TalentEdgeState.Hidden, TalentEdgeHighlight.Normal)
            };
            renderer.SetEdges(edges);

            // Straight: 1 visible edge => 4 verts, 6 indices (Hidden edge skipped).
            renderer.CurveType = TalentEdgeCurveType.Straight;
            using (var vh = new VertexHelper())
            {
                renderer.PopulateMeshForTest(vh);
                Assert.AreEqual(4, vh.currentVertCount);
                Assert.AreEqual(6, vh.currentIndexCount);
            }

            // QuadraticBezier with 8 segments: 2 * (8 + 1) = 18 verts, 6 * 8 = 48 indices.
            renderer.CurveType = TalentEdgeCurveType.QuadraticBezier;
            renderer.BezierSegments = 8;
            using (var vh = new VertexHelper())
            {
                renderer.PopulateMeshForTest(vh);
                Assert.AreEqual(18, vh.currentVertCount);
                Assert.AreEqual(48, vh.currentIndexCount);

                var vStart = new UIVertex();
                var vEnd = new UIVertex();
                vh.PopulateUIVertex(ref vStart, 0);
                vh.PopulateUIVertex(ref vEnd, 16);
                Assert.AreEqual(0f, vStart.uv0.x, 0.001f);
                Assert.AreEqual(1f, vEnd.uv0.x, 0.001f);
            }

            // Orthogonal & Arc fall back to Straight in v1 (4 verts, 6 indices).
            renderer.CurveType = TalentEdgeCurveType.Orthogonal;
            using (var vh = new VertexHelper())
            {
                renderer.PopulateMeshForTest(vh);
                Assert.AreEqual(4, vh.currentVertCount);
            }

            renderer.CurveType = TalentEdgeCurveType.Arc;
            using (var vh = new VertexHelper())
            {
                renderer.PopulateMeshForTest(vh);
                Assert.AreEqual(4, vh.currentVertCount);
            }

            // Degenerate zero-length edge emits 0 vertices.
            renderer.CurveType = TalentEdgeCurveType.Straight;
            renderer.SetEdges(new[]
            {
                new TalentEdgeRenderData(1, 2, new Vector2(50f, 50f), new Vector2(50f, 50f), TalentEdgeState.Active, TalentEdgeHighlight.Normal)
            });
            using (var vh = new VertexHelper())
            {
                renderer.PopulateMeshForTest(vh);
                Assert.AreEqual(0, vh.currentVertCount);
            }
        }

        [Test]
        public void EmptyGraphZeroViewportSingleNodeSoftClampAndOffCenterScrollAnchor()
        {
            var canvas = CreateCanvasRig(Vector2.zero, out _, out _, out var edgeRenderer);

            // Empty graph bind & FitToViewport must not throw.
            var emptyGraph = new TalentGraphBuilder().Build();
            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(emptyGraph)), new TalentTreeLayoutData());
            Assert.AreEqual(0, canvas.ActiveNodeCount);
            Assert.AreEqual(0, edgeRenderer.LastEdges.Count);
            canvas.FitToViewport(0.75f, 1.0f, 48f);
            Assert.AreEqual(1.0f, canvas.Zoom, 0.001f);

            // Single node (radius = 0) with 0-size viewport safely falls back to clamped zoom and centers on node.
            var singleGraph = new TalentGraphBuilder().AddNode(1, 1).Build();
            var singleLayout = new TalentTreeLayoutData();
            singleLayout.SetPosition(1, new Vector2(80f, -40f));
            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(singleGraph), radius: 0f), singleLayout);
            canvas.FitToViewport(0.75f, 1.0f, 48f);
            Assert.AreEqual(1.0f, canvas.Zoom, 0.001f);
            Assert.AreEqual(-80f, canvas.PanPosition.x, 0.01f);
            Assert.AreEqual(40f, canvas.PanPosition.y, 0.01f);

            // Soft bounds clamping when content is smaller than viewport.
            canvas.Viewport.sizeDelta = new Vector2(1280f, 720f);
            canvas.BoundsMargin = 100f;
            canvas.SetViewportTransform(new Vector2(99999f, -99999f), 1.0f);
            Assert.AreEqual(-(80f - 100f), canvas.PanPosition.x, 0.01f);
            Assert.AreEqual(-(-40f + 100f), canvas.PanPosition.y, 0.01f);

            // Off-center cursor anchor scroll zoom keeps content point under cursor stationary.
            canvas.SetViewportTransform(Vector2.zero, 1.0f);
            var scrollEvent = new PointerEventData(null)
            {
                position = new Vector2(200f, 120f),
                scrollDelta = new Vector2(0f, 1f)
            };
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas.Viewport, scrollEvent.position, null, out var anchor);
            Vector2 contentPointBefore = (anchor - canvas.PanPosition) / canvas.Zoom;

            canvas.OnScroll(scrollEvent);
            Vector2 contentPointAfter = (anchor - canvas.PanPosition) / canvas.Zoom;

            Assert.Greater(canvas.Zoom, 1.0f);
            Assert.AreEqual(contentPointBefore.x, contentPointAfter.x, 0.01f);
            Assert.AreEqual(contentPointBefore.y, contentPointAfter.y, 0.01f);
        }

        [Test]
        public void OverlappingNodesSkipEdgeEndToEnd_AndPointerButtonThresholdRules()
        {
            var canvas = CreateCanvasRig(new Vector2(1000f, 600f), out _, out _, out var edgeRenderer);
            canvas.DragThresholdPx = 12f;

            // Two nodes 20px apart with radius 32px each -> edge must be skipped end-to-end.
            var graph = new TalentGraphBuilder()
                .AddNode(1, 1)
                .AddNode(2, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();
            var layout = new TalentTreeLayoutData();
            layout.SetPosition(1, new Vector2(0f, 0f));
            layout.SetPosition(2, new Vector2(20f, 0f));

            canvas.Bind(new RuntimeViewSource(new TalentTreeRuntime(graph), radius: 32f), layout);
            Assert.AreEqual(0, edgeRenderer.LastEdges.Count, "Overlapping nodes must not produce inverted edges.");

            int nodeClicks = 0;
            int bgClicks = 0;
            canvas.NodeClicked += _ => nodeClicks++;
            canvas.BackgroundClicked += () => bgClicks++;

            canvas.TryGetNodeView(1, out var view1);

            // 1) Micro-jitter (< DragThresholdPx) with useDragThreshold=false and dragging=true still fires NodeClicked.
            var jitter = new PointerEventData(null)
            {
                button = PointerEventData.InputButton.Left,
                position = new Vector2(100f, 100f)
            };
            view1.OnInitializePotentialDrag(jitter);
            Assert.IsFalse(jitter.useDragThreshold);
            view1.OnPointerDown(jitter);
            view1.OnBeginDrag(jitter);
            jitter.dragging = true;
            jitter.delta = new Vector2(4f, 0f);
            jitter.position = new Vector2(104f, 100f);
            view1.OnDrag(jitter);
            view1.OnEndDrag(jitter);
            view1.OnPointerClick(jitter);
            Assert.AreEqual(1, nodeClicks);

            // 2) Right-click on node and background must be ignored.
            var rightClick = new PointerEventData(null) { button = PointerEventData.InputButton.Right };
            view1.OnPointerDown(rightClick);
            view1.OnPointerClick(rightClick);
            canvas.OnPointerClick(rightClick);
            Assert.AreEqual(1, nodeClicks);
            Assert.AreEqual(0, bgClicks);

            // 3) Background drag exceeding DragThresholdPx suppresses BackgroundClicked.
            var bgDrag = new PointerEventData(null)
            {
                button = PointerEventData.InputButton.Left,
                position = new Vector2(200f, 200f)
            };
            canvas.OnPointerDown(bgDrag);
            canvas.OnBeginDrag(bgDrag);
            bgDrag.delta = new Vector2(30f, 0f);
            bgDrag.position = new Vector2(230f, 200f);
            canvas.OnDrag(bgDrag);
            canvas.OnEndDrag(bgDrag);
            canvas.OnPointerClick(bgDrag);
            Assert.AreEqual(0, bgClicks);

            // Clean background click works.
            var bgClick = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            canvas.OnPointerDown(bgClick);
            canvas.OnPointerClick(bgClick);
            Assert.AreEqual(1, bgClicks);
        }

        [Test]
        public void HighlightEdgeCases_AndRebindDifferentGraphEmitsHoverExitWithoutFakeDiff()
        {
            var canvas = CreateCanvasRig(new Vector2(1280f, 720f), out _, out _, out var edgeRenderer);

            var graphA = new TalentGraphBuilder()
                .AddNode(1, 2)
                .AddNode(2, 1, prerequisites: new[] { new TalentPrerequisite(1, 1) })
                .Build();
            var layoutA = new TalentTreeLayoutData();
            layoutA.SetPosition(1, new Vector2(0f, 0f));
            layoutA.SetPosition(2, new Vector2(200f, 0f));

            var runtimeA = new TalentTreeRuntime(graphA);
            canvas.Bind(new RuntimeViewSource(runtimeA), layoutA);

            // Predicate returning false for all nodes dims all nodes and all edges.
            canvas.SetHighlightPredicate(_ => false);
            canvas.TryGetNodeView(1, out var v1A);
            Assert.IsTrue(((TestNodeView)v1A).LastContext.IsDimmed);
            Assert.IsFalse(((TestNodeView)v1A).LastContext.IsHighlighted);
            Assert.AreEqual(TalentEdgeHighlight.Dimmed, edgeRenderer.LastEdges[0].Highlight);

            // SetHighlightPredicate(null) clears dimming cleanly.
            canvas.SetHighlightPredicate(null);
            Assert.IsFalse(((TestNodeView)v1A).LastContext.IsDimmed);
            Assert.AreEqual(TalentEdgeHighlight.Normal, edgeRenderer.LastEdges[0].Highlight);

            // HighlightPrerequisites(unknownId) and SelectNode(unknownId) safely clear/ignore.
            canvas.HighlightPrerequisites(9999);
            Assert.IsFalse(((TestNodeView)v1A).LastContext.IsDimmed);
            canvas.SelectNode(9999);
            Assert.IsFalse(canvas.HasSelectedNode);

            // Hover node 1, then rebind to a DIFFERENT graph where node 1 is already level 2:
            // Must emit NodeHoverChanged(1, false), recycle extra view to pool, and NOT fabricate JustUpgraded.
            var hoverEvents = new List<(int id, bool entered)>();
            canvas.NodeHoverChanged += (id, entered) => hoverEvents.Add((id, entered));
            v1A.OnPointerEnter(new PointerEventData(null));

            var graphB = new TalentGraphBuilder().AddNode(1, 2).Build();
            var runtimeB = new TalentTreeRuntime(graphB);
            runtimeB.TryUpgrade(1, out _);
            runtimeB.TryUpgrade(1, out _);

            var layoutB = new TalentTreeLayoutData();
            layoutB.SetPosition(1, Vector2.zero);

            canvas.Bind(new RuntimeViewSource(runtimeB), layoutB);

            Assert.AreEqual(2, hoverEvents.Count);
            Assert.AreEqual((1, true), hoverEvents[0]);
            Assert.AreEqual((1, false), hoverEvents[1]);
            Assert.AreEqual(1, canvas.ActiveNodeCount);
            Assert.AreEqual(1, canvas.PooledNodeCount);

            canvas.TryGetNodeView(1, out var v1B);
            Assert.IsTrue(((TestNodeView)v1B).LastContext.IsImmediate);
            Assert.IsFalse(((TestNodeView)v1B).LastContext.JustUpgraded);
        }
    }
}
