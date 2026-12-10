using System;
using System.Collections.Generic;

namespace July.TalentTree
{
    public readonly struct TalentNodeSnapshot : IEquatable<TalentNodeSnapshot>
    {
        public int NodeId { get; }
        public int Level { get; }
        public int MaxLevel { get; }
        public TalentVisibility Visibility { get; }
        public TalentNodeState State { get; }
        public int ConditionReasonCode { get; }

        public TalentNodeSnapshot(
            int nodeId,
            int level,
            int maxLevel,
            TalentVisibility visibility,
            TalentNodeState state,
            int conditionReasonCode)
        {
            NodeId = nodeId;
            Level = level;
            MaxLevel = maxLevel;
            Visibility = visibility;
            State = state;
            ConditionReasonCode = conditionReasonCode;
        }

        public bool Equals(TalentNodeSnapshot other)
        {
            return NodeId == other.NodeId
                && Level == other.Level
                && MaxLevel == other.MaxLevel
                && Visibility == other.Visibility
                && State == other.State
                && ConditionReasonCode == other.ConditionReasonCode;
        }

        public override bool Equals(object obj)
        {
            return obj is TalentNodeSnapshot other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = NodeId;
                hash = (hash * 397) ^ Level;
                hash = (hash * 397) ^ MaxLevel;
                hash = (hash * 397) ^ (int)Visibility;
                hash = (hash * 397) ^ (int)State;
                hash = (hash * 397) ^ ConditionReasonCode;
                return hash;
            }
        }
    }

    public sealed class TalentTreeSnapshot
    {
        public int[] NodeIds { get; }
        public int[] Levels { get; }

        public TalentTreeSnapshot(int[] nodeIds, int[] levels)
        {
            NodeIds = nodeIds ?? Array.Empty<int>();
            Levels = levels ?? Array.Empty<int>();
        }
    }

    public sealed class TalentTreeRuntime
    {
        private readonly Dictionary<int, int> _levels;
        private readonly ITalentConditionEvaluator _conditionEvaluator;
        private readonly ITalentCostProvider _costProvider;
        private readonly ITalentVisibilityRule _visibilityRule;
        private readonly Func<int, int> _levelLookup;

        public TalentGraph Graph { get; }

        public TalentTreeRuntime(
            TalentGraph graph,
            ITalentConditionEvaluator conditionEvaluator = null,
            ITalentCostProvider costProvider = null,
            ITalentVisibilityRule visibilityRule = null)
        {
            Graph = graph ?? throw new ArgumentNullException(nameof(graph));
            _conditionEvaluator = conditionEvaluator;
            _costProvider = costProvider;
            _visibilityRule = visibilityRule ?? AlwaysVisibleRule.Instance;

            var nodes = graph.NodesRaw;
            _levels = new Dictionary<int, int>(nodes.Length);
            for (int i = 0; i < nodes.Length; i++)
            {
                _levels.Add(nodes[i].NodeId, 0);
            }

            _levelLookup = GetLevel;
        }

        public int GetLevel(int nodeId)
        {
            return _levels.TryGetValue(nodeId, out int level) ? level : 0;
        }

        public TalentNodeSnapshot GetNodeSnapshot(int nodeId)
        {
            if (!Graph.TryGetNode(nodeId, out var spec))
            {
                return new TalentNodeSnapshot(
                    nodeId,
                    0,
                    0,
                    TalentVisibility.Hidden,
                    TalentNodeState.Locked,
                    0);
            }

            int level = _levels[nodeId];
            var visibility = _visibilityRule.Evaluate(Graph, nodeId, _levelLookup);
            var state = EvaluateState(spec, level, out int reasonCode);

            return new TalentNodeSnapshot(nodeId, level, spec.MaxLevel, visibility, state, reasonCode);
        }

        public int CountAvailableNodes()
        {
            int count = 0;
            var nodes = Graph.NodesRaw;
            for (int i = 0; i < nodes.Length; i++)
            {
                var spec = nodes[i];
                int level = _levels[spec.NodeId];
                if (EvaluateState(spec, level, out _) == TalentNodeState.Available)
                {
                    count++;
                }
            }

            return count;
        }

        public bool TryUpgrade(int nodeId, out TalentNodeState failState)
        {
            if (!Graph.TryGetNode(nodeId, out var spec))
            {
                failState = TalentNodeState.Locked;
                return false;
            }

            int currentLevel = _levels[nodeId];
            var state = EvaluateState(spec, currentLevel, out _);
            if (state != TalentNodeState.Available)
            {
                failState = state;
                return false;
            }

            if (_costProvider != null && !_costProvider.TryConsume(nodeId, currentLevel))
            {
                failState = TalentNodeState.InsufficientCost;
                return false;
            }

            _levels[nodeId] = currentLevel + 1;
            failState = TalentNodeState.Available;
            return true;
        }

        public void ResetAll()
        {
            var nodes = Graph.NodesRaw;
            for (int i = 0; i < nodes.Length; i++)
            {
                _levels[nodes[i].NodeId] = 0;
            }
        }

        public TalentTreeSnapshot ExportSnapshot()
        {
            var nodes = Graph.NodesRaw;
            int nonZeroCount = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (_levels[nodes[i].NodeId] > 0)
                {
                    nonZeroCount++;
                }
            }

            if (nonZeroCount == 0)
            {
                return new TalentTreeSnapshot(Array.Empty<int>(), Array.Empty<int>());
            }

            var nodeIds = new int[nonZeroCount];
            var levels = new int[nonZeroCount];
            int writeIndex = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                int id = nodes[i].NodeId;
                int level = _levels[id];
                if (level > 0)
                {
                    nodeIds[writeIndex] = id;
                    levels[writeIndex] = level;
                    writeIndex++;
                }
            }

            return new TalentTreeSnapshot(nodeIds, levels);
        }

        public void ImportSnapshot(TalentTreeSnapshot snapshot, out bool sanitized)
        {
            ResetAll();
            sanitized = false;

            if (snapshot == null)
            {
                sanitized = true;
                return;
            }

            var nodeIds = snapshot.NodeIds;
            var levels = snapshot.Levels;
            if (nodeIds == null || levels == null)
            {
                sanitized = true;
                return;
            }

            int pairCount = Math.Min(nodeIds.Length, levels.Length);
            if (nodeIds.Length != levels.Length)
            {
                sanitized = true;
            }

            if (pairCount == 0)
            {
                return;
            }

            var seen = new HashSet<int>();
            for (int i = 0; i < pairCount; i++)
            {
                int id = nodeIds[i];
                int rawLevel = levels[i];

                if (!Graph.TryGetNode(id, out var spec))
                {
                    sanitized = true;
                    continue;
                }

                if (!seen.Add(id))
                {
                    sanitized = true;
                    continue;
                }

                if (rawLevel <= 0)
                {
                    sanitized = true;
                    continue;
                }

                if (rawLevel > spec.MaxLevel)
                {
                    _levels[id] = spec.MaxLevel;
                    sanitized = true;
                }
                else
                {
                    _levels[id] = rawLevel;
                }
            }

            // Pass 2: O(V + E) invariant sanitization in topological order
            // (cascading prerequisite repair + exclusive group conflict resolution).
            var topoOrder = Graph.TopologicalOrder;
            HashSet<int> claimedExclusiveGroups = null;
            for (int i = 0; i < topoOrder.Count; i++)
            {
                int id = topoOrder[i];
                if (_levels[id] <= 0)
                {
                    continue;
                }

                var spec = Graph.GetNode(id);
                if (!ArePrerequisitesMet(spec))
                {
                    _levels[id] = 0;
                    sanitized = true;
                    continue;
                }

                if (spec.ExclusiveGroupId > 0)
                {
                    if (claimedExclusiveGroups == null)
                    {
                        claimedExclusiveGroups = new HashSet<int>();
                    }

                    if (!claimedExclusiveGroups.Add(spec.ExclusiveGroupId))
                    {
                        _levels[id] = 0;
                        sanitized = true;
                    }
                }
            }
        }

        private TalentNodeState EvaluateState(TalentNodeSpec spec, int currentLevel, out int reasonCode)
        {
            reasonCode = 0;

            if (currentLevel >= spec.MaxLevel)
            {
                return TalentNodeState.Maxed;
            }

            if (IsExcludedByExclusiveGroup(spec))
            {
                return TalentNodeState.Excluded;
            }

            if (!ArePrerequisitesMet(spec))
            {
                return TalentNodeState.Locked;
            }

            if (_conditionEvaluator != null && !_conditionEvaluator.Evaluate(spec.NodeId, out reasonCode))
            {
                return TalentNodeState.ConditionFailed;
            }

            if (_costProvider != null && !_costProvider.CanAfford(spec.NodeId, currentLevel))
            {
                return TalentNodeState.InsufficientCost;
            }

            return TalentNodeState.Available;
        }

        private bool IsExcludedByExclusiveGroup(TalentNodeSpec spec)
        {
            if (spec.ExclusiveGroupId <= 0)
            {
                return false;
            }

            var members = Graph.GetExclusiveGroupMembersRaw(spec.ExclusiveGroupId);
            for (int i = 0; i < members.Length; i++)
            {
                int otherId = members[i];
                if (otherId != spec.NodeId && _levels[otherId] > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private bool ArePrerequisitesMet(TalentNodeSpec spec)
        {
            var prereqs = spec.PrerequisitesRaw;
            if (prereqs.Length == 0)
            {
                return true;
            }

            if (spec.PrereqMode == TalentPrereqMode.Any)
            {
                for (int i = 0; i < prereqs.Length; i++)
                {
                    var prereq = prereqs[i];
                    if (_levels[prereq.NodeId] >= prereq.MinLevel)
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int i = 0; i < prereqs.Length; i++)
            {
                var prereq = prereqs[i];
                if (_levels[prereq.NodeId] < prereq.MinLevel)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
