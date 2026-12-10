using System;
using System.Collections.Generic;

namespace July.TalentTree
{
    public readonly struct TalentPrerequisite : IEquatable<TalentPrerequisite>
    {
        public int NodeId { get; }
        public int MinLevel { get; }

        public TalentPrerequisite(int nodeId, int minLevel = 1)
        {
            NodeId = nodeId;
            MinLevel = minLevel;
        }

        public bool Equals(TalentPrerequisite other)
        {
            return NodeId == other.NodeId && MinLevel == other.MinLevel;
        }

        public override bool Equals(object obj)
        {
            return obj is TalentPrerequisite other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (NodeId * 397) ^ MinLevel;
            }
        }
    }

    public sealed class TalentNodeSpec
    {
        private static readonly TalentPrerequisite[] EmptyPrerequisites = Array.Empty<TalentPrerequisite>();

        internal readonly TalentPrerequisite[] PrerequisitesRaw;

        public int NodeId { get; }
        public int MaxLevel { get; }
        public TalentPrereqMode PrereqMode { get; }
        public IReadOnlyList<TalentPrerequisite> Prerequisites => PrerequisitesRaw;
        public int ExclusiveGroupId { get; }

        public TalentNodeSpec(
            int nodeId,
            int maxLevel,
            TalentPrereqMode prereqMode = TalentPrereqMode.All,
            TalentPrerequisite[] prerequisites = null,
            int exclusiveGroupId = 0)
        {
            NodeId = nodeId;
            MaxLevel = maxLevel;
            PrereqMode = prereqMode;
            ExclusiveGroupId = exclusiveGroupId;

            if (prerequisites == null || prerequisites.Length == 0)
            {
                PrerequisitesRaw = EmptyPrerequisites;
            }
            else
            {
                PrerequisitesRaw = new TalentPrerequisite[prerequisites.Length];
                Array.Copy(prerequisites, PrerequisitesRaw, prerequisites.Length);
            }
        }
    }

    public sealed class TalentGraph
    {
        private static readonly TalentPrerequisite[] EmptyPrerequisites = Array.Empty<TalentPrerequisite>();
        private static readonly int[] EmptyInts = Array.Empty<int>();

        private readonly TalentNodeSpec[] _nodes;
        private readonly Dictionary<int, TalentNodeSpec> _nodeById;
        private readonly Dictionary<int, int[]> _dependentsById;
        private readonly Dictionary<int, int[]> _exclusiveGroups;
        private readonly int[] _topologicalOrder;
        private readonly int[] _rootNodeIds;

        internal TalentGraph(
            TalentNodeSpec[] nodes,
            Dictionary<int, TalentNodeSpec> nodeById,
            Dictionary<int, int[]> dependentsById,
            Dictionary<int, int[]> exclusiveGroups,
            int[] topologicalOrder,
            int[] rootNodeIds)
        {
            _nodes = nodes;
            _nodeById = nodeById;
            _dependentsById = dependentsById;
            _exclusiveGroups = exclusiveGroups;
            _topologicalOrder = topologicalOrder;
            _rootNodeIds = rootNodeIds;
        }

        public int NodeCount => _nodes.Length;
        public IReadOnlyList<TalentNodeSpec> Nodes => _nodes;
        public IReadOnlyList<int> TopologicalOrder => _topologicalOrder;
        public IReadOnlyList<int> RootNodeIds => _rootNodeIds;

        internal TalentNodeSpec[] NodesRaw => _nodes;

        public bool ContainsNode(int nodeId)
        {
            return _nodeById.ContainsKey(nodeId);
        }

        public bool TryGetNode(int nodeId, out TalentNodeSpec spec)
        {
            return _nodeById.TryGetValue(nodeId, out spec);
        }

        public TalentNodeSpec GetNode(int nodeId)
        {
            if (!_nodeById.TryGetValue(nodeId, out var spec))
            {
                throw new KeyNotFoundException($"Talent node '{nodeId}' does not exist in graph.");
            }

            return spec;
        }

        public IReadOnlyList<TalentPrerequisite> GetPrerequisites(int nodeId)
        {
            return _nodeById.TryGetValue(nodeId, out var spec)
                ? spec.PrerequisitesRaw
                : EmptyPrerequisites;
        }

        public IReadOnlyList<int> GetDependents(int nodeId)
        {
            return _dependentsById.TryGetValue(nodeId, out var dependents)
                ? dependents
                : EmptyInts;
        }

        public IReadOnlyList<int> GetExclusiveGroupMembers(int exclusiveGroupId)
        {
            if (exclusiveGroupId <= 0)
            {
                return EmptyInts;
            }

            return _exclusiveGroups.TryGetValue(exclusiveGroupId, out var members)
                ? members
                : EmptyInts;
        }

        internal int[] GetExclusiveGroupMembersRaw(int exclusiveGroupId)
        {
            if (exclusiveGroupId <= 0)
            {
                return EmptyInts;
            }

            return _exclusiveGroups.TryGetValue(exclusiveGroupId, out var members)
                ? members
                : EmptyInts;
        }

        public void CollectAncestors(int nodeId, HashSet<int> dest)
        {
            if (dest == null)
            {
                throw new ArgumentNullException(nameof(dest));
            }

            if (!_nodeById.TryGetValue(nodeId, out var spec))
            {
                return;
            }

            CollectAncestorsRecursive(spec, dest);
        }

        private void CollectAncestorsRecursive(TalentNodeSpec spec, HashSet<int> dest)
        {
            var prereqs = spec.PrerequisitesRaw;
            for (int i = 0; i < prereqs.Length; i++)
            {
                int prereqId = prereqs[i].NodeId;
                if (dest.Add(prereqId) && _nodeById.TryGetValue(prereqId, out var parentSpec))
                {
                    CollectAncestorsRecursive(parentSpec, dest);
                }
            }
        }
    }
}
