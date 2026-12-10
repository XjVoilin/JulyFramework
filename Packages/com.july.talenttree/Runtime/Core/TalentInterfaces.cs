using System;
using System.Collections.Generic;

namespace July.TalentTree
{
    public interface ITalentConditionEvaluator
    {
        bool Evaluate(int nodeId, out int reasonCode);
    }

    public interface ITalentCostProvider
    {
        bool CanAfford(int nodeId, int currentLevel);
        bool TryConsume(int nodeId, int currentLevel);
    }

    public interface ITalentVisibilityRule
    {
        TalentVisibility Evaluate(TalentGraph graph, int nodeId, Func<int, int> levelLookup);
    }

    public sealed class AlwaysVisibleRule : ITalentVisibilityRule
    {
        public static readonly AlwaysVisibleRule Instance = new AlwaysVisibleRule();

        public TalentVisibility Evaluate(TalentGraph graph, int nodeId, Func<int, int> levelLookup)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            return graph.ContainsNode(nodeId) ? TalentVisibility.Visible : TalentVisibility.Hidden;
        }
    }

    public sealed class AdjacentFogVisibilityRule : ITalentVisibilityRule
    {
        public int VisibleHops { get; }
        public int SilhouetteHops { get; }

        public AdjacentFogVisibilityRule(int visibleHops = 1, int silhouetteHops = int.MaxValue)
        {
            if (visibleHops < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(visibleHops), "VisibleHops must be >= 0.");
            }

            if (silhouetteHops < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(silhouetteHops), "SilhouetteHops must be >= 0.");
            }

            VisibleHops = visibleHops;
            SilhouetteHops = silhouetteHops;
        }

        public TalentVisibility Evaluate(TalentGraph graph, int nodeId, Func<int, int> levelLookup)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            if (levelLookup == null)
            {
                throw new ArgumentNullException(nameof(levelLookup));
            }

            if (!graph.TryGetNode(nodeId, out var spec))
            {
                return TalentVisibility.Hidden;
            }

            // Purchased nodes and root nodes (no prerequisites) are always visible.
            if (levelLookup(nodeId) > 0 || spec.PrerequisitesRaw.Length == 0)
            {
                return TalentVisibility.Visible;
            }

            // Zero-allocation fast path for the default 1-hop visible band.
            if (VisibleHops == 1)
            {
                var prereqs = spec.PrerequisitesRaw;
                for (int i = 0; i < prereqs.Length; i++)
                {
                    if (levelLookup(prereqs[i].NodeId) > 0)
                    {
                        return TalentVisibility.Visible;
                    }
                }

                if (SilhouetteHops == 0)
                {
                    return TalentVisibility.Hidden;
                }

                if (SilhouetteHops == int.MaxValue)
                {
                    // Every node in a finite DAG is reachable from at least one root at finite hop distance.
                    return TalentVisibility.Silhouette;
                }
            }
            else if (VisibleHops == 0)
            {
                if (SilhouetteHops == 0)
                {
                    return TalentVisibility.Hidden;
                }

                if (SilhouetteHops == int.MaxValue)
                {
                    return TalentVisibility.Silhouette;
                }
            }

            // General backward BFS from nodeId along prerequisite edges up to maxHops.
            int maxHops = SilhouetteHops == int.MaxValue
                ? VisibleHops
                : Math.Max(VisibleHops, SilhouetteHops);

            int minAnchorDist = int.MaxValue;
            var queue = new Queue<(int Id, int Depth)>();
            var visited = new HashSet<int> { nodeId };
            queue.Enqueue((nodeId, 0));

            while (queue.Count > 0)
            {
                var (currentId, depth) = queue.Dequeue();
                if (depth >= maxHops)
                {
                    continue;
                }

                int nextDepth = depth + 1;
                var currentSpec = graph.GetNode(currentId);
                var prereqs = currentSpec.PrerequisitesRaw;

                for (int i = 0; i < prereqs.Length; i++)
                {
                    int prereqId = prereqs[i].NodeId;
                    if (!visited.Add(prereqId))
                    {
                        continue;
                    }

                    bool isPurchased = levelLookup(prereqId) > 0;
                    if (isPurchased && nextDepth <= VisibleHops)
                    {
                        return TalentVisibility.Visible;
                    }

                    var prereqSpec = graph.GetNode(prereqId);
                    bool isAnchor = isPurchased || prereqSpec.PrerequisitesRaw.Length == 0;
                    if (isAnchor && nextDepth < minAnchorDist)
                    {
                        minAnchorDist = nextDepth;
                    }

                    if (nextDepth < maxHops && prereqSpec.PrerequisitesRaw.Length > 0)
                    {
                        queue.Enqueue((prereqId, nextDepth));
                    }
                }
            }

            if (SilhouetteHops == int.MaxValue || minAnchorDist <= SilhouetteHops)
            {
                return TalentVisibility.Silhouette;
            }

            return TalentVisibility.Hidden;
        }
    }
}
