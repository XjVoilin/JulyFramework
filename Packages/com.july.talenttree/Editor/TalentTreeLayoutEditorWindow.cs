using System;
using System.Collections.Generic;
using System.IO;
using July.TalentTree.UI;
using UnityEditor;
using UnityEngine;

namespace July.TalentTree.Editor
{
    public sealed class TalentTreeLayoutEditorWindow : EditorWindow
    {
        private sealed class RegisteredSourceEntry
        {
            public readonly string Key;
            public readonly ITalentTopologyEditorSource Source;
            public readonly string DefaultJsonPath;
            public readonly float MinSpacing;

            public RegisteredSourceEntry(string key, ITalentTopologyEditorSource source, string defaultJsonPath, float minSpacing = 110f)
            {
                Key = key;
                Source = source;
                DefaultJsonPath = defaultJsonPath;
                MinSpacing = minSpacing > 0f ? minSpacing : 110f;
            }
        }

        private enum PendingSidebarAction
        {
            None = 0,
            UnplaceSelected = 1,
            PlaceSingle = 2,
            PlaceAllMissing = 3,
            CleanOrphans = 4
        }

        private const string DefaultWindowTitle = "天赋树编辑器";
        private const float SidebarWidth = 260f;
        private const float ToolbarHeight = 26f;
        private const float NodeHalfWidth = 54f;
        private const float NodeHalfHeight = 22f;
        private const float MinEditorZoom = 0.25f;
        private const float MaxEditorZoom = 2.5f;
        private const int MaxUndoDepth = 64;

        private static readonly List<RegisteredSourceEntry> RegisteredSources = new List<RegisteredSourceEntry>();

        private ITalentTopologyEditorSource _source;
        [SerializeField] private string _activeTreeName = string.Empty;
        private string _jsonPath = string.Empty;
        private string _baseTitle = DefaultWindowTitle;
        private TalentTreeLayoutData _layout = new TalentTreeLayoutData();
        private TalentLayoutValidationReport _validationReport;

        private readonly List<TalentEditorNodeInfo> _nodes = new List<TalentEditorNodeInfo>();
        private readonly Dictionary<int, TalentEditorNodeInfo> _nodeById = new Dictionary<int, TalentEditorNodeInfo>();
        private readonly List<int> _expectedNodeIds = new List<int>();
        private readonly HashSet<int> _overlappingNodeIds = new HashSet<int>();
        private readonly List<TalentTreeLayoutData> _undoStack = new List<TalentTreeLayoutData>();

        private Vector2 _panOffset = Vector2.zero;
        private float _zoom = 1f;
        private bool _snapToGrid = true;
        private float _gridStep = 20f;
        private float _minSpacing = 110f;
        private bool _isDirty;

        private bool _hasSelectedNode;
        private int _selectedNodeId;
        private bool _isDraggingNode;
        private bool _pushedUndoForCurrentDrag;
        private Vector2 _dragNodeGrabOffsetWorld;
        private bool _isPanningCanvas;
        private Vector2 _sidebarScroll;
        private GUIStyle _nodeLabelStyle;
        private PendingSidebarAction _pendingSidebarAction;
        private int _pendingSidebarNodeId;

        [MenuItem("JulyGF/TalentTree/天赋树编辑器", false, 100)]
        public static void ShowWindow()
        {
            var window = GetWindow<TalentTreeLayoutEditorWindow>();
            window.minSize = new Vector2(780f, 480f);
            window.EnsureDefaultTreeLoaded();
            window.Show();
            window.Focus();
        }

        public static void RegisterTree(
            string treeName,
            ITalentTopologyEditorSource source,
            string layoutJsonAssetPath,
            float minSpacing = 110f)
        {
            if (string.IsNullOrWhiteSpace(treeName) || source == null)
            {
                return;
            }

            var entry = new RegisteredSourceEntry(treeName, source, layoutJsonAssetPath ?? string.Empty, minSpacing);
            for (int i = 0; i < RegisteredSources.Count; i++)
            {
                if (string.Equals(RegisteredSources[i].Key, treeName, StringComparison.Ordinal))
                {
                    RegisteredSources[i] = entry;
                    return;
                }
            }

            RegisteredSources.Add(entry);
        }

        public static void RegisterSource(string key, ITalentTopologyEditorSource source, string defaultJsonPath)
        {
            RegisterTree(key, source, defaultJsonPath);
        }

