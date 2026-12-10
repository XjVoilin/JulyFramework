using System;
using System.Collections.Generic;
using July.TalentTree;
using UnityEngine;

namespace July.TalentTree.UI
{
    [Serializable]
    public struct TalentNodePositionEntry
    {
        public int id;
        public float x;
        public float y;

        public TalentNodePositionEntry(int id, float x, float y)
        {
            this.id = id;
            this.x = x;
            this.y = y;
        }
    }

    [Serializable]
    public sealed class TalentTreeLayoutData
    {
        public const int CurrentVersion = 1;
        public const float DefaultFallbackSpacing = 140f;

        public int version = CurrentVersion;
        public List<TalentNodePositionEntry> nodes = new List<TalentNodePositionEntry>();

        public static TalentTreeLayoutData FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new TalentTreeLayoutData();
            }

            string trimmed = json.Trim();
            if (trimmed.Length < 2 || trimmed[0] != '{')
            {
                return new TalentTreeLayoutData();
            }

            try
            {
                var data = JsonUtility.FromJson<TalentTreeLayoutData>(trimmed);
                if (data == null)
                {
                    return new TalentTreeLayoutData();
                }

                if (data.nodes == null)
                {
                    data.nodes = new List<TalentNodePositionEntry>();
                }
                else
                {
                    for (int i = 0; i < data.nodes.Count; i++)
                    {
                        var entry = data.nodes[i];
                        entry.x = SanitizeFloat(entry.x);
                        entry.y = SanitizeFloat(entry.y);
                        data.nodes[i] = entry;
                    }
                }

                if (data.version <= 0)
                {
                    data.version = CurrentVersion;
                }

                return data;
            }
            catch
            {
                return new TalentTreeLayoutData();
            }
        }

        public string ToJson(bool prettyPrint = true)
        {
            if (nodes == null)
            {
                nodes = new List<TalentNodePositionEntry>();
            }

            return JsonUtility.ToJson(this, prettyPrint);
        }

        public bool TryGetPosition(int nodeId, out Vector2 position)
        {
            if (nodes != null)
            {
                for (int i = nodes.Count - 1; i >= 0; i--)
                {
                    var entry = nodes[i];
                    if (entry.id == nodeId)
                    {
                        position = new Vector2(SanitizeFloat(entry.x), SanitizeFloat(entry.y));
                        return true;
                    }
                }
            }

            position = Vector2.zero;
            return false;
        }

        public void SetPosition(int nodeId, Vector2 position)
        {
            if (nodes == null)
            {
                nodes = new List<TalentNodePositionEntry>();
            }

            float sx = SanitizeFloat(position.x);
            float sy = SanitizeFloat(position.y);

            int firstIndex = -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].id == nodeId)
                {
                    firstIndex = i;
                    nodes[i] = new TalentNodePositionEntry(nodeId, sx, sy);
                    break;
                }
            }

            if (firstIndex >= 0)
            {
                for (int i = nodes.Count - 1; i > firstIndex; i--)
                {
                    if (nodes[i].id == nodeId)
                    {
                        nodes.RemoveAt(i);
                    }
                }

                return;
            }

            nodes.Add(new TalentNodePositionEntry(nodeId, sx, sy));
        }

        public bool RemovePosition(int nodeId)
        {
            if (nodes == null)
            {
                return false;
            }

            bool removed = false;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                if (nodes[i].id == nodeId)
                {
                    nodes.RemoveAt(i);
                    removed = true;
                }
            }

            return removed;
        }

        public TalentTreeLayoutData Clone()
        {
            var copy = new TalentTreeLayoutData { version = version };
            if (nodes != null && nodes.Count > 0)
            {
                copy.nodes.Capacity = nodes.Count;
                for (int i = 0; i < nodes.Count; i++)
                {
                    copy.nodes.Add(nodes[i]);
                }
            }

            return copy;
        }

        public Vector2 ResolvePosition(TalentGraph graph, int nodeId, float fallbackSpacing = DefaultFallbackSpacing)
        {
            if (TryGetPosition(nodeId, out var pos))
            {
                return pos;
            }

            if (graph == null || !graph.ContainsNode(nodeId))
            {
                return Vector2.zero;
            }

            float spacing = IsFinite(fallbackSpacing) && fallbackSpacing > 0f
                ? fallbackSpacing
                : DefaultFallbackSpacing;

            var visiting = new HashSet<int>();
            return ResolveFallbackRecursive(graph, nodeId, spacing, visiting);
        }

        private Vector2 ResolveFallbackRecursive(
            TalentGraph graph,
            int nodeId,
            float spacing,
            HashSet<int> visiting)
        {
            if (TryGetPosition(nodeId, out var explicitPos))
            {
                return explicitPos;
            }

            if (!visiting.Add(nodeId))
            {
                return Vector2.zero;
            }

            try
            {
                if (!graph.TryGetNode(nodeId, out var spec))
                {
                    return Vector2.zero;
                }

                var prereqs = spec.Prerequisites;
                if (prereqs.Count == 0)
                {
                    var roots = graph.RootNodeIds;
                    int rootIndex = 0;
                    for (int i = 0; i < roots.Count; i++)
                    {
                        if (roots[i] == nodeId)
                        {
                            rootIndex = i;
                            break;
                        }
                    }

                    return new Vector2(rootIndex * spacing, 0f);
                }

                int parentId = prereqs[0].NodeId;
                Vector2 parentPos = ResolveFallbackRecursive(graph, parentId, spacing, visiting);

                var siblings = graph.GetDependents(parentId);
                int siblingIndex = 0;
                int siblingCount = siblings.Count;
                for (int i = 0; i < siblingCount; i++)
                {
                    if (siblings[i] == nodeId)
                    {
                        siblingIndex = i;
                        break;
                    }
                }

                float xOffset = siblingCount > 1
                    ? (siblingIndex - (siblingCount - 1) * 0.5f) * spacing
                    : 0f;

                return new Vector2(parentPos.x + xOffset, parentPos.y + spacing);
            }
            finally
            {
                visiting.Remove(nodeId);
            }
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float SanitizeFloat(float value)
        {
            return IsFinite(value) ? value : 0f;
        }
    }
}
