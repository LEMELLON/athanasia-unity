using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Map
{
    public class RouteDerivationResult
    {
        public bool Success { get; set; }
        public List<string> TileIds { get; set; } = new List<string>();
        public string Error { get; set; }
        public string ErrorTileId { get; set; }
    }

    public class RouteEdgeMutationResult
    {
        public RouteDefinition Route { get; set; }
        public string Error { get; set; }
    }

    public class AutoTraceResult
    {
        public bool Success { get; set; }
        public List<RouteEdge> Edges { get; set; }
        public List<string> TileIds { get; set; }
        public string Error { get; set; }
        public string ErrorTileId { get; set; }
    }

    public static class RouteEngine
    {
        /// <summary>
        /// Derives the unique chronological sequence of tile IDs for a Simple Path route.
        /// Authoritative source is route.Edges and route.StartTileId.
        /// Treats any 6-triangle Gate as a single unified tile/node: traversing a Gate takes exactly 1 step.
        /// </summary>
        public static RouteDerivationResult DeriveSimplePathSequence(
            string startTileId,
            string endTileId,
            IReadOnlyList<RouteEdge> edges,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyList<Gate> gates = null)
        {
            if (string.IsNullOrEmpty(startTileId))
            {
                return new RouteDerivationResult
                {
                    Success = false,
                    TileIds = new List<string>(),
                    Error = "No start tile defined."
                };
            }

            if (!tileMap.TryGetValue(startTileId, out TriangleTile startTile) || !startTile.Enabled)
            {
                return new RouteDerivationResult
                {
                    Success = false,
                    TileIds = new List<string>(),
                    Error = $"Start tile {startTileId} is missing or disabled.",
                    ErrorTileId = startTileId
                };
            }

            var tileToGate = new Dictionary<string, Gate>();
            if (gates != null)
            {
                foreach (Gate g in gates)
                {
                    foreach (string tid in g.TriangleTileIds)
                    {
                        tileToGate[tid] = g;
                    }
                }
            }

            var outgoingMap = new Dictionary<string, List<RouteEdge>>();
            var incomingMap = new Dictionary<string, List<RouteEdge>>();

            foreach (RouteEdge edge in edges)
            {
                if (!outgoingMap.TryGetValue(edge.FromTileId, out List<RouteEdge> outList))
                {
                    outList = new List<RouteEdge>();
                    outgoingMap[edge.FromTileId] = outList;
                }
                outList.Add(edge);

                if (!incomingMap.TryGetValue(edge.ToTileId, out List<RouteEdge> inList))
                {
                    inList = new List<RouteEdge>();
                    incomingMap[edge.ToTileId] = inList;
                }
                inList.Add(edge);
            }

            tileToGate.TryGetValue(startTileId, out Gate startGate);
            var startIncoming = new List<RouteEdge>();
            if (startGate != null)
            {
                foreach (RouteEdge e in edges)
                {
                    if (startGate.TriangleTileIds.Contains(e.ToTileId) &&
                        !startGate.TriangleTileIds.Contains(e.FromTileId))
                    {
                        startIncoming.Add(e);
                    }
                }
            }
            else if (incomingMap.TryGetValue(startTileId, out List<RouteEdge> directIncoming))
            {
                startIncoming = directIncoming;
            }

            if (startIncoming.Count > 0)
            {
                return new RouteDerivationResult
                {
                    Success = false,
                    TileIds = new List<string>(),
                    Error = $"Start position ({startTileId}) has incoming route connections, which is invalid for Simple Path.",
                    ErrorTileId = startTileId
                };
            }

            var sequence = new List<string> { startTileId };
            var visitedTiles = new HashSet<string> { startTileId };
            var visitedGates = new HashSet<string>();
            if (startGate != null) visitedGates.Add(startGate.Id);

            string currentTileId = startTileId;

            while (true)
            {
                tileToGate.TryGetValue(currentTileId, out Gate currentGate);
                var outgoing = new List<RouteEdge>();

                if (currentGate != null)
                {
                    foreach (RouteEdge e in edges)
                    {
                        if (currentGate.TriangleTileIds.Contains(e.FromTileId) &&
                            !currentGate.TriangleTileIds.Contains(e.ToTileId))
                        {
                            outgoing.Add(e);
                        }
                    }
                }
                else if (outgoingMap.TryGetValue(currentTileId, out List<RouteEdge> directOut))
                {
                    outgoing = directOut;
                }

                if (outgoing.Count == 0)
                {
                    break;
                }

                if (outgoing.Count > 1)
                {
                    string nodeName = currentGate != null ? currentGate.Name : $"Tile {currentTileId}";
                    return new RouteDerivationResult
                    {
                        Success = false,
                        TileIds = sequence,
                        Error = $"{nodeName} has multiple outgoing connections (branching) in Simple Path mode.",
                        ErrorTileId = currentTileId
                    };
                }

                string nextTileId = outgoing[0].ToTileId;
                if (!tileMap.TryGetValue(nextTileId, out TriangleTile nextTile) || !nextTile.Enabled)
                {
                    return new RouteDerivationResult
                    {
                        Success = false,
                        TileIds = sequence,
                        Error = $"Route references missing or disabled tile {nextTileId}.",
                        ErrorTileId = nextTileId
                    };
                }

                tileToGate.TryGetValue(nextTileId, out Gate nextGate);

                if (nextGate != null)
                {
                    if (visitedGates.Contains(nextGate.Id))
                    {
                        return new RouteDerivationResult
                        {
                            Success = false,
                            TileIds = sequence,
                            Error = $"Loop detected at {nextGate.Name}. Simple Path mode does not allow loops.",
                            ErrorTileId = nextTileId
                        };
                    }
                    visitedGates.Add(nextGate.Id);
                    foreach (string t in nextGate.TriangleTileIds) visitedTiles.Add(t);
                }
                else
                {
                    if (visitedTiles.Contains(nextTileId))
                    {
                        return new RouteDerivationResult
                        {
                            Success = false,
                            TileIds = sequence,
                            Error = $"Loop detected at tile {nextTileId}. Simple Path mode does not allow loops.",
                            ErrorTileId = nextTileId
                        };
                    }
                    visitedTiles.Add(nextTileId);
                }

                sequence.Add(nextTileId);
                currentTileId = nextTileId;
            }

            if (edges.Count != sequence.Count - 1)
            {
                return new RouteDerivationResult
                {
                    Success = false,
                    TileIds = sequence,
                    Error = "Route contains disconnected edges not reachable from Start."
                };
            }

            if (!string.IsNullOrEmpty(endTileId) && currentTileId != endTileId)
            {
                tileToGate.TryGetValue(endTileId, out Gate endGate);
                tileToGate.TryGetValue(currentTileId, out Gate currGate);
                bool reachedEnd = currentTileId == endTileId ||
                                  (endGate != null && currGate != null && endGate.Id == currGate.Id);
                if (!reachedEnd)
                {
                    return new RouteDerivationResult
                    {
                        Success = false,
                        TileIds = sequence,
                        Error = $"Route ends at {currentTileId} instead of configured endpoint {endTileId}.",
                        ErrorTileId = currentTileId
                    };
                }
            }

            return new RouteDerivationResult
            {
                Success = true,
                TileIds = sequence
            };
        }

        /// <summary>
        /// Validates and adds a new directed route edge between two tiles.
        /// Supports single-tile gate traversal: external tiles bordering ANY of a gate's 6 triangles
        /// can connect into the gate, and from the gate to any bordering external tile.
        /// </summary>
        public static RouteEdgeMutationResult AddRouteEdge(
            RouteDefinition route,
            string fromTileId,
            string toTileId,
            IReadOnlyDictionary<string, List<string>> adjacency,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyList<Gate> gates = null)
        {
            if (fromTileId == toTileId)
            {
                return new RouteEdgeMutationResult { Route = route, Error = "Cannot connect a tile to itself." };
            }

            if (!tileMap.TryGetValue(fromTileId, out TriangleTile fromTile) || !fromTile.Enabled)
            {
                return new RouteEdgeMutationResult { Route = route, Error = $"Source tile {fromTileId} is missing or disabled." };
            }
            if (!tileMap.TryGetValue(toTileId, out TriangleTile toTile) || !toTile.Enabled)
            {
                return new RouteEdgeMutationResult { Route = route, Error = $"Target tile {toTileId} is missing or disabled." };
            }

            Gate fromGate = GateEngine.GetTileGate(fromTileId, gates);
            Gate toGate = GateEngine.GetTileGate(toTileId, gates);

            if (fromGate != null && toGate != null && fromGate.Id == toGate.Id)
            {
                return new RouteEdgeMutationResult
                {
                    Route = route,
                    Error = "Both tiles are inside the same Gate. Gates are treated as a single unified tile and do not require internal route connections."
                };
            }

            bool isAdj = GateEngine.IsPathAdjacent(fromTileId, toTileId, gates, adjacency);
            if (!isAdj)
            {
                return new RouteEdgeMutationResult
                {
                    Route = route,
                    Error = "These triangles do not share a full edge. Vertex-only touching is not adjacent."
                };
            }

            foreach (RouteEdge e in route.Edges)
            {
                if (e.FromTileId == fromTileId && e.ToTileId == toTileId)
                {
                    return new RouteEdgeMutationResult
                    {
                        Route = route,
                        Error = "Route edge already exists between these tiles."
                    };
                }
            }

            if (string.Equals(route.Mode, "simple", StringComparison.Ordinal))
            {
                bool hasOutgoing = false;
                if (fromGate != null)
                {
                    foreach (RouteEdge e in route.Edges)
                    {
                        if (fromGate.TriangleTileIds.Contains(e.FromTileId) &&
                            !fromGate.TriangleTileIds.Contains(e.ToTileId))
                        {
                            hasOutgoing = true;
                            break;
                        }
                    }
                }
                else
                {
                    foreach (RouteEdge e in route.Edges)
                    {
                        if (e.FromTileId == fromTileId)
                        {
                            hasOutgoing = true;
                            break;
                        }
                    }
                }

                if (hasOutgoing)
                {
                    return new RouteEdgeMutationResult
                    {
                        Route = route,
                        Error = fromGate != null
                            ? $"{fromGate.Name} already has an outgoing route connection. In Simple Path mode, Gates have at most one exit."
                            : "This connection would create a branch. Switch to Branching Path mode to allow it."
                    };
                }

                bool hasIncoming = false;
                if (toGate != null)
                {
                    foreach (RouteEdge e in route.Edges)
                    {
                        if (toGate.TriangleTileIds.Contains(e.ToTileId) &&
                            !toGate.TriangleTileIds.Contains(e.FromTileId))
                        {
                            hasIncoming = true;
                            break;
                        }
                    }
                }
                else
                {
                    foreach (RouteEdge e in route.Edges)
                    {
                        if (e.ToTileId == toTileId)
                        {
                            hasIncoming = true;
                            break;
                        }
                    }
                }

                if (hasIncoming)
                {
                    return new RouteEdgeMutationResult
                    {
                        Route = route,
                        Error = toGate != null
                            ? $"{toGate.Name} already has an incoming route connection. In Simple Path mode, Gates have at most one entrance."
                            : "This connection would converge multiple paths. In Simple Path mode, tiles can have at most one predecessor."
                    };
                }

                bool wouldLoop = CheckPathExists(toTileId, fromTileId, route.Edges, gates);
                bool startInToGate = toGate != null &&
                                     !string.IsNullOrEmpty(route.StartTileId) &&
                                     toGate.TriangleTileIds.Contains(route.StartTileId);
                if (wouldLoop || toTileId == route.StartTileId || startInToGate)
                {
                    return new RouteEdgeMutationResult
                    {
                        Route = route,
                        Error = "This connection would create a loop, which is not allowed in Simple Path mode."
                    };
                }
            }

            var newEdge = new RouteEdge
            {
                Id = $"edge_{fromTileId}_{toTileId}",
                FromTileId = fromTileId,
                ToTileId = toTileId,
                Direction = RouteDirection.forward,
                ConnectionType = (fromGate != null || toGate != null) ? "special-object-transition" : "triangle-adjacency",
                SpecialObjectId = fromGate != null ? fromGate.Id : (toGate != null ? toGate.Id : null)
            };

            var newEdges = new List<RouteEdge>(route.Edges) { newEdge };
            RouteDerivationResult derivation = DeriveSimplePathSequence(
                route.StartTileId,
                route.EndTileId,
                newEdges,
                tileMap,
                gates);

            var updatedRoute = new RouteDefinition
            {
                Id = route.Id,
                Name = route.Name,
                Mode = route.Mode,
                StartTileId = route.StartTileId,
                EndTileId = route.EndTileId,
                Edges = newEdges,
                TileIds = derivation.Success ? derivation.TileIds : new List<string>(route.TileIds),
                AllowLoops = route.AllowLoops,
                Status = derivation.Success ? RouteStatus.valid : RouteStatus.draft
            };

            return new RouteEdgeMutationResult { Route = updatedRoute };
        }

        /// <summary>
        /// Removes a route edge by ID.
        /// </summary>
        public static RouteDefinition RemoveRouteEdge(
            RouteDefinition route,
            string edgeId,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyList<Gate> gates = null)
        {
            var newEdges = new List<RouteEdge>();
            foreach (RouteEdge e in route.Edges)
            {
                if (e.Id != edgeId) newEdges.Add(e);
            }

            RouteDerivationResult derivation = DeriveSimplePathSequence(
                route.StartTileId,
                route.EndTileId,
                newEdges,
                tileMap,
                gates);

            return new RouteDefinition
            {
                Id = route.Id,
                Name = route.Name,
                Mode = route.Mode,
                StartTileId = route.StartTileId,
                EndTileId = route.EndTileId,
                Edges = newEdges,
                TileIds = derivation.Success ? derivation.TileIds : new List<string> { route.StartTileId },
                AllowLoops = route.AllowLoops,
                Status = derivation.Success ? RouteStatus.valid : RouteStatus.draft
            };
        }

        private static bool CheckPathExists(
            string start,
            string target,
            IReadOnlyList<RouteEdge> edges,
            IReadOnlyList<Gate> gates = null)
        {
            if (start == target) return true;

            var tileToGate = new Dictionary<string, Gate>();
            if (gates != null)
            {
                foreach (Gate g in gates)
                {
                    foreach (string tid in g.TriangleTileIds) tileToGate[tid] = g;
                }
            }

            tileToGate.TryGetValue(start, out Gate startGate);
            tileToGate.TryGetValue(target, out Gate targetGate);
            if (startGate != null && targetGate != null && startGate.Id == targetGate.Id) return true;

            var adj = new Dictionary<string, List<string>>();
            foreach (RouteEdge e in edges)
            {
                if (!adj.TryGetValue(e.FromTileId, out List<string> list))
                {
                    list = new List<string>();
                    adj[e.FromTileId] = list;
                }
                list.Add(e.ToTileId);
            }

            var visited = new HashSet<string>();
            var queue = new Queue<string>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                string curr = queue.Dequeue();
                if (curr == target) return true;

                tileToGate.TryGetValue(curr, out Gate currGate);
                if (currGate != null && targetGate != null && currGate.Id == targetGate.Id) return true;

                if (!visited.Add(curr)) continue;

                var neighbors = new List<string>();
                if (currGate != null)
                {
                    foreach (string t in currGate.TriangleTileIds)
                    {
                        visited.Add(t);
                        if (adj.TryGetValue(t, out List<string> outList))
                        {
                            neighbors.AddRange(outList);
                        }
                    }
                }
                else if (adj.TryGetValue(curr, out List<string> outList))
                {
                    neighbors.AddRange(outList);
                }

                foreach (string n in neighbors)
                {
                    if (!visited.Contains(n)) queue.Enqueue(n);
                }
            }

            return false;
        }

        /// <summary>
        /// Auto-Trace algorithm for Simple Path:
        /// Treats entire 6-triangle Gate clusters as a single unified traversal node.
        /// Strictly enforces simple chain topology without loops or ambiguous branching.
        /// </summary>
        public static AutoTraceResult AutoTraceSimplePath(
            string startTileId,
            string endTileId,
            IReadOnlyList<string> candidateTileIds,
            IReadOnlyDictionary<string, List<string>> adjacency,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyList<Gate> gates = null)
        {
            if (string.IsNullOrEmpty(startTileId))
            {
                return new AutoTraceResult { Success = false, Error = "Auto-Trace requires a selected Start tile." };
            }
            if (string.IsNullOrEmpty(endTileId))
            {
                return new AutoTraceResult { Success = false, Error = "Auto-Trace requires a selected Endpoint tile." };
            }

            var candidatesSet = new HashSet<string>(candidateTileIds);
            if (!candidatesSet.Contains(startTileId))
            {
                return new AutoTraceResult { Success = false, Error = "Start tile must be included in the selected candidate set." };
            }
            if (!candidatesSet.Contains(endTileId))
            {
                return new AutoTraceResult { Success = false, Error = "Endpoint tile must be included in the selected candidate set." };
            }

            foreach (string id in candidateTileIds)
            {
                if (!tileMap.TryGetValue(id, out TriangleTile tile) || !tile.Enabled)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Candidate tile {id} is missing or disabled.",
                        ErrorTileId = id
                    };
                }
            }

            if (startTileId == endTileId)
            {
                if (candidateTileIds.Count > 1)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = "Start and End are the same tile, but multiple candidates were selected."
                    };
                }
                return new AutoTraceResult
                {
                    Success = true,
                    Edges = new List<RouteEdge>(),
                    TileIds = new List<string> { startTileId }
                };
            }

            var tileToGate = new Dictionary<string, Gate>();
            if (gates != null)
            {
                foreach (Gate g in gates)
                {
                    foreach (string tid in g.TriangleTileIds)
                    {
                        tileToGate[tid] = g;
                    }
                }
            }

            var tileToMetaId = new Dictionary<string, string>();
            var metaNodeToTiles = new Dictionary<string, List<string>>();

            foreach (string tid in candidateTileIds)
            {
                tileToGate.TryGetValue(tid, out Gate gate);
                string metaId = gate != null ? $"GATE_{gate.Id}" : tid;
                tileToMetaId[tid] = metaId;

                if (!metaNodeToTiles.TryGetValue(metaId, out List<string> members))
                {
                    members = new List<string>();
                    metaNodeToTiles[metaId] = members;
                }
                members.Add(tid);
            }

            string startMetaId = tileToMetaId[startTileId];
            string endMetaId = tileToMetaId[endTileId];

            var metaAdj = new Dictionary<string, HashSet<string>>();
            var connectingPairs = new Dictionary<string, (string FromTile, string ToTile)>();

            foreach (KeyValuePair<string, List<string>> kvp in metaNodeToTiles)
            {
                string metaId = kvp.Key;
                List<string> memberTiles = kvp.Value;

                if (!metaAdj.ContainsKey(metaId))
                {
                    metaAdj[metaId] = new HashSet<string>();
                }

                foreach (string u in memberTiles)
                {
                    if (!adjacency.TryGetValue(u, out List<string> rawNeighbors)) continue;
                    foreach (string v in rawNeighbors)
                    {
                        if (!candidatesSet.Contains(v)) continue;
                        string otherMetaId = tileToMetaId[v];
                        if (otherMetaId != metaId)
                        {
                            metaAdj[metaId].Add(otherMetaId);
                            string pairKey = $"{metaId}->{otherMetaId}";
                            if (!connectingPairs.ContainsKey(pairKey))
                            {
                                connectingPairs[pairKey] = (u, v);
                            }
                        }
                    }
                }
            }

            HashSet<string> startNeighbors = metaAdj.TryGetValue(startMetaId, out HashSet<string> sn) ? sn : new HashSet<string>();
            if (startNeighbors.Count == 0)
            {
                return new AutoTraceResult
                {
                    Success = false,
                    Error = $"Start tile {startTileId} is disconnected from other candidate tiles.",
                    ErrorTileId = startTileId
                };
            }
            if (startNeighbors.Count > 1)
            {
                return new AutoTraceResult
                {
                    Success = false,
                    Error = $"Auto-Trace found a branch at Start position (has {startNeighbors.Count} candidate paths). Choose a route manually or switch to Branching Path.",
                    ErrorTileId = startTileId
                };
            }

            HashSet<string> endNeighbors = metaAdj.TryGetValue(endMetaId, out HashSet<string> en) ? en : new HashSet<string>();
            if (endNeighbors.Count == 0)
            {
                return new AutoTraceResult
                {
                    Success = false,
                    Error = $"Endpoint tile {endTileId} is disconnected from other candidate tiles.",
                    ErrorTileId = endTileId
                };
            }
            if (endNeighbors.Count > 1)
            {
                return new AutoTraceResult
                {
                    Success = false,
                    Error = $"Auto-Trace found a branch at Endpoint position (has {endNeighbors.Count} candidate paths).",
                    ErrorTileId = endTileId
                };
            }

            foreach (string metaId in metaNodeToTiles.Keys)
            {
                if (metaId == startMetaId || metaId == endMetaId) continue;
                int deg = metaAdj.TryGetValue(metaId, out HashSet<string> adjSet) ? adjSet.Count : 0;
                string representativeTileId = metaNodeToTiles[metaId][0];
                string kindLabel = metaId.StartsWith("GATE_", StringComparison.Ordinal) ? "Gate" : "tile";

                if (deg == 0)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Candidate {kindLabel} is completely disconnected from the route.",
                        ErrorTileId = representativeTileId
                    };
                }
                if (deg == 1)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Dead-end candidate {kindLabel} found. All intermediate steps must have exactly 2 connections.",
                        ErrorTileId = representativeTileId
                    };
                }
                if (deg > 2)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Auto-Trace found a branch at {kindLabel} (connected to {deg} candidates). Choose a route manually or enable Branching Path mode.",
                        ErrorTileId = representativeTileId
                    };
                }
            }

            var metaSequence = new List<string> { startMetaId };
            var visitedMeta = new HashSet<string> { startMetaId };
            string currentMeta = startMetaId;
            string prevMeta = null;

            while (currentMeta != endMetaId)
            {
                var nextCandidates = new List<string>();
                if (metaAdj.TryGetValue(currentMeta, out HashSet<string> neighbors))
                {
                    foreach (string n in neighbors)
                    {
                        if (n != prevMeta) nextCandidates.Add(n);
                    }
                }

                if (nextCandidates.Count != 1)
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Ambiguity at {currentMeta}: cannot determine single forward path.",
                        ErrorTileId = metaNodeToTiles.TryGetValue(currentMeta, out List<string> list) && list.Count > 0 ? list[0] : null
                    };
                }

                string nextMeta = nextCandidates[0];
                if (visitedMeta.Contains(nextMeta))
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Auto-Trace detected a loop involving {nextMeta}. Simple Path mode does not support loops.",
                        ErrorTileId = metaNodeToTiles.TryGetValue(nextMeta, out List<string> list) && list.Count > 0 ? list[0] : null
                    };
                }

                visitedMeta.Add(nextMeta);
                metaSequence.Add(nextMeta);
                prevMeta = currentMeta;
                currentMeta = nextMeta;
            }

            if (visitedMeta.Count != metaNodeToTiles.Count)
            {
                string unvisitedTile = null;
                foreach (string m in metaNodeToTiles.Keys)
                {
                    if (!visitedMeta.Contains(m))
                    {
                        unvisitedTile = metaNodeToTiles[m].Count > 0 ? metaNodeToTiles[m][0] : m;
                        break;
                    }
                }
                return new AutoTraceResult
                {
                    Success = false,
                    Error = "Disconnected candidate tiles found. Every selected candidate must belong to the Start-to-End chain.",
                    ErrorTileId = unvisitedTile
                };
            }

            var derivedTileIds = new List<string> { startTileId };
            var derivedEdges = new List<RouteEdge>();
            string currentConcreteTile = startTileId;

            for (int i = 0; i < metaSequence.Count - 1; i++)
            {
                string fromMeta = metaSequence[i];
                string toMeta = metaSequence[i + 1];
                string pairKey = $"{fromMeta}->{toMeta}";
                if (!connectingPairs.TryGetValue(pairKey, out var pair))
                {
                    return new AutoTraceResult
                    {
                        Success = false,
                        Error = $"Missing connection between {fromMeta} and {toMeta}."
                    };
                }

                bool isFromGate = fromMeta.StartsWith("GATE_", StringComparison.Ordinal);
                bool isToGate = toMeta.StartsWith("GATE_", StringComparison.Ordinal);
                string fromId = isFromGate ? currentConcreteTile : pair.FromTile;

                derivedEdges.Add(new RouteEdge
                {
                    Id = $"edge_{fromId}_{pair.ToTile}",
                    FromTileId = fromId,
                    ToTileId = pair.ToTile,
                    Direction = RouteDirection.forward,
                    ConnectionType = (isFromGate || isToGate) ? "special-object-transition" : "triangle-adjacency",
                    SpecialObjectId = isFromGate
                        ? fromMeta.Replace("GATE_", "")
                        : (isToGate ? toMeta.Replace("GATE_", "") : null)
                });
                derivedTileIds.Add(pair.ToTile);
                currentConcreteTile = pair.ToTile;
            }

            if (currentConcreteTile != endTileId && !endMetaId.StartsWith("GATE_", StringComparison.Ordinal))
            {
                derivedEdges.Add(new RouteEdge
                {
                    Id = $"edge_{currentConcreteTile}_{endTileId}",
                    FromTileId = currentConcreteTile,
                    ToTileId = endTileId,
                    Direction = RouteDirection.forward,
                    ConnectionType = "special-object-transition",
                    SpecialObjectId = endMetaId.Replace("GATE_", "")
                });
                derivedTileIds.Add(endTileId);
            }

            return new AutoTraceResult
            {
                Success = true,
                Edges = derivedEdges,
                TileIds = derivedTileIds
            };
        }

        /// <summary>
        /// Generates human-readable step labels for a Simple Path.
        /// </summary>
        public static Dictionary<string, string> GetStepLabels(
            IReadOnlyList<string> tileIds,
            string startTileId,
            string endTileId = null)
        {
            var map = new Dictionary<string, string>();
            for (int i = 0; i < tileIds.Count; i++)
            {
                string id = tileIds[i];
                if (i == 0)
                {
                    map[id] = "START";
                }
                else if (i == tileIds.Count - 1 && id == endTileId)
                {
                    map[id] = "END";
                }
                else
                {
                    map[id] = i.ToString();
                }
            }
            return map;
        }
    }
}