        public static TalentTreeLayoutEditorWindow Open(
            ITalentTopologyEditorSource source,
            string jsonAssetPath,
            string windowTitle = DefaultWindowTitle,
            float minSpacing = 110f)
        {
            var window = GetWindow<TalentTreeLayoutEditorWindow>();
            window.minSize = new Vector2(780f, 480f);
            window.LoadContext(source, jsonAssetPath, windowTitle, minSpacing);
            window.Show();
            window.Focus();
            return window;
        }

        public void LoadContext(
            ITalentTopologyEditorSource source,
            string jsonAssetPath,
            string windowTitle = DefaultWindowTitle,
            float minSpacing = 110f)
        {
            LoadContextInternal(source, jsonAssetPath, windowTitle, minSpacing, treeName: null);
        }

        private void OnEnable()
        {
            if (_source == null)
            {
                EnsureDefaultTreeLoaded();
            }
            else
            {
                UpdateWindowTitle();
            }
        }

        private void EnsureDefaultTreeLoaded()
        {
            if (_source == null && RegisteredSources.Count > 0)
            {
                RegisteredSourceEntry target = null;
                if (!string.IsNullOrEmpty(_activeTreeName))
                {
                    for (int i = 0; i < RegisteredSources.Count; i++)
                    {
                        if (string.Equals(RegisteredSources[i].Key, _activeTreeName, StringComparison.Ordinal))
                        {
                            target = RegisteredSources[i];
                            break;
                        }
                    }
                }

                target ??= RegisteredSources[0];
                LoadContextInternal(target.Source, target.DefaultJsonPath, DefaultWindowTitle, target.MinSpacing, target.Key);
            }
            else
            {
                UpdateWindowTitle();
            }
        }

        private void LoadContextInternal(
            ITalentTopologyEditorSource source,
            string jsonAssetPath,
            string windowTitle,
            float minSpacing,
            string treeName)
        {
            _source = source;
            _activeTreeName = !string.IsNullOrWhiteSpace(treeName) ? treeName : FindRegisteredKey(source, jsonAssetPath);
            _jsonPath = jsonAssetPath ?? string.Empty;
            _baseTitle = string.IsNullOrWhiteSpace(windowTitle) ? DefaultWindowTitle : windowTitle;
            _minSpacing = minSpacing > 0f ? minSpacing : 110f;

            _undoStack.Clear();
            _hasSelectedNode = false;
            _selectedNodeId = 0;
            _isDraggingNode = false;
            _isPanningCanvas = false;
            _isDirty = false;

            ReloadTopology();
            LoadLayoutFromDisk();
            Revalidate();
            UpdateWindowTitle();
            FitView();
            Repaint();
        }

        private void TrySwitchToRegisteredEntry(RegisteredSourceEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            if (_source != null && string.Equals(_activeTreeName, entry.Key, StringComparison.Ordinal))
            {
                return;
            }

            if (_isDirty)
            {
                string currentName = !string.IsNullOrEmpty(_activeTreeName) ? _activeTreeName : _jsonPath;
                int choice = EditorUtility.DisplayDialogComplex(
                    "Unsaved Changes",
                    $"Layout for '{currentName}' has unsaved changes. Save before switching to '{entry.Key}'?",
                    "Save & Switch",
                    "Cancel",
                    "Discard & Switch");

                if (choice == 1)
                {
                    return;
                }

                if (choice == 0)
                {
                    SaveLayoutToDisk();
                    if (_isDirty)
                    {
                        return;
                    }
                }
            }

            LoadContextInternal(entry.Source, entry.DefaultJsonPath, DefaultWindowTitle, entry.MinSpacing, entry.Key);
        }

        private static string FindRegisteredKey(ITalentTopologyEditorSource source, string jsonPath)
        {
            for (int i = 0; i < RegisteredSources.Count; i++)
            {
                var entry = RegisteredSources[i];
                if (ReferenceEquals(entry.Source, source)
                    || (!string.IsNullOrWhiteSpace(jsonPath)
                        && string.Equals(entry.DefaultJsonPath, jsonPath, StringComparison.Ordinal)))
                {
                    return entry.Key;
                }
            }

            return string.Empty;
        }

        private void OnGUI()
        {
            if (_source == null && RegisteredSources.Count > 0)
            {
                EnsureDefaultTreeLoaded();
            }

            HandleKeyboardShortcuts(Event.current);
            DrawToolbar();

            Rect contentArea = new Rect(0f, ToolbarHeight, position.width, Mathf.Max(1f, position.height - ToolbarHeight));
            float canvasWidth = Mathf.Max(200f, contentArea.width - SidebarWidth);
            Rect canvasRect = new Rect(contentArea.x, contentArea.y, canvasWidth, contentArea.height);
            Rect sidebarRect = new Rect(canvasRect.xMax, contentArea.y, SidebarWidth, contentArea.height);

            DrawCanvas(canvasRect);
            DrawSidebar(sidebarRect);
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar, GUILayout.Height(ToolbarHeight));

