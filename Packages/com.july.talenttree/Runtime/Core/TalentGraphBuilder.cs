using System;
using System.Collections.Generic;

namespace July.TalentTree
{
    public sealed class TalentGraphBuilder
    {
        private readonly List<TalentNodeSpec> _specs = new List<TalentNodeSpec>();

        public TalentGraphBuilder AddNode(TalentNodeSpec spec)
        {
            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            _specs.Add(spec);
            return this;
        }

        public TalentGraphBuilder AddNode(
            int nodeId,
            int maxLevel,
            TalentPrereqMode prereqMode = TalentPrereqMode.All,
            TalentPrerequisite[] prerequisites = null,
            int exclusiveGroupId = 0)
        {
            _specs.Add(new TalentNodeSpec(nodeId, maxLevel, prereqMode, prerequisites, exclusiveGroupId));
            return this;
        }

        public TalentGraph Build()
        {
            int count = _specs.Count;
            var nodes = new TalentNodeSpec[count];
            var nodeById = new Dictionary<int, TalentNodeSpec>(count);
            var dependentLists = new Dictionary<int, List<int>>(count);
            var exclusiveGroupLists = new Dictionary<int, List<int>>();
            var rootList = new List<int>();

            // Pass 1: validate node identity, MaxLevel, and register lookup tables.
            for (int i = 0; i < count; i++)
            {
                var spec = _specs[i];
                if (spec.MaxLevel < 1)
                {
                    throw new InvalidOperationException(
                        $"Talent node '{spec.NodeId}' has invalid MaxLevel '{spec.MaxLevel}'. MaxLevel must be >= 1.");
                }

                if (nodeById.ContainsKey(spec.NodeId))
                {
                    throw new InvalidOperationException(
                        $"Duplicate talent node id '{spec.NodeId}' detected while building TalentGraph.");
                }

                nodes[i] = spec;
                nodeById.Add(spec.NodeId, spec);
                dependentLists.Add(spec.NodeId, new List<int>());

                if (spec.PrerequisitesRaw.Length == 0)
                {
                    rootList.Add(spec.NodeId);
                }

                if (spec.ExclusiveGroupId > 0)
                {
                    if (!exclusiveGroupLists.TryGetValue(spec.ExclusiveGroupId, out var members))
                    {
                        members = new List<int>();
                        exclusiveGroupLists.Add(spec.ExclusiveGroupId, members);
                    }

                    members.Add(spec.NodeId);
                }
            }

            // Pass 2: validate prerequisites (self-reference, missing target, duplicate prereq, minLevel bounds) and build outgoing adjacency.
            var seenPrereqs = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                var spec = nodes[i];
                var prereqs = spec.PrerequisitesRaw;
                if (prereqs.Length == 0)
                {
                    continue;
                }

                seenPrereqs.Clear();
                for (int j = 0; j < prereqs.Length; j++)
                {
                    var prereq = prereqs[j];
                    if (prereq.NodeId == spec.NodeId)
                    {
                        throw new InvalidOperationException(
                            $"Talent node '{spec.NodeId}' cannot reference itself as a prerequisite.");
                    }

                    if (!nodeById.TryGetValue(prereq.NodeId, out var targetSpec))
                    {
                        throw new InvalidOperationException(
                            $"Talent node '{spec.NodeId}' references missing prerequisite node '{prereq.NodeId}'.");
                    }

                    if (!seenPrereqs.Add(prereq.NodeId))
                    {
                        throw new InvalidOperationException(
                            $"Talent node '{spec.NodeId}' contains duplicate prerequisite node '{prereq.NodeId}'.");
                    }

                    if (prereq.MinLevel < 1 || prereq.MinLevel > targetSpec.MaxLevel)
                    {
                        throw new InvalidOperationException(
                            $"Talent node '{spec.NodeId}' has invalid prerequisite MinLevel '{prereq.MinLevel}' for node '{prereq.NodeId}' (MaxLevel={targetSpec.MaxLevel}).");
                    }

                    dependentLists[prereq.NodeId].Add(spec.NodeId);
                }
            }

            // Freeze adjacency arrays.
            var dependentsById = new Dictionary<int, int[]>(count);
            for (int i = 0; i < count; i++)
            {
                int id = nodes[i].NodeId;
                var list = dependentLists[id];
                dependentsById.Add(id, list.Count > 0 ? list.ToArray() : Array.Empty<int>());
            }

            var exclusiveGroups = new Dictionary<int, int[]>(exclusiveGroupLists.Count);
            foreach (var kvp in exclusiveGroupLists)
            {
                exclusiveGroups.Add(kvp.Key, kvp.Value.ToArray());
            }

            // Pass 3: 3-color DFS cycle detection + topological order (prereqs before dependents).
            var color = new Dictionary<int, byte>(count);
            for (int i = 0; i < count; i++)
            {
                color.Add(nodes[i].NodeId, 0);
            }

            var postOrder = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int id = nodes[i].NodeId;
                if (color[id] == 0)
                {
                    DetectCycleAndCollectPostOrder(id, dependentsById, color, postOrder);
                }
            }

            postOrder.Reverse();
            return new TalentGraph(
                nodes,
                nodeById,
                dependentsById,
                exclusiveGroups,
                postOrder.ToArray(),
                rootList.ToArray());
        }

        private static void DetectCycleAndCollectPostOrder(
            int nodeId,
            Dictionary<int, int[]> dependentsById,
            Dictionary<int, byte> color,
            List<int> postOrder)
        {
            color[nodeId] = 1; // Visiting

            var dependents = dependentsById[nodeId];
            for (int i = 0; i < dependents.Length; i++)
            {
                int nextId = dependents[i];
                byte nextColor = color[nextId];
                if (nextColor == 1)
                {
                    throw new InvalidOperationException(
                        $"Cycle detected in TalentGraph involving edge '{nodeId}' -> '{nextId}'.");
                }

                if (nextColor == 0)
                {
                    DetectCycleAndCollectPostOrder(nextId, dependentsById, color, postOrder);
                }
            }

            color[nodeId] = 2; // Visited
            postOrder.Add(nodeId);
        }
    }
}
