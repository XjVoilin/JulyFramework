using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace July.TalentTree.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class UIBatchEdgeRenderer : MaskableGraphic, ITalentEdgeRenderer
    {
        [SerializeField] private TalentEdgeCurveType _curveType = TalentEdgeCurveType.Straight;
        [SerializeField] private float _bezierCurvature = 0.16f;
        [SerializeField] private int _bezierSegments = 10;

        [SerializeField] private float _defaultWidth = 3f;
        [SerializeField] private float _activeWidth = 4.5f;
        [SerializeField] private float _highlightWidthMultiplier = 1.45f;
        [SerializeField] private float _dimmedAlphaMultiplier = 0.25f;

        [SerializeField] private Color _silhouetteColor = new Color(0.55f, 0.62f, 0.72f, 0.28f);
        [SerializeField] private Color _lockedColor = new Color(0.48f, 0.54f, 0.64f, 0.42f);
        [SerializeField] private Color _unlockableColor = new Color(0.76f, 0.90f, 1.00f, 0.78f);
        [SerializeField] private Color _activeColor = new Color(0.35f, 0.92f, 1.00f, 1.00f);
        [SerializeField] private Color _excludedColor = new Color(0.55f, 0.30f, 0.32f, 0.32f);
        [SerializeField] private Color _highlightTint = new Color(1.00f, 0.96f, 0.80f, 1.00f);

        private readonly List<TalentEdgeRenderData> _edges = new List<TalentEdgeRenderData>();
        private Vector2[] _samplePoints = Array.Empty<Vector2>();
        private Vector2[] _sampleNormals = Array.Empty<Vector2>();
        private float[] _sampleLengths = Array.Empty<float>();

        public int EdgeCount => _edges.Count;

        public TalentEdgeCurveType CurveType
        {
            get => _curveType;
            set
            {
                if (_curveType != value)
                {
                    _curveType = value;
                    SetVerticesDirty();
                }
            }
        }

        public float BezierCurvature
        {
            get => _bezierCurvature;
            set
            {
                float sanitized = TalentTreeLayoutData.IsFinite(value) ? value : 0f;
                if (!Mathf.Approximately(_bezierCurvature, sanitized))
                {
                    _bezierCurvature = sanitized;
                    SetVerticesDirty();
                }
            }
        }

        public int BezierSegments
        {
            get => _bezierSegments;
            set
            {
                int clamped = Mathf.Clamp(value, 2, 32);
                if (_bezierSegments != clamped)
                {
                    _bezierSegments = clamped;
                    SetVerticesDirty();
                }
            }
        }

        public float DefaultWidth
        {
            get => _defaultWidth;
            set
            {
                float sanitized = TalentTreeLayoutData.IsFinite(value) && value > 0.1f ? value : 1f;
                if (!Mathf.Approximately(_defaultWidth, sanitized))
                {
                    _defaultWidth = sanitized;
                    SetVerticesDirty();
                }
            }
        }

        public float ActiveWidth
        {
            get => _activeWidth;
            set
            {
                float sanitized = TalentTreeLayoutData.IsFinite(value) && value > 0.1f ? value : 1f;
                if (!Mathf.Approximately(_activeWidth, sanitized))
                {
                    _activeWidth = sanitized;
                    SetVerticesDirty();
                }
            }
        }

        public float HighlightWidthMultiplier
        {
            get => _highlightWidthMultiplier;
            set
            {
                float sanitized = TalentTreeLayoutData.IsFinite(value) && value > 0.1f ? value : 1f;
                if (!Mathf.Approximately(_highlightWidthMultiplier, sanitized))
                {
                    _highlightWidthMultiplier = sanitized;
                    SetVerticesDirty();
                }
            }
        }

        public float DimmedAlphaMultiplier
        {
            get => _dimmedAlphaMultiplier;
            set
            {
                float sanitized = TalentTreeLayoutData.IsFinite(value) ? Mathf.Clamp01(value) : 0.25f;
                if (!Mathf.Approximately(_dimmedAlphaMultiplier, sanitized))
                {
                    _dimmedAlphaMultiplier = sanitized;
                    SetVerticesDirty();
                }
            }
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

#if UNITY_EDITOR
        protected override void Reset()
        {
            base.Reset();
            raycastTarget = false;
        }
#endif

        public void SetStateColors(
            Color silhouette,
            Color locked,
            Color unlockable,
            Color active,
            Color excluded,
            Color highlightTint)
        {
            _silhouetteColor = silhouette;
            _lockedColor = locked;
            _unlockableColor = unlockable;
            _activeColor = active;
            _excludedColor = excluded;
            _highlightTint = highlightTint;
            SetVerticesDirty();
        }

        public void SetEdges(IReadOnlyList<TalentEdgeRenderData> edges)
        {
            _edges.Clear();
            if (edges != null)
            {
                int count = edges.Count;
                if (_edges.Capacity < count)
                {
                    _edges.Capacity = count;
                }

                for (int i = 0; i < count; i++)
                {
                    _edges.Add(edges[i]);
                }
            }

            SetVerticesDirty();
        }

        public void Clear()
        {
            if (_edges.Count > 0)
            {
                _edges.Clear();
                SetVerticesDirty();
            }
        }

        public static bool TryTrimEndpoints(
            Vector2 fromCenter,
            Vector2 toCenter,
            float fromRadius,
            float toRadius,
            float edgeGap,
            out Vector2 startPos,
            out Vector2 endPos)
        {
            if (!TalentTreeLayoutData.IsFinite(fromCenter.x)
                || !TalentTreeLayoutData.IsFinite(fromCenter.y)
                || !TalentTreeLayoutData.IsFinite(toCenter.x)
                || !TalentTreeLayoutData.IsFinite(toCenter.y))
            {
                startPos = Vector2.zero;
                endPos = Vector2.zero;
                return false;
            }

            float safeFromR = TalentTreeLayoutData.IsFinite(fromRadius) && fromRadius > 0f ? fromRadius : 0f;
            float safeToR = TalentTreeLayoutData.IsFinite(toRadius) && toRadius > 0f ? toRadius : 0f;
            float safeGap = TalentTreeLayoutData.IsFinite(edgeGap) && edgeGap > 0f ? edgeGap : 0f;

            Vector2 delta = toCenter - fromCenter;
            float dist = delta.magnitude;
            float trimStart = safeFromR + safeGap;
            float trimEnd = safeToR + safeGap;

            if (dist <= trimStart + trimEnd + 0.01f)
            {
                startPos = fromCenter;
                endPos = toCenter;
                return false;
            }

            Vector2 dir = delta / dist;
            startPos = fromCenter + dir * trimStart;
            endPos = toCenter - dir * trimEnd;
            return true;
        }

        internal void PopulateMeshForTest(VertexHelper vh)
        {
            OnPopulateMesh(vh);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            int count = _edges.Count;
            if (count == 0)
            {
                return;
            }

            bool useBezier = _curveType == TalentEdgeCurveType.QuadraticBezier;
            int segments = Mathf.Clamp(_bezierSegments, 2, 32);

            for (int i = 0; i < count; i++)
            {
                var edge = _edges[i];
                if (edge.State == TalentEdgeState.Hidden)
                {
                    continue;
                }

                if (!TalentTreeLayoutData.IsFinite(edge.StartPos.x)
                    || !TalentTreeLayoutData.IsFinite(edge.StartPos.y)
                    || !TalentTreeLayoutData.IsFinite(edge.EndPos.x)
                    || !TalentTreeLayoutData.IsFinite(edge.EndPos.y))
                {
                    continue;
                }

                Vector2 delta = edge.EndPos - edge.StartPos;
                float length = delta.magnitude;
                if (length < 0.01f)
                {
                    continue;
                }

                Color edgeColor = ResolveColor(edge.State, edge.Highlight) * color;
                if (edgeColor.a <= 0.001f)
                {
                    continue;
                }

                float halfWidth = ResolveWidth(edge.State, edge.Highlight) * 0.5f;
                Color32 c32 = edgeColor;

                if (useBezier)
                {
                    EmitQuadraticBezierEdge(vh, edge.StartPos, edge.EndPos, delta, length, halfWidth, c32, segments);
                }
                else
                {
                    // Straight (and Orthogonal / Arc fallback in v1).
                    EmitStraightEdge(vh, edge.StartPos, edge.EndPos, delta, length, halfWidth, c32);
                }
            }
        }

        private Color ResolveColor(TalentEdgeState state, TalentEdgeHighlight highlight)
        {
            Color c;
            switch (state)
            {
                case TalentEdgeState.Silhouette:
                    c = _silhouetteColor;
                    break;
                case TalentEdgeState.Locked:
                    c = _lockedColor;
                    break;
                case TalentEdgeState.Unlockable:
                    c = _unlockableColor;
                    break;
                case TalentEdgeState.Active:
                    c = _activeColor;
                    break;
                case TalentEdgeState.Excluded:
                    c = _excludedColor;
                    break;
                default:
                    return Color.clear;
            }

            if (highlight == TalentEdgeHighlight.Highlighted)
            {
                c = Color.Lerp(c, _highlightTint, 0.35f);
                c.a = Mathf.Clamp01(Mathf.Max(c.a, 0.92f));
            }
            else if (highlight == TalentEdgeHighlight.Dimmed)
            {
                c.a *= _dimmedAlphaMultiplier;
            }

            return c;
        }

        private float ResolveWidth(TalentEdgeState state, TalentEdgeHighlight highlight)
        {
            float baseWidth = state == TalentEdgeState.Active ? _activeWidth : _defaultWidth;
            if (highlight == TalentEdgeHighlight.Highlighted)
            {
                baseWidth *= _highlightWidthMultiplier;
            }

            return Mathf.Max(0.5f, baseWidth);
        }

        private static void EmitStraightEdge(
            VertexHelper vh,
            Vector2 start,
            Vector2 end,
            Vector2 delta,
            float length,
            float halfWidth,
            Color32 c32)
        {
            Vector2 dir = delta / length;
            Vector2 normal = new Vector2(-dir.y, dir.x) * halfWidth;

            int baseIdx = vh.currentVertCount;

            var v0 = UIVertex.simpleVert;
            v0.color = c32;
            v0.position = start - normal;
            v0.uv0 = new Vector4(0f, 0f, 0f, 0f);
            v0.uv1 = new Vector4(0f, 0f, 0f, 0f);

            var v1 = UIVertex.simpleVert;
            v1.color = c32;
            v1.position = start + normal;
            v1.uv0 = new Vector4(0f, 1f, 0f, 0f);
            v1.uv1 = new Vector4(0f, 1f, 0f, 0f);

            var v2 = UIVertex.simpleVert;
            v2.color = c32;
            v2.position = end + normal;
            v2.uv0 = new Vector4(1f, 1f, 0f, 0f);
            v2.uv1 = new Vector4(length, 1f, 0f, 0f);

            var v3 = UIVertex.simpleVert;
            v3.color = c32;
            v3.position = end - normal;
            v3.uv0 = new Vector4(1f, 0f, 0f, 0f);
            v3.uv1 = new Vector4(length, 0f, 0f, 0f);

            vh.AddVert(v0);
            vh.AddVert(v1);
            vh.AddVert(v2);
            vh.AddVert(v3);

            vh.AddTriangle(baseIdx, baseIdx + 1, baseIdx + 2);
            vh.AddTriangle(baseIdx, baseIdx + 2, baseIdx + 3);
        }

        private void EmitQuadraticBezierEdge(
            VertexHelper vh,
            Vector2 p0,
            Vector2 p2,
            Vector2 delta,
            float chordLength,
            float halfWidth,
            Color32 c32,
            int segments)
        {
            int pointCount = segments + 1;
            EnsureSampleCapacity(pointCount);

            Vector2 dir = delta / chordLength;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 p1 = (p0 + p2) * 0.5f + perp * (chordLength * _bezierCurvature);

            float totalLength = 0f;
            for (int i = 0; i < pointCount; i++)
            {
                float t = (float)i / segments;
                float invT = 1f - t;

                Vector2 pt = invT * invT * p0 + 2f * invT * t * p1 + t * t * p2;
                Vector2 tangent = 2f * invT * (p1 - p0) + 2f * t * (p2 - p1);
                float tanMag = tangent.magnitude;
                Vector2 tanDir = tanMag > 0.0001f ? tangent / tanMag : dir;

                _samplePoints[i] = pt;
                _sampleNormals[i] = new Vector2(-tanDir.y, tanDir.x) * halfWidth;

                if (i == 0)
                {
                    _sampleLengths[0] = 0f;
                }
                else
                {
                    totalLength += Vector2.Distance(_samplePoints[i - 1], pt);
                    _sampleLengths[i] = totalLength;
                }
            }

            float invTotalLength = totalLength > 0.0001f ? 1f / totalLength : 0f;
            int baseIdx = vh.currentVertCount;

            for (int i = 0; i < pointCount; i++)
            {
                Vector2 pt = _samplePoints[i];
                Vector2 n = _sampleNormals[i];
                float rawLen = _sampleLengths[i];
                float uNorm = rawLen * invTotalLength;

                var vBottom = UIVertex.simpleVert;
                vBottom.color = c32;
                vBottom.position = pt - n;
                vBottom.uv0 = new Vector4(uNorm, 0f, 0f, 0f);
                vBottom.uv1 = new Vector4(rawLen, 0f, 0f, 0f);

                var vTop = UIVertex.simpleVert;
                vTop.color = c32;
                vTop.position = pt + n;
                vTop.uv0 = new Vector4(uNorm, 1f, 0f, 0f);
                vTop.uv1 = new Vector4(rawLen, 1f, 0f, 0f);

                vh.AddVert(vBottom);
                vh.AddVert(vTop);
            }

            for (int i = 0; i < segments; i++)
            {
                int i0 = baseIdx + i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;

                vh.AddTriangle(i0, i1, i3);
                vh.AddTriangle(i0, i3, i2);
            }
        }

        private void EnsureSampleCapacity(int required)
        {
            if (_samplePoints.Length < required)
            {
                _samplePoints = new Vector2[required];
                _sampleNormals = new Vector2[required];
                _sampleLengths = new float[required];
            }
        }
    }
}