            if (RegisteredSources.Count == 1)
            {
                var only = RegisteredSources[0];
                string displayName = string.IsNullOrEmpty(_activeTreeName) ? only.Key : _activeTreeName;
                GUILayout.Label(displayName, EditorStyles.toolbarButton, GUILayout.MinWidth(96f));
            }
            else if (RegisteredSources.Count > 1)
            {
                string currentLabel = string.IsNullOrEmpty(_activeTreeName) ? "Select Tree" : _activeTreeName;
                if (GUILayout.Button(currentLabel, EditorStyles.toolbarDropDown, GUILayout.MinWidth(110f)))
                {
                    var menu = new GenericMenu();
                    for (int i = 0; i < RegisteredSources.Count; i++)
                    {
                        var entry = RegisteredSources[i];
                        bool isCurrent = string.Equals(_activeTreeName, entry.Key, StringComparison.Ordinal);
                        menu.AddItem(new GUIContent(entry.Key), isCurrent, () => TrySwitchToRegisteredEntry(entry));
                    }

                    menu.ShowAsContext();
                }
            }

            _snapToGrid = GUILayout.Toggle(_snapToGrid, "Snap", EditorStyles.toolbarButton, GUILayout.Width(48f));
            GUILayout.Label("Grid", GUILayout.Width(30f));
            float newGrid = EditorGUILayout.FloatField(_gridStep, GUILayout.Width(42f));
            if (newGrid >= 1f && newGrid <= 500f)
            {
                _gridStep = newGrid;
            }

            GUILayout.Space(6f);
            GUILayout.Label("MinDist", GUILayout.Width(48f));
            float newSpacing = EditorGUILayout.FloatField(_minSpacing, GUILayout.Width(46f));
            if (newSpacing >= 0f && !Mathf.Approximately(newSpacing, _minSpacing))
            {
                _minSpacing = newSpacing;
                Revalidate();
            }

            GUILayout.Space(6f);
            if (GUILayout.Button("Fit", EditorStyles.toolbarButton, GUILayout.Width(40f)))
            {
                FitView();
            }

            if (GUILayout.Button("Reload", EditorStyles.toolbarButton, GUILayout.Width(52f)))
            {
                ReloadTopology();
                LoadLayoutFromDisk();
                _undoStack.Clear();
                _isDirty = false;
                Revalidate();
                UpdateWindowTitle();
            }

            GUI.enabled = _undoStack.Count > 0;
            if (GUILayout.Button($"Undo ({_undoStack.Count})", EditorStyles.toolbarButton, GUILayout.Width(72f)))
            {
                PerformUndo();
            }

            GUI.enabled = true;

            GUILayout.FlexibleSpace();

            if (_validationReport != null)
            {
                string status = _validationReport.IsValid
                    ? "OK"
                    : $"Overlap:{_validationReport.Overlaps.Count} Missing:{_validationReport.MissingNodeIds.Count} Orphan:{_validationReport.OrphanNodeIds.Count}";
                Color prevColor = GUI.contentColor;
                GUI.contentColor = _validationReport.IsValid ? new Color(0.55f, 0.95f, 0.65f) : new Color(1f, 0.62f, 0.48f);
                GUILayout.Label(status, EditorStyles.miniLabel);
                GUI.contentColor = prevColor;
            }

