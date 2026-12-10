using System;
using System.Collections.Generic;
using July.TalentTree;
using July.TalentTree.UI;
using UnityEngine;

namespace July.TalentTree.Editor
{
    public readonly struct TalentNodeOverlap : IEquatable<TalentNodeOverlap>
    {
        public int NodeIdA { get; }
        public int NodeIdB { get; }
        public float Distance { get; }

        public TalentNodeOverlap(int nodeIdA, int nodeIdB, float distance)
        {
            NodeIdA = nodeIdA;
            NodeIdB = nodeIdB;
            Distance = distance;
        }

        public bool Equals(TalentNodeOverlap other)
        {
            return NodeIdA == other.NodeIdA
                && NodeIdB == other.NodeIdB
                && Mathf.Approximately(Distance, other.Distance);
        }

        public override bool Equals(object obj)
        {
            return obj is TalentNodeOverlap other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = NodeIdA;
                hash = (hash * 397) ^ NodeIdB;
                hash = (hash * 397) ^ Distance.GetHashCode();
                return hash;
            }
        }
    }

    public sealed class TalentLayoutValidationReport
    {
        public IReadOnlyList<int> DuplicateNodeIds { get; }
        public IReadOnlyList<int> OrphanNodeIds { get; }
        public IReadOnlyList<int> MissingNodeIds { get; }
        public IReadOnlyList<TalentNodeOverlap> Overlaps { get; }

        public bool IsValid =>
            DuplicateNodeIds.Count == 0
            && OrphanNodeIds.Count == 0
            && MissingNodeIds.Count == 0
            && Overlaps.Count == 0;

        public TalentLayoutValidationReport(
            IReadOnlyList<int> duplicateNodeIds,
            IReadOnlyList<int> orphanNodeIds,
            IReadOnlyList<int> missingNodeIds,
            IReadOnlyList<TalentNodeOverlap> overlaps)
        {
            DuplicateNodeIds = duplicateNodeIds ?? Array.Empty<int>();
            OrphanNodeIds = orphanNodeIds ?? Array.Empty<int>();
            MissingNodeIds = missingNodeIds ?? Array.Empty<int>();
            Overlaps = overlaps ?? Array.Empty<TalentNodeOverlap>();
        }
    }

    public static class TalentTreeLayoutValidator
    {
        public static TalentLayoutValidationReport Validate(
            TalentGraph graph,
            TalentTreeLayoutData layout,
            float minSpacing = 100f)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            var nodes = graph.Nodes;
            var expectedIds = new int[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                expectedIds[i] = nodes[i].NodeId;
            }

            return Validate(expectedIds, layout, minSpacing);
        }

        public static TalentLayoutValidationReport Validate(
            IReadOnlyList<int> expectedNodeIds,
            TalentTreeLayoutData layout,
            float minSpacing = 100f)
        {
            if (expectedNodeIds == null)
            {
                throw new ArgumentNullException(nameof(expectedNodeIds));
            }

            float safeSpacing = !float.IsNaN(minSpacing) && !float.IsInfinity(minSpacing) && minSpacing > 0f
                ? minSpacing
                : 0f;

            var expectedSet = new HashSet<int>();
            var uniqueExpectedIds = new List<int>(expectedNodeIds.Count);
            for (int i = 0; i < expectedNodeIds.Count; i++)
            {
                int id = expectedNodeIds[i];
                if (expectedSet.Add(id))
                {
                    uniqueExpectedIds.Add(id);
                }
            }

            var duplicates = new List<int>();
            var duplicateSet = new HashSet<int>();
            var orphans = new List<int>();
            var orphanSet = new HashSet<int>();
            var positionedById = new Dictionary<int, Vector2>();
            var positionedIds = new List<int>();

            if (layout != null && layout.nodes != null)
            {
                var entries = layout.nodes;
                var seenInLayout = new HashSet<int>();

                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    int id = entry.id;

                    if (!seenInLayout.Add(id))
                    {
                        if (duplicateSet.Add(id))
                        {
                            duplicates.Add(id);
                        }
                    }

                    if (!expectedSet.Contains(id))
                    {
                        if (orphanSet.Add(id))
                        {
                            orphans.Add(id);
                        }

                        continue;
                    }

                    float x = !float.IsNaN(entry.x) && !float.IsInfinity(entry.x) ? entry.x : 0f;
                    float y = !float.IsNaN(entry.y) && !float.IsInfinity(entry.y) ? entry.y : 0f;
                    var pos = new Vector2(x, y);

                    if (!positionedById.ContainsKey(id))
                    {
                        positionedIds.Add(id);
                    }

                    positionedById[id] = pos;
                }
            }

            var missing = new List<int>();
            for (int i = 0; i < uniqueExpectedIds.Count; i++)
            {
                int id = uniqueExpectedIds[i];
                if (!positionedById.ContainsKey(id))
                {
                    missing.Add(id);
                }
            }

            var overlaps = new List<TalentNodeOverlap>();
            if (safeSpacing > 0f && positionedIds.Count > 1)
            {
                float sqrMinSpacing = safeSpacing * safeSpacing;
                for (int i = 0; i < positionedIds.Count; i++)
                {
                    int idA = positionedIds[i];
                    Vector2 posA = positionedById[idA];
                    for (int j = i + 1; j < positionedIds.Count; j++)
                    {
                        int idB = positionedIds[j];
                        Vector2 posB = positionedById[idB];
                        Vector2 diff = posA - posB;
                        float sqrDist = diff.sqrMagnitude;
                        if (sqrDist < sqrMinSpacing)
                        {
                            overlaps.Add(new TalentNodeOverlap(idA, idB, Mathf.Sqrt(sqrDist)));
                        }
                    }
                }
            }

            return new TalentLayoutValidationReport(duplicates, orphans, missing, overlaps);
        }
    }
}
