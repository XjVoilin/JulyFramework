using System;
using System.Collections.Generic;
using July.TalentTree;
using UnityEngine;
using UnityEngine.EventSystems;

namespace July.TalentTree.UI
{
    [Serializable]
    public struct TalentKeyedPrefab
    {
        public string visualKey;
        public UITalentNodeView prefab;

        public TalentKeyedPrefab(string visualKey, UITalentNodeView prefab)
        {
            this.visualKey = visualKey;
            this.prefab = prefab;
        }
    }

    public sealed class UITalentGraphCanvas : MonoBehaviour,
        IInitializePotentialDragHandler,
        IPointerDownHandler,
        IPointerClickHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IScrollHandler
    {
        private const string DefaultPoolKey = "";

        [Header("Containers")]
        [SerializeField] private RectTransform _viewport;
        [SerializeField] private RectTransform _content;
        [SerializeField] private RectTransform _edgeLayer;
        [SerializeField] private RectTransform _nodeLayer;
        [SerializeField] private MonoBehaviour _edgeRendererBehaviour;

        [Header("Node Prefabs")]
        [SerializeField] private UITalentNodeView _defaultPrefab;
        [SerializeField] private TalentKeyedPrefab[] _keyedPrefabs = Array.Empty<TalentKeyedPrefab>();

        [Header("Interaction")]
        [SerializeField] private bool _allowPan = true;
        [SerializeField] private bool _allowZoom = true;
        [SerializeField] private float _minZoom = 0.5f;
        [SerializeField] private float _maxZoom = 1.6f;
        [SerializeField] private float _zoomStep = 0.12f;
        [SerializeField] private float _dragThresholdPx = 8f;
        [SerializeField] private float _edgeGap = 4f;
        [SerializeField] private float _boundsMargin = 120f;

        private readonly Dictionary<string, Stack<UITalentNodeView>> _pool =
            new Dictionary<string, Stack<UITalentNodeView>>(StringComparer.Ordinal);
        private readonly Dictionary<int, UITalentNodeView> _activeViews = new Dictionary<int, UITalentNodeView>();
        private readonly Dictionary<int, Vector2> _nodePositions = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, TalentNodeSnapshot> _previousSnapshots =
            new Dictionary<int, TalentNodeSnapshot>();
        private readonly Dictionary<int, TalentNodeSnapshot> _currentSnapshots =
            new Dictionary<int, TalentNodeSnapshot>();
        private readonly HashSet<int> _highlightNodes = new HashSet<int>();
        private readonly List<TalentEdgeRenderData> _edgeBuffer = new List<TalentEdgeRenderData>();

        private ITalentGraphViewSource _source;
        private ITalentEdgeRenderer _edgeRenderer;
        private Func<int, bool> _highlightPredicate;
        private bool _useInternalHighlightSet;

        private Vector2 _contentMin;
        private Vector2 _contentMax;
        private bool _hasContentBounds;

        private Vector2 _panPosition;
        private float _zoom = 1f;

        private bool _hasSelectedNode;
        private int _selectedNodeId;
        private bool _hasHoveredNode;
        private int _hoveredNodeId;

        private float _dragAccumulatedDistance;
        private bool _dragExceededThreshold;
        private Vector2 _lastDragLocalPoint;
        private bool _hasLastDragLocalPoint;

        public RectTransform Viewport => _viewport;
        public RectTransform Content => _content;
        public RectTransform EdgeLayer => _edgeLayer;
        public RectTransform NodeLayer => _nodeLayer;

        public bool AllowPan
        {
            get => _allowPan;
            set => _allowPan = value;
        }

        public bool AllowZoom
        {
            get => _allowZoom;
            set => _allowZoom = value;
        }

        public float MinZoom
        {
            get => _minZoom;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value > 0.01f)
                {
                    _minZoom = value;
                    if (_maxZoom < _minZoom)
                    {
                        _maxZoom = _minZoom;
                    }
                }
            }
        }

        public float MaxZoom
        {
            get => _maxZoom;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value > 0.01f)
                {
                    _maxZoom = Mathf.Max(value, _minZoom);
                }
            }
        }

        public float ZoomStep
        {
            get => _zoomStep;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value > 0.01f && value < 2f)
                {
                    _zoomStep = value;
                }
            }
        }

        public float DragThresholdPx
        {
            get => _dragThresholdPx;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value >= 0f)
                {
                    _dragThresholdPx = value;
                }
            }
        }

        public float EdgeGap
        {
            get => _edgeGap;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value >= 0f)
                {
                    _edgeGap = value;
                }
            }
        }

        public float BoundsMargin
        {
            get => _boundsMargin;
            set
            {
                if (TalentTreeLayoutData.IsFinite(value) && value >= 0f)
                {
                    _boundsMargin = value;
                }
            }
        }

        public Vector2 PanPosition => _panPosition;
        public float Zoom => _zoom;
        public bool HasSelectedNode => _hasSelectedNode;
        public int SelectedNodeId => _selectedNodeId;
        public int ActiveNodeCount => _activeViews.Count;

        public int PooledNodeCount
        {
            get
            {
                int total = 0;
                foreach (var stack in _pool.Values)
                {
                    total += stack.Count;
                }

                return total;
            }
        }

        public event Action<Vector2, float> ViewportChanged;
        public event Action<int> NodeClicked;
        public event Action<int, bool> NodeHoverChanged;
        public event Action BackgroundClicked;

        public void ConfigureContainers(
            RectTransform viewport,
            RectTransform content,
            RectTransform edgeLayer,
            RectTransform nodeLayer,
            ITalentEdgeRenderer edgeRenderer = null)
        {
            _viewport = viewport;
            _content = content;
            _edgeLayer = edgeLayer;
            _nodeLayer = nodeLayer;

            if (edgeRenderer != null)
            {
                _edgeRenderer = edgeRenderer;
                _edgeRendererBehaviour = edgeRenderer as MonoBehaviour;
            }
            else if (_edgeRendererBehaviour is ITalentEdgeRenderer serializedRenderer)
            {
                _edgeRenderer = serializedRenderer;
            }
        }

        public void ConfigurePrefabs(UITalentNodeView defaultPrefab, TalentKeyedPrefab[] keyedPrefabs = null)
        {
            _defaultPrefab = defaultPrefab;
            _keyedPrefabs = keyedPrefabs ?? Array.Empty<TalentKeyedPrefab>();
        }

        public void SetEdgeRenderer(ITalentEdgeRenderer edgeRenderer)
        {
            _edgeRenderer = edgeRenderer;
            _edgeRendererBehaviour = edgeRenderer as MonoBehaviour;
        }

        public void Bind(ITalentGraphViewSource source, TalentTreeLayoutData layout)
        {
            ResolveEdgeRendererIfNeeded();

            if (_hasHoveredNode)
            {
                int prevHoveredId = _hoveredNodeId;
                _hasHoveredNode = false;
                _hoveredNodeId = 0;
                NodeHoverChanged?.Invoke(prevHoveredId, false);
            }

            RecycleAllActiveViews();

            _source = source;
            _previousSnapshots.Clear();
            _currentSnapshots.Clear();
            _nodePositions.Clear();
            _highlightNodes.Clear();
            _highlightPredicate = null;
            _useInternalHighlightSet = false;
            _hasSelectedNode = false;
            _selectedNodeId = 0;
            _hasContentBounds = false;
            _dragAccumulatedDistance = 0f;
            _dragExceededThreshold = false;
            _hasLastDragLocalPoint = false;
            _lastDragLocalPoint = Vector2.zero;

            if (source == null || source.Graph == null)
            {
                ClearEdgeRendererSafely();
                return;
            }

            var graph = source.Graph;
            var resolvedLayout = layout ?? new TalentTreeLayoutData();
            var nodes = graph.Nodes;

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;

            for (int i = 0; i < nodes.Count; i++)
            {
                int nodeId = nodes[i].NodeId;
                Vector2 pos = resolvedLayout.ResolvePosition(graph, nodeId);
                pos = SanitizeVector2(pos);
                _nodePositions[nodeId] = pos;

                float radius = SanitizeRadius(source.GetNodeRadius(nodeId));
                if (pos.x - radius < minX) minX = pos.x - radius;
                if (pos.y - radius < minY) minY = pos.y - radius;
                if (pos.x + radius > maxX) maxX = pos.x + radius;
                if (pos.y + radius > maxY) maxY = pos.y + radius;

                string visualKey = source.GetVisualKey(nodeId);
                var view = AcquireView(visualKey);
                if (view != null)
                {
                    if (view.transform is RectTransform rt)
                    {
                        rt.anchoredPosition = pos;
                        rt.localScale = Vector3.one;
                        rt.localRotation = Quaternion.identity;
                    }

                    view.gameObject.SetActive(true);
                    view.BindCanvas(this, nodeId, ResolvePoolKey(visualKey));
                    _activeViews[nodeId] = view;
                }
            }

            if (nodes.Count > 0)
            {
                _contentMin = new Vector2(minX, minY);
                _contentMax = new Vector2(maxX, maxY);
                _hasContentBounds = true;
            }

            RefreshAll(isImmediate: true);
        }

        public void RefreshAll(bool isImmediate = false)
        {
            if (_source == null || _source.Graph == null)
            {
                return;
            }

            ResolveEdgeRendererIfNeeded();
            var graph = _source.Graph;
            var nodes = graph.Nodes;
            _currentSnapshots.Clear();

            bool highlightActive = IsHighlightActive();

            for (int i = 0; i < nodes.Count; i++)
            {
                int nodeId = nodes[i].NodeId;
                var curr = _source.GetNodeSnapshot(nodeId);
                _currentSnapshots[nodeId] = curr;

                bool hadPrev = _previousSnapshots.TryGetValue(nodeId, out var prev);

                bool justRevealed = !isImmediate
                    && hadPrev
                    && prev.Visibility == TalentVisibility.Hidden
                    && curr.Visibility != TalentVisibility.Hidden;

                bool justClarified = !isImmediate
                    && hadPrev
                    && prev.Visibility == TalentVisibility.Silhouette
                    && curr.Visibility == TalentVisibility.Visible;

                bool justUnlocked = !isImmediate
                    && hadPrev
                    && (prev.State == TalentNodeState.Locked || prev.State == TalentNodeState.ConditionFailed)
                    && (curr.State == TalentNodeState.Available || curr.State == TalentNodeState.InsufficientCost);

                bool justUpgraded = !isImmediate
                    && hadPrev
                    && curr.Level > prev.Level;

                _previousSnapshots[nodeId] = curr;

                bool isHighlighted = highlightActive && IsNodeHighlighted(nodeId);
                bool isDimmed = highlightActive && !isHighlighted;
                bool isSelected = _hasSelectedNode && _selectedNodeId == nodeId;

                if (_activeViews.TryGetValue(nodeId, out var view) && view != null)
                {
                    var ctx = new TalentNodeViewContext(
                        curr,
                        isSelected,
                        isHighlighted,
                        isDimmed,
                        justRevealed,
                        justClarified,
                        justUnlocked,
                        justUpgraded,
                        isImmediate);
                    view.OnRender(in ctx);
                }
            }

            RebuildEdges(graph, highlightActive);
        }

        public void SelectNode(int nodeId)
        {
            if (_source == null || _source.Graph == null || !_source.Graph.ContainsNode(nodeId))
            {
                return;
            }

            if (_hasSelectedNode && _selectedNodeId == nodeId)
            {
                return;
            }

            _hasSelectedNode = true;
            _selectedNodeId = nodeId;
            RenderVisualStateOnly();
        }

        public void ClearSelection()
        {
            if (!_hasSelectedNode)
            {
                return;
            }

            _hasSelectedNode = false;
            _selectedNodeId = 0;
            RenderVisualStateOnly();
        }

        public void SetHighlightPredicate(Func<int, bool> predicate)
        {
            _highlightPredicate = predicate;
            _useInternalHighlightSet = false;
            _highlightNodes.Clear();
            RenderVisualStateOnly();
        }

        public void HighlightPrerequisites(int nodeId)
        {
            if (_source == null || _source.Graph == null || !_source.Graph.ContainsNode(nodeId))
            {
                ClearHighlight();
                return;
            }

            _highlightPredicate = null;
            _highlightNodes.Clear();
            _highlightNodes.Add(nodeId);
            _source.Graph.CollectAncestors(nodeId, _highlightNodes);
            _useInternalHighlightSet = true;
            RenderVisualStateOnly();
        }

        public void ClearHighlight()
        {
            bool wasActive = IsHighlightActive();
            _highlightPredicate = null;
            _useInternalHighlightSet = false;
            _highlightNodes.Clear();

            if (wasActive)
            {
                RenderVisualStateOnly();
            }
        }

        public bool TryGetNodeLocalPosition(int nodeId, out Vector2 position)
        {
            return _nodePositions.TryGetValue(nodeId, out position);
        }

        public bool TryGetNodeView(int nodeId, out UITalentNodeView view)
        {
            return _activeViews.TryGetValue(nodeId, out view);
        }

        public void FitToViewport(float minZoom, float maxZoom, float padding = 48f)
        {
            float safeMin = TalentTreeLayoutData.IsFinite(minZoom) && minZoom > 0.01f ? minZoom : 0.1f;
            float safeMax = TalentTreeLayoutData.IsFinite(maxZoom) && maxZoom >= safeMin ? maxZoom : safeMin;
            float safePadding = TalentTreeLayoutData.IsFinite(padding) && padding >= 0f ? padding : 0f;

            if (!_hasContentBounds || _viewport == null || _content == null)
            {
                float fallbackZoom = Mathf.Clamp(1f, safeMin, safeMax);
                ApplyViewportTransform(Vector2.zero, fallbackZoom, clampZoomToCanvasLimits: false);
                return;
            }

            Vector2 viewportSize = _viewport.rect.size;
            if (!TalentTreeLayoutData.IsFinite(viewportSize.x)
                || !TalentTreeLayoutData.IsFinite(viewportSize.y)
                || viewportSize.x <= 0.01f
                || viewportSize.y <= 0.01f)
            {
                float fallbackZoom = Mathf.Clamp(1f, safeMin, safeMax);
                Vector2 fallbackCenter = (_contentMin + _contentMax) * 0.5f;
                ApplyViewportTransform(-fallbackCenter * fallbackZoom, fallbackZoom, clampZoomToCanvasLimits: false);
                return;
            }

            float availW = Mathf.Max(1f, viewportSize.x - safePadding * 2f);
            float availH = Mathf.Max(1f, viewportSize.y - safePadding * 2f);

            Vector2 boundsSize = _contentMax - _contentMin;
            float contentW = Mathf.Max(1f, boundsSize.x);
            float contentH = Mathf.Max(1f, boundsSize.y);

            float fitZoom = Mathf.Min(availW / contentW, availH / contentH);
            float targetZoom = Mathf.Clamp(fitZoom, safeMin, safeMax);

            Vector2 boundsCenter = (_contentMin + _contentMax) * 0.5f;
            Vector2 targetPan = -boundsCenter * targetZoom;

            ApplyViewportTransform(targetPan, targetZoom, clampZoomToCanvasLimits: false);
        }

        public void CenterOnNode(int nodeId)
        {
            if (!_nodePositions.TryGetValue(nodeId, out var nodePos))
            {
                return;
            }

            Vector2 targetPan = -nodePos * _zoom;
            ApplyViewportTransform(targetPan, _zoom, clampZoomToCanvasLimits: false);
        }

        public void SetViewportTransform(Vector2 pan, float zoom)
        {
            ApplyViewportTransform(pan, zoom, clampZoomToCanvasLimits: true);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            HandleInitializePotentialDrag(eventData);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            HandlePointerDown(eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!IsPrimaryPointer(eventData))
            {
                return;
            }

            if (_dragExceededThreshold)
            {
                _dragExceededThreshold = false;
                return;
            }

            BackgroundClicked?.Invoke();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            HandleBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            HandleDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            HandleEndDrag(eventData);
        }

        public void OnScroll(PointerEventData eventData)
        {
            HandleScroll(eventData);
        }

        internal void HandleInitializePotentialDrag(PointerEventData eventData)
        {
            if (eventData != null)
            {
                eventData.useDragThreshold = false;
            }
        }

        internal void HandlePointerDown(PointerEventData eventData)
        {
            if (!IsPrimaryPointer(eventData))
            {
                return;
            }

            _dragExceededThreshold = false;
            _dragAccumulatedDistance = 0f;
            _hasLastDragLocalPoint = false;
        }

        internal void HandleNodePointerClick(int nodeId, PointerEventData eventData)
        {
            if (!IsPrimaryPointer(eventData))
            {
                return;
            }

            if (_dragExceededThreshold)
            {
                _dragExceededThreshold = false;
                return;
            }

            NodeClicked?.Invoke(nodeId);
        }

        internal void HandleNodePointerEnter(int nodeId)
        {
            if (_hasHoveredNode && _hoveredNodeId == nodeId)
            {
                return;
            }

            if (_hasHoveredNode)
            {
                int prevId = _hoveredNodeId;
                _hasHoveredNode = false;
                NodeHoverChanged?.Invoke(prevId, false);
            }

            _hasHoveredNode = true;
            _hoveredNodeId = nodeId;
            NodeHoverChanged?.Invoke(nodeId, true);
        }

        internal void HandleNodePointerExit(int nodeId)
        {
            if (_hasHoveredNode && _hoveredNodeId == nodeId)
            {
                _hasHoveredNode = false;
                _hoveredNodeId = 0;
                NodeHoverChanged?.Invoke(nodeId, false);
            }
        }

        internal void HandleBeginDrag(PointerEventData eventData)
        {
            if (!IsPrimaryPointer(eventData))
            {
                return;
            }

            _dragAccumulatedDistance = 0f;
            _dragExceededThreshold = false;
            _hasLastDragLocalPoint = TryGetViewportLocalPoint(eventData, out _lastDragLocalPoint);
        }

        internal void HandleDrag(PointerEventData eventData)
        {
            if (eventData == null || !IsPrimaryPointer(eventData))
            {
                return;
            }

            Vector2 screenDelta = SanitizeVector2(eventData.delta);
            _dragAccumulatedDistance += screenDelta.magnitude;

            if (!_dragExceededThreshold)
            {
                if (_dragAccumulatedDistance < _dragThresholdPx)
                {
                    if (TryGetViewportLocalPoint(eventData, out var currentLocal))
                    {
                        _lastDragLocalPoint = currentLocal;
                        _hasLastDragLocalPoint = true;
                    }

                    return;
                }

                _dragExceededThreshold = true;
            }

            if (!_allowPan)
            {
                return;
            }

            Vector2 localDelta;
            if (TryGetViewportLocalPoint(eventData, out var newLocalPoint))
            {
                localDelta = _hasLastDragLocalPoint ? newLocalPoint - _lastDragLocalPoint : screenDelta;
                if (localDelta.sqrMagnitude < 0.000001f && screenDelta.sqrMagnitude > 0.000001f)
                {
                    localDelta = screenDelta;
                }

                _lastDragLocalPoint = newLocalPoint;
                _hasLastDragLocalPoint = true;
            }
            else
            {
                localDelta = screenDelta;
            }

            if (localDelta.sqrMagnitude < 0.000001f)
            {
                return;
            }

            ApplyViewportTransform(_panPosition + localDelta, _zoom, clampZoomToCanvasLimits: false);
        }

        internal void HandleEndDrag(PointerEventData eventData)
        {
            if (!IsPrimaryPointer(eventData))
            {
                return;
            }

            _hasLastDragLocalPoint = false;
        }

        internal void HandleScroll(PointerEventData eventData)
        {
            if (!_allowZoom || eventData == null)
            {
                return;
            }

            float scrollY = eventData.scrollDelta.y;
            if (!TalentTreeLayoutData.IsFinite(scrollY) || Mathf.Abs(scrollY) < 0.0001f)
            {
                return;
            }

            float stepFactor = 1f + _zoomStep;
            float factor = scrollY > 0f ? stepFactor : (1f / stepFactor);
            float oldZoom = _zoom;
            float newZoom = Mathf.Clamp(oldZoom * factor, _minZoom, _maxZoom);

            if (Mathf.Approximately(newZoom, oldZoom))
            {
                return;
            }

            Vector2 anchor = Vector2.zero;
            if (TryGetViewportLocalPoint(eventData, out var localPoint))
            {
                anchor = localPoint;
            }

            float ratio = newZoom / oldZoom;
            Vector2 newPan = anchor - (anchor - _panPosition) * ratio;

            ApplyViewportTransform(newPan, newZoom, clampZoomToCanvasLimits: true);
        }

        private void OnDestroy()
        {
            foreach (var view in _activeViews.Values)
            {
                if (view != null)
                {
                    view.UnbindCanvas();
                    if (Application.isPlaying && !view.transform.IsChildOf(transform))
                    {
                        Destroy(view.gameObject);
                    }
                }
            }

            _activeViews.Clear();

            foreach (var stack in _pool.Values)
            {
                while (stack.Count > 0)
                {
                    var pooled = stack.Pop();
                    if (pooled != null && Application.isPlaying && !pooled.transform.IsChildOf(transform))
                    {
                        Destroy(pooled.gameObject);
                    }
                }
            }

            _pool.Clear();
            _previousSnapshots.Clear();
            _currentSnapshots.Clear();
            _nodePositions.Clear();
            _highlightNodes.Clear();
            _edgeBuffer.Clear();
            ClearEdgeRendererSafely();
            _source = null;
        }

        public void ClearPool()
        {
            foreach (var stack in _pool.Values)
            {
                while (stack.Count > 0)
                {
                    var pooled = stack.Pop();
                    DestroyViewObject(pooled);
                }
            }

            _pool.Clear();
        }

        private void RenderVisualStateOnly()
        {
            if (_source == null || _source.Graph == null)
            {
                return;
            }

            ResolveEdgeRendererIfNeeded();
            var graph = _source.Graph;
            var nodes = graph.Nodes;
            bool highlightActive = IsHighlightActive();

            for (int i = 0; i < nodes.Count; i++)
            {
                int nodeId = nodes[i].NodeId;
                if (!_currentSnapshots.TryGetValue(nodeId, out var snap))
                {
                    snap = _source.GetNodeSnapshot(nodeId);
                    _currentSnapshots[nodeId] = snap;
                }

                bool isHighlighted = highlightActive && IsNodeHighlighted(nodeId);
                bool isDimmed = highlightActive && !isHighlighted;
                bool isSelected = _hasSelectedNode && _selectedNodeId == nodeId;

                if (_activeViews.TryGetValue(nodeId, out var view) && view != null)
                {
                    var ctx = new TalentNodeViewContext(
                        snap,
                        isSelected,
                        isHighlighted,
                        isDimmed,
                        justRevealed: false,
                        justClarified: false,
                        justUnlocked: false,
                        justUpgraded: false,
                        isImmediate: true);
                    view.OnRender(in ctx);
                }
            }

            RebuildEdges(graph, highlightActive);
        }

        private void RebuildEdges(TalentGraph graph, bool highlightActive)
        {
            _edgeBuffer.Clear();

            if (!IsEdgeRendererAlive())
            {
                return;
            }

            var nodes = graph.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                var toSpec = nodes[i];
                int toId = toSpec.NodeId;
                var prereqs = toSpec.Prerequisites;
                if (prereqs.Count == 0)
                {
                    continue;
                }

                if (!_nodePositions.TryGetValue(toId, out var toPos))
                {
                    continue;
                }

                var toSnap = _currentSnapshots[toId];
                float toRadius = SanitizeRadius(_source.GetNodeRadius(toId));

                for (int j = 0; j < prereqs.Count; j++)
                {
                    var prereq = prereqs[j];
                    int fromId = prereq.NodeId;
                    if (!_nodePositions.TryGetValue(fromId, out var fromPos))
                    {
                        continue;
                    }

                    var fromSnap = _currentSnapshots[fromId];
                    float fromRadius = SanitizeRadius(_source.GetNodeRadius(fromId));

                    if (!UIBatchEdgeRenderer.TryTrimEndpoints(
                        fromPos,
                        toPos,
                        fromRadius,
                        toRadius,
                        _edgeGap,
                        out var startPos,
                        out var endPos))
                    {
                        continue;
                    }

                    var edgeState = EvaluateEdgeState(fromSnap, toSnap, prereq.MinLevel);
                    var edgeHighlight = EvaluateEdgeHighlight(fromId, toId, highlightActive);

                    _edgeBuffer.Add(new TalentEdgeRenderData(
                        fromId,
                        toId,
                        startPos,
                        endPos,
                        edgeState,
                        edgeHighlight));
                }
            }

            _edgeRenderer.SetEdges(_edgeBuffer);
        }

        private static TalentEdgeState EvaluateEdgeState(
            TalentNodeSnapshot fromSnap,
            TalentNodeSnapshot toSnap,
            int minLevel)
        {
            if (fromSnap.Visibility == TalentVisibility.Hidden || toSnap.Visibility == TalentVisibility.Hidden)
            {
                return TalentEdgeState.Hidden;
            }

            if (fromSnap.Visibility == TalentVisibility.Silhouette || toSnap.Visibility == TalentVisibility.Silhouette)
            {
                return TalentEdgeState.Silhouette;
            }

            if (fromSnap.State == TalentNodeState.Excluded || toSnap.State == TalentNodeState.Excluded)
            {
                return TalentEdgeState.Excluded;
            }

            if (fromSnap.Level >= minLevel && toSnap.Level > 0)
            {
                return TalentEdgeState.Active;
            }

            if (fromSnap.Level >= minLevel
                && (toSnap.State == TalentNodeState.Available || toSnap.State == TalentNodeState.InsufficientCost))
            {
                return TalentEdgeState.Unlockable;
            }

            return TalentEdgeState.Locked;
        }

        private TalentEdgeHighlight EvaluateEdgeHighlight(int fromId, int toId, bool highlightActive)
        {
            if (!highlightActive)
            {
                return TalentEdgeHighlight.Normal;
            }

            return IsNodeHighlighted(fromId) && IsNodeHighlighted(toId)
                ? TalentEdgeHighlight.Highlighted
                : TalentEdgeHighlight.Dimmed;
        }

        private bool IsHighlightActive()
        {
            return _useInternalHighlightSet || _highlightPredicate != null;
        }

        private bool IsNodeHighlighted(int nodeId)
        {
            if (_useInternalHighlightSet)
            {
                return _highlightNodes.Contains(nodeId);
            }

            return _highlightPredicate != null && _highlightPredicate(nodeId);
        }

        private void ApplyViewportTransform(Vector2 targetPan, float targetZoom, bool clampZoomToCanvasLimits)
        {
            float safeZoom = TalentTreeLayoutData.IsFinite(targetZoom) && targetZoom > 0.01f
                ? targetZoom
                : _zoom;

            if (clampZoomToCanvasLimits)
            {
                safeZoom = Mathf.Clamp(safeZoom, _minZoom, _maxZoom);
            }

            Vector2 safePan = SanitizeVector2(targetPan);
            if (_hasContentBounds)
            {
                float margin = Mathf.Max(0f, _boundsMargin);
                float minPanX = -(_contentMax.x + margin) * safeZoom;
                float maxPanX = -(_contentMin.x - margin) * safeZoom;
                float minPanY = -(_contentMax.y + margin) * safeZoom;
                float maxPanY = -(_contentMin.y - margin) * safeZoom;

                if (minPanX > maxPanX)
                {
                    float mid = (minPanX + maxPanX) * 0.5f;
                    minPanX = maxPanX = mid;
                }

                if (minPanY > maxPanY)
                {
                    float mid = (minPanY + maxPanY) * 0.5f;
                    minPanY = maxPanY = mid;
                }

                safePan.x = Mathf.Clamp(safePan.x, minPanX, maxPanX);
                safePan.y = Mathf.Clamp(safePan.y, minPanY, maxPanY);
            }

            _zoom = safeZoom;
            _panPosition = safePan;

            if (_content != null)
            {
                _content.localScale = new Vector3(_zoom, _zoom, 1f);
                _content.anchoredPosition = _panPosition;
            }

            ViewportChanged?.Invoke(_panPosition, _zoom);
        }

        private bool TryGetViewportLocalPoint(PointerEventData eventData, out Vector2 localPoint)
        {
            if (_viewport == null || eventData == null)
            {
                localPoint = Vector2.zero;
                return false;
            }

            return RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _viewport,
                eventData.position,
                eventData.pressEventCamera != null ? eventData.pressEventCamera : eventData.enterEventCamera,
                out localPoint);
        }

        private UITalentNodeView AcquireView(string visualKey)
        {
            string poolKey = ResolvePoolKey(visualKey);
            if (_pool.TryGetValue(poolKey, out var stack))
            {
                while (stack.Count > 0)
                {
                    var pooled = stack.Pop();
                    if (pooled != null)
                    {
                        return pooled;
                    }
                }
            }

            var prefab = ResolvePrefab(poolKey);
            if (prefab == null)
            {
                return null;
            }

            Transform parent = _nodeLayer != null ? _nodeLayer : transform;
            return Instantiate(prefab, parent, false);
        }

        private void RecycleAllActiveViews()
        {
            foreach (var view in _activeViews.Values)
            {
                if (view == null)
                {
                    continue;
                }

                string key = view.VisualKey ?? DefaultPoolKey;
                view.UnbindCanvas();
                view.gameObject.SetActive(false);

                if (!_pool.TryGetValue(key, out var stack))
                {
                    stack = new Stack<UITalentNodeView>();
                    _pool.Add(key, stack);
                }

                stack.Push(view);
            }

            _activeViews.Clear();
        }

        private string ResolvePoolKey(string visualKey)
        {
            if (string.IsNullOrEmpty(visualKey) || _keyedPrefabs == null)
            {
                return DefaultPoolKey;
            }

            for (int i = 0; i < _keyedPrefabs.Length; i++)
            {
                if (_keyedPrefabs[i].prefab != null
                    && string.Equals(_keyedPrefabs[i].visualKey, visualKey, StringComparison.Ordinal))
                {
                    return visualKey;
                }
            }

            return DefaultPoolKey;
        }

        private UITalentNodeView ResolvePrefab(string poolKey)
        {
            if (!string.IsNullOrEmpty(poolKey) && _keyedPrefabs != null)
            {
                for (int i = 0; i < _keyedPrefabs.Length; i++)
                {
                    if (_keyedPrefabs[i].prefab != null
                        && string.Equals(_keyedPrefabs[i].visualKey, poolKey, StringComparison.Ordinal))
                    {
                        return _keyedPrefabs[i].prefab;
                    }
                }
            }

            return _defaultPrefab;
        }

        private void ResolveEdgeRendererIfNeeded()
        {
            if (!IsEdgeRendererAlive() && _edgeRendererBehaviour != null && _edgeRendererBehaviour is ITalentEdgeRenderer renderer)
            {
                _edgeRenderer = renderer;
            }
        }

        private bool IsEdgeRendererAlive()
        {
            return _edgeRenderer != null && !(_edgeRenderer is UnityEngine.Object unityObj && unityObj == null);
        }

        private void ClearEdgeRendererSafely()
        {
            if (IsEdgeRendererAlive())
            {
                _edgeRenderer.Clear();
            }
        }

        private static bool IsPrimaryPointer(PointerEventData eventData)
        {
            return eventData == null || eventData.button == PointerEventData.InputButton.Left;
        }

        private static void DestroyViewObject(UITalentNodeView view)
        {
            if (view == null || view.gameObject == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(view.gameObject);
            }
            else
            {
                DestroyImmediate(view.gameObject);
            }
        }

        private static Vector2 SanitizeVector2(Vector2 value)
        {
            return new Vector2(
                TalentTreeLayoutData.IsFinite(value.x) ? value.x : 0f,
                TalentTreeLayoutData.IsFinite(value.y) ? value.y : 0f);
        }

        private static float SanitizeRadius(float radius)
        {
            return TalentTreeLayoutData.IsFinite(radius) && radius > 0f ? radius : 0f;
        }
    }
}