            GUILayout.Space(8f);
            GUI.enabled = !string.IsNullOrWhiteSpace(_jsonPath);
            if (GUILayout.Button(_isDirty ? "Save *" : "Save", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            {
                SaveLayoutToDisk();
            }

            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawCanvas(Rect canvasRect)
        {
            EditorGUI.DrawRect(canvasRect, new Color(0.11f, 0.13f, 0.17f, 1f));

            GUI.BeginClip(canvasRect);
            Rect localCanvas = new Rect(0f, 0f, canvasRect.width, canvasRect.height);

            DrawGrid(localCanvas);
            DrawEdges(localCanvas);
            DrawOverlapWarnings(localCanvas);
            DrawNodes(localCanvas);
            HandleCanvasInput(localCanvas, Event.current);

            GUI.EndClip();
        }

        private void DrawGrid(Rect localCanvas)
        {
            float minorStep = Mathf.Max(10f, _gridStep) * _zoom;
            if (minorStep >= 8f)
            {
                DrawGridLines(localCanvas, minorStep, new Color(1f, 1f, 1f, 0.05f));
            }

            float majorStep = Mathf.Max(10f, _gridStep) * 5f * _zoom;
            if (majorStep >= 16f)
            {
                DrawGridLines(localCanvas, majorStep, new Color(1f, 1f, 1f, 0.11f));
            }

            Vector2 originScreen = WorldToScreen(Vector2.zero, localCanvas);
            Handles.BeginGUI();
            Handles.color = new Color(0.35f, 0.65f, 1f, 0.25f);
            Handles.DrawLine(new Vector3(0f, originScreen.y), new Vector3(localCanvas.width, originScreen.y));
            Handles.DrawLine(new Vector3(originScreen.x, 0f), new Vector3(originScreen.x, localCanvas.height));
            Handles.EndGUI();
        }

        private void DrawGridLines(Rect localCanvas, float spacingPx, Color lineColor)
        {
            Vector2 originScreen = WorldToScreen(Vector2.zero, localCanvas);
            float startX = originScreen.x % spacingPx;
            if (startX < 0f) startX += spacingPx;

            float startY = originScreen.y % spacingPx;
            if (startY < 0f) startY += spacingPx;

            Handles.BeginGUI();
            Handles.color = lineColor;
            for (float x = startX; x < localCanvas.width; x += spacingPx)
            {
                Handles.DrawLine(new Vector3(x, 0f), new Vector3(x, localCanvas.height));
            }

            for (float y = startY; y < localCanvas.height; y += spacingPx)
            {
                Handles.DrawLine(new Vector3(0f, y), new Vector3(localCanvas.width, y));
            }

            Handles.EndGUI();
        }

        private void DrawEdges(Rect localCanvas)
        {
            Handles.BeginGUI();
            Handles.color = new Color(0.55f, 0.78f, 0.96f, 0.7f);

            for (int i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                if (!_layout.TryGetPosition(node.Id, out var toWorld))
                {
                    continue;
                }

                Vector2 toScreen = WorldToScreen(toWorld, localCanvas);
                var prereqs = node.PreNodeIds;
                if (prereqs == null)
                {
                    continue;
                }

                for (int j = 0; j < prereqs.Length; j++)
                {
                    if (!_layout.TryGetPosition(prereqs[j], out var fromWorld))
                    {
                        continue;
                    }

                    Vector2 fromScreen = WorldToScreen(fromWorld, localCanvas);
                    Handles.DrawAAPolyLine(2.2f, fromScreen, toScreen);

                    Vector2 dir = (toScreen - fromScreen);
                    float len = dir.magnitude;
                    if (len > 12f)
                    {
                        dir /= len;
                        Vector2 mid = (fromScreen + toScreen) * 0.5f;
                        Vector2 perp = new Vector2(-dir.y, dir.x);
                        Vector2 arrowBack = mid - dir * 7f;
                        Handles.DrawAAPolyLine(2f, arrowBack + perp * 4f, mid, arrowBack - perp * 4f);
                    }
                }
            }

            Handles.EndGUI();
        }

        private void DrawOverlapWarnings(Rect localCanvas)
        {
            if (_validationReport == null || _validationReport.Overlaps.Count == 0)
            {
                return;
            }

            Handles.BeginGUI();
            Handles.color = new Color(1f, 0.22f, 0.22f, 0.95f);

            var overlaps = _validationReport.Overlaps;
            for (int i = 0; i < overlaps.Count; i++)
            {
                var overlap = overlaps[i];
                if (_layout.TryGetPosition(overlap.NodeIdA, out var posA)
                    && _layout.TryGetPosition(overlap.NodeIdB, out var posB))
                {
                    Vector2 screenA = WorldToScreen(posA, localCanvas);
                    Vector2 screenB = WorldToScreen(posB, localCanvas);
                    Handles.DrawAAPolyLine(4f, screenA, screenB);
                }
            }

            Handles.EndGUI();
        }

        private void DrawNodes(Rect localCanvas)
        {
            if (_nodeLabelStyle == null)
            {
                _nodeLabelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Clip,
                    normal = { textColor = Color.white }
                };
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                if (!_layout.TryGetPosition(node.Id, out var worldPos))
                {
                    continue;
                }

                Rect nodeRect = GetNodeScreenRect(worldPos, localCanvas);
                bool isSelected = _hasSelectedNode && _selectedNodeId == node.Id;
                bool isOverlapping = _overlappingNodeIds.Contains(node.Id);

                Color borderColor = isOverlapping
                    ? new Color(1f, 0.25f, 0.25f, 1f)
                    : (isSelected ? new Color(0.35f, 0.90f, 1f, 1f) : new Color(0.38f, 0.45f, 0.56f, 1f));
                Color fillColor = isSelected
                    ? new Color(0.18f, 0.30f, 0.42f, 0.95f)
                    : new Color(0.16f, 0.20f, 0.27f, 0.92f);

                EditorGUI.DrawRect(new Rect(nodeRect.x - 2f, nodeRect.y - 2f, nodeRect.width + 4f, nodeRect.height + 4f), borderColor);
                EditorGUI.DrawRect(nodeRect, fillColor);

                string text = string.IsNullOrEmpty(node.Label)
                    ? $"#{node.Id}"
                    : $"#{node.Id} {node.Label}";
                GUI.Label(nodeRect, text, _nodeLabelStyle);
            }
        }

        private void HandleCanvasInput(Rect localCanvas, Event evt)
        {
            if (evt == null)
            {
                return;
            }

            bool mouseInCanvas = localCanvas.Contains(evt.mousePosition);

            switch (evt.type)
            {
                case EventType.ScrollWheel:
                    if (mouseInCanvas)
                    {
                        float oldZoom = _zoom;
                        float factor = evt.delta.y < 0f ? 1.1f : (1f / 1.1f);
                        float newZoom = Mathf.Clamp(oldZoom * factor, MinEditorZoom, MaxEditorZoom);
                        if (!Mathf.Approximately(newZoom, oldZoom))
                        {
                            Vector2 worldBefore = ScreenToWorld(evt.mousePosition, localCanvas);
                            _zoom = newZoom;
                            Vector2 worldAfter = ScreenToWorld(evt.mousePosition, localCanvas);
                            _panOffset += (worldAfter - worldBefore);
                        }

                        evt.Use();
                        Repaint();
                    }
                    break;

                case EventType.MouseDown:
                    if (!mouseInCanvas)
                    {
                        break;
                    }

                    if (evt.button == 2 || (evt.button == 0 && evt.alt))
                    {
                        _isPanningCanvas = true;
                        evt.Use();
                        break;
                    }

                    if (evt.button == 0)
                    {
                        if (TryHitNode(evt.mousePosition, localCanvas, out int hitNodeId))
                        {
                            _hasSelectedNode = true;
                            _selectedNodeId = hitNodeId;
                            _isDraggingNode = true;
                            _pushedUndoForCurrentDrag = false;

                            _layout.TryGetPosition(hitNodeId, out var nodeWorld);
                            Vector2 mouseWorld = ScreenToWorld(evt.mousePosition, localCanvas);
                            _dragNodeGrabOffsetWorld = nodeWorld - mouseWorld;

                            GUI.FocusControl(null);
                            evt.Use();
                            Repaint();
                        }
                        else
                        {
                            _hasSelectedNode = false;
                            _selectedNodeId = 0;
                            GUI.FocusControl(null);
                            evt.Use();
                            Repaint();
                        }
                    }
                    break;

                case EventType.MouseDrag:
                    if (_isPanningCanvas)
                    {
                        _panOffset.x += evt.delta.x / _zoom;
                        _panOffset.y -= evt.delta.y / _zoom;
                        evt.Use();
                        Repaint();
                    }
                    else if (_isDraggingNode && _hasSelectedNode)
                    {
                        if (!_pushedUndoForCurrentDrag)
                        {
                            PushUndoSnapshot();
                            _pushedUndoForCurrentDrag = true;
                        }

                        Vector2 mouseWorld = ScreenToWorld(evt.mousePosition, localCanvas);
                        Vector2 targetWorld = mouseWorld + _dragNodeGrabOffsetWorld;
                        if (_snapToGrid && _gridStep >= 1f)
                        {
                            targetWorld.x = Mathf.Round(targetWorld.x / _gridStep) * _gridStep;
                            targetWorld.y = Mathf.Round(targetWorld.y / _gridStep) * _gridStep;
                        }

                        _layout.SetPosition(_selectedNodeId, targetWorld);
                        MarkDirtyAndValidate();
                        evt.Use();
                        Repaint();
                    }
                    break;

                case EventType.MouseUp:
                    if (_isPanningCanvas || _isDraggingNode)
                    {
                        _isPanningCanvas = false;
                        _isDraggingNode = false;
                        _pushedUndoForCurrentDrag = false;
                        evt.Use();
                        Repaint();
                    }
                    break;
            }
        }

        private void DrawSidebar(Rect sidebarRect)
        {
            _pendingSidebarAction = PendingSidebarAction.None;
            _pendingSidebarNodeId = 0;

            EditorGUI.DrawRect(sidebarRect, new Color(0.16f, 0.17f, 0.20f, 1f));
            EditorGUI.DrawRect(new Rect(sidebarRect.x, sidebarRect.y, 1f, sidebarRect.height), new Color(0.08f, 0.09f, 0.11f, 1f));

            GUILayout.BeginArea(new Rect(sidebarRect.x + 8f, sidebarRect.y + 8f, sidebarRect.width - 16f, sidebarRect.height - 16f));
            _sidebarScroll = EditorGUILayout.BeginScrollView(_sidebarScroll);

            EditorGUILayout.LabelField("Layout File", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(string.IsNullOrEmpty(_jsonPath) ? "(None)" : _jsonPath, EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(8f);
            DrawSelectedNodeInspector();

            EditorGUILayout.Space(10f);
            DrawUnplacedNodesSection();

            if (_validationReport != null && _validationReport.OrphanNodeIds.Count > 0)
            {
                EditorGUILayout.Space(10f);
                EditorGUILayout.LabelField($"Orphan JSON Nodes ({_validationReport.OrphanNodeIds.Count})", EditorStyles.boldLabel);
                if (GUILayout.Button("Clean Orphan Entries"))
                {
                    _pendingSidebarAction = PendingSidebarAction.CleanOrphans;
                }
            }

            if (_validationReport != null && _validationReport.Overlaps.Count > 0)
            {
                EditorGUILayout.Space(10f);
                EditorGUILayout.LabelField($"Overlaps < {_minSpacing:0}px ({_validationReport.Overlaps.Count})", EditorStyles.boldLabel);
                var overlaps = _validationReport.Overlaps;
                for (int i = 0; i < overlaps.Count; i++)
                {
                    var ov = overlaps[i];
                    EditorGUILayout.LabelField($"#{ov.NodeIdA} <-> #{ov.NodeIdB} ({ov.Distance:0.0}px)", EditorStyles.miniLabel);
                }
            }

            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();

            ExecutePendingSidebarAction();
        }

        private void ExecutePendingSidebarAction()
        {
            switch (_pendingSidebarAction)
            {
                case PendingSidebarAction.UnplaceSelected:
                    if (_hasSelectedNode)
                    {
                        PushUndoSnapshot();
                        _layout.RemovePosition(_selectedNodeId);
                        _hasSelectedNode = false;
                        _selectedNodeId = 0;
                        MarkDirtyAndValidate();
                        Repaint();
                    }
                    break;

                case PendingSidebarAction.PlaceSingle:
                    PushUndoSnapshot();
                    PlaceNodeWithDefaultOffset(_pendingSidebarNodeId, 0);
                    _hasSelectedNode = true;
                    _selectedNodeId = _pendingSidebarNodeId;
                    MarkDirtyAndValidate();
                    Repaint();
                    break;

                case PendingSidebarAction.PlaceAllMissing:
                    if (_validationReport != null && _validationReport.MissingNodeIds.Count > 0)
                    {
                        PushUndoSnapshot();
                        var missingSnapshot = new List<int>(_validationReport.MissingNodeIds);
                        for (int i = 0; i < missingSnapshot.Count; i++)
                        {
                            PlaceNodeWithDefaultOffset(missingSnapshot[i], i);
                        }

                        MarkDirtyAndValidate();
                        Repaint();
                    }
                    break;

                case PendingSidebarAction.CleanOrphans:
                    if (_validationReport != null && _validationReport.OrphanNodeIds.Count > 0)
                    {
                        PushUndoSnapshot();
                        var orphans = new List<int>(_validationReport.OrphanNodeIds);
                        for (int i = 0; i < orphans.Count; i++)
                        {
                            _layout.RemovePosition(orphans[i]);
                        }

                        MarkDirtyAndValidate();
                        Repaint();
                    }
                    break;
            }

            _pendingSidebarAction = PendingSidebarAction.None;
            _pendingSidebarNodeId = 0;
        }

        private void DrawSelectedNodeInspector()
        {
            EditorGUILayout.LabelField("Selected Node", EditorStyles.boldLabel);
            if (!_hasSelectedNode || !_nodeById.TryGetValue(_selectedNodeId, out var info))
            {
                EditorGUILayout.LabelField("Click a node on the canvas to edit.", EditorStyles.miniLabel);
                return;
            }

            EditorGUILayout.LabelField($"ID: {info.Id}  Label: {info.Label}", EditorStyles.miniLabel);
            if (_layout.TryGetPosition(_selectedNodeId, out var pos))
            {
                EditorGUI.BeginChangeCheck();
                Vector2 edited = EditorGUILayout.Vector2Field("Position", pos);
                if (EditorGUI.EndChangeCheck())
                {
                    PushUndoSnapshot();
                    _layout.SetPosition(_selectedNodeId, edited);
                    MarkDirtyAndValidate();
                }

                if (GUILayout.Button("Unplace Node"))
                {
                    _pendingSidebarAction = PendingSidebarAction.UnplaceSelected;
                }
            }
        }

        private void DrawUnplacedNodesSection()
        {
            if (_source == null)
            {
                EditorGUILayout.LabelField("Unplaced Nodes", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("No topology source registered. Register via TalentTreeLayoutEditorWindow.RegisterTree(...).", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            int missingCount = _validationReport != null ? _validationReport.MissingNodeIds.Count : 0;
            EditorGUILayout.LabelField($"Unplaced Nodes ({missingCount})", EditorStyles.boldLabel);

            if (missingCount == 0)
            {
                EditorGUILayout.LabelField("All topology nodes are placed.", EditorStyles.miniLabel);
                return;
            }

            if (GUILayout.Button("Place All Missing"))
            {
                _pendingSidebarAction = PendingSidebarAction.PlaceAllMissing;
            }

            EditorGUILayout.Space(4f);
            var missing = _validationReport.MissingNodeIds;
            for (int i = 0; i < missing.Count; i++)
            {
                int nodeId = missing[i];
                string label = _nodeById.TryGetValue(nodeId, out var info) && !string.IsNullOrEmpty(info.Label)
                    ? $"#{nodeId} {info.Label}"
                    : $"#{nodeId}";

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
                if (GUILayout.Button("Place", GUILayout.Width(52f)))
                {
                    _pendingSidebarAction = PendingSidebarAction.PlaceSingle;
                    _pendingSidebarNodeId = nodeId;
                }

                EditorGUILayout.EndHorizontal();
            }
        }

        private void PlaceNodeWithDefaultOffset(int nodeId, int staggerIndex)
        {
            Vector2 targetPos = -_panOffset + new Vector2(staggerIndex * 40f, 0f);
            if (_nodeById.TryGetValue(nodeId, out var info)
                && info.PreNodeIds != null
                && info.PreNodeIds.Length > 0)
            {
                if (_layout.TryGetPosition(info.PreNodeIds[0], out var parentPos))
                {
                    targetPos = parentPos + new Vector2(staggerIndex * _minSpacing * 0.5f, _minSpacing + 20f);
                }
            }

            if (_snapToGrid && _gridStep >= 1f)
            {
                targetPos.x = Mathf.Round(targetPos.x / _gridStep) * _gridStep;
                targetPos.y = Mathf.Round(targetPos.y / _gridStep) * _gridStep;
            }

            _layout.SetPosition(nodeId, targetPos);
        }

        private void HandleKeyboardShortcuts(Event evt)
        {
            if (evt == null || evt.type != EventType.KeyDown)
            {
                return;
            }

            bool modifier = evt.control || evt.command;
            if (!modifier)
            {
                return;
            }

            if (!EditorGUIUtility.editingTextField && evt.keyCode == KeyCode.Z && _undoStack.Count > 0)
            {
                PerformUndo();
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.S && !string.IsNullOrWhiteSpace(_jsonPath))
            {
                SaveLayoutToDisk();
                evt.Use();
            }
        }

        private void PushUndoSnapshot()
        {
            _undoStack.Add(_layout.Clone());
            if (_undoStack.Count > MaxUndoDepth)
            {
                _undoStack.RemoveAt(0);
            }
        }

        private void PerformUndo()
        {
            if (_undoStack.Count == 0)
            {
                return;
            }

            int last = _undoStack.Count - 1;
            _layout = _undoStack[last];
            _undoStack.RemoveAt(last);
            MarkDirtyAndValidate();
            Repaint();
        }

        private void ReloadTopology()
        {
            _nodes.Clear();
            _nodeById.Clear();
            _expectedNodeIds.Clear();

            if (_source == null)
            {
                return;
            }

            var list = _source.GetNodes();
            if (list == null)
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var info = list[i];
                _nodes.Add(info);
                if (!_nodeById.ContainsKey(info.Id))
                {
                    _nodeById.Add(info.Id, info);
                    _expectedNodeIds.Add(info.Id);
                }
            }
        }

        private void LoadLayoutFromDisk()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(_jsonPath) && File.Exists(_jsonPath))
                {
                    string json = File.ReadAllText(_jsonPath);
                    _layout = TalentTreeLayoutData.FromJson(json);
                }
                else
                {
                    _layout = new TalentTreeLayoutData();
                }
            }
            catch (Exception ex)
            {
                _layout = new TalentTreeLayoutData();
                Debug.LogError($"[TalentTreeLayoutEditor] Failed to load layout '{_jsonPath}': {ex.Message}");
                ShowNotification(new GUIContent("Load layout failed. See Console."));
            }
        }

        private void SaveLayoutToDisk()
        {
            if (string.IsNullOrWhiteSpace(_jsonPath))
            {
                return;
            }

            try
            {
                string dir = Path.GetDirectoryName(_jsonPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(_jsonPath, _layout.ToJson(prettyPrint: true));
                AssetDatabase.Refresh();
                _isDirty = false;
                UpdateWindowTitle();
                Repaint();
            }
            catch (Exception ex)
            {
                _isDirty = true;
                UpdateWindowTitle();
                Debug.LogError($"[TalentTreeLayoutEditor] Failed to save layout '{_jsonPath}': {ex.Message}");
                ShowNotification(new GUIContent("Save layout failed. See Console."));
                Repaint();
            }
        }

        private void MarkDirtyAndValidate()
        {
            _isDirty = true;
            Revalidate();
            UpdateWindowTitle();
        }

        private void Revalidate()
        {
            _validationReport = TalentTreeLayoutValidator.Validate(_expectedNodeIds, _layout, _minSpacing);
            _overlappingNodeIds.Clear();
            var overlaps = _validationReport.Overlaps;
            for (int i = 0; i < overlaps.Count; i++)
            {
                _overlappingNodeIds.Add(overlaps[i].NodeIdA);
                _overlappingNodeIds.Add(overlaps[i].NodeIdB);
            }
        }

        private void UpdateWindowTitle()
        {
            titleContent = new GUIContent(_isDirty ? _baseTitle + " *" : _baseTitle);
        }

        private void FitView()
        {
            if (_layout == null || _layout.nodes == null || _layout.nodes.Count == 0)
            {
                _panOffset = Vector2.zero;
                _zoom = 1f;
                return;
            }

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            int validCount = 0;

            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_layout.TryGetPosition(_nodes[i].Id, out var pos))
                {
                    if (pos.x < minX) minX = pos.x;
                    if (pos.x > maxX) maxX = pos.x;
                    if (pos.y < minY) minY = pos.y;
                    if (pos.y > maxY) maxY = pos.y;
                    validCount++;
                }
            }

            if (validCount == 0)
            {
                _panOffset = Vector2.zero;
                _zoom = 1f;
                return;
            }

            Vector2 center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            _panOffset = -center;

            float availW = Mathf.Max(200f, position.width - SidebarWidth - 120f);
            float availH = Mathf.Max(200f, position.height - ToolbarHeight - 120f);
            float spanW = Mathf.Max(100f, (maxX - minX) + NodeHalfWidth * 4f);
            float spanH = Mathf.Max(100f, (maxY - minY) + NodeHalfHeight * 4f);

            _zoom = Mathf.Clamp(Mathf.Min(availW / spanW, availH / spanH), MinEditorZoom, 1.25f);
            Repaint();
        }

        private bool TryHitNode(Vector2 mousePos, Rect localCanvas, out int nodeId)
        {
            for (int i = _nodes.Count - 1; i >= 0; i--)
            {
                int id = _nodes[i].Id;
                if (_layout.TryGetPosition(id, out var worldPos))
                {
                    if (GetNodeScreenRect(worldPos, localCanvas).Contains(mousePos))
                    {
                        nodeId = id;
                        return true;
                    }
                }
            }

            nodeId = 0;
            return false;
        }

        private Rect GetNodeScreenRect(Vector2 worldPos, Rect localCanvas)
        {
            Vector2 center = WorldToScreen(worldPos, localCanvas);
            float hw = NodeHalfWidth * Mathf.Clamp(_zoom, 0.55f, 1.4f);
            float hh = NodeHalfHeight * Mathf.Clamp(_zoom, 0.55f, 1.4f);
            return new Rect(center.x - hw, center.y - hh, hw * 2f, hh * 2f);
        }

        private Vector2 WorldToScreen(Vector2 worldPos, Rect localCanvas)
        {
            return new Vector2(
                localCanvas.width * 0.5f + (_panOffset.x + worldPos.x) * _zoom,
                localCanvas.height * 0.5f - (_panOffset.y + worldPos.y) * _zoom);
        }

        private Vector2 ScreenToWorld(Vector2 screenPos, Rect localCanvas)
        {
            return new Vector2(
                (screenPos.x - localCanvas.width * 0.5f) / _zoom - _panOffset.x,
                -(screenPos.y - localCanvas.height * 0.5f) / _zoom - _panOffset.y);
        }
    }
}
