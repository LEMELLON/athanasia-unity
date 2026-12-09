using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Newtonsoft.Json;

namespace Athanasia.Core.Map
{
    public class BoardInvariantsResult
    {
        public bool Valid { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    public static class BoardAdapter
    {
        private static readonly string[] RealmOrder =
        {
            "Talvaris",
            "Liyabarya",
            "Alonawon",
            "Himaraya",
            "Aetherya"
        };

        /// <summary>
        /// Computes a deterministic content hash of the map definition.
        /// </summary>
        public static string ComputeMapContentHash(MapDefinition map)
        {
            var routeSummaries = new List<object>(map.Routes.Count);
            foreach (RouteDefinition r in map.Routes)
            {
                routeSummaries.Add(new
                {
                    id = r.Id,
                    edges = r.Edges,
                    tileIds = r.TileIds
                });
            }

            string payload = JsonConvert.SerializeObject(new
            {
                schemaVersion = map.SchemaVersion,
                mapId = map.MapId,
                name = map.Name,
                tilesCount = map.TriangleTiles.Count,
                gatesCount = map.Gates.Count,
                activeRouteId = map.ActiveRouteId,
                routes = routeSummaries
            });

            uint h1 = 0xdeadbeefu;
            uint h2 = 0x41c64e6du;
            for (int i = 0; i < payload.Length; i++)
            {
                uint ch = payload[i];
                h1 = unchecked((h1 ^ ch) * 2654435761u);
                h2 = unchecked((h2 ^ ch) * 1597334677u);
            }
            h1 = unchecked(((h1 ^ (h1 >> 16)) * 2246822507u) ^ ((h2 ^ (h2 >> 13)) * 3266489909u));
            h2 = unchecked(((h2 ^ (h2 >> 16)) * 2246822507u) ^ ((h1 ^ (h1 >> 13)) * 3266489909u));

            ulong hashVal = ((ulong)(h2 & 2097151u) << 32) | h1;
            return "athanasia_" + hashVal.ToString("x");
        }

        /// <summary>
        /// Validates the required map invariants:
        /// 1. Exactly 1 starting_gate with Pahiwatig off, 1 to 4 guardian_gates
        /// 2. Aetherya has 24 triangles and is the destination
        /// </summary>
        public static BoardInvariantsResult ValidateBoardInvariants(MapDefinition map)
        {
            var errors = new List<string>();

            var startingGates = new List<Gate>();
            var guardianGates = new List<Gate>();
            foreach (Gate g in map.Gates)
            {
                if (g.Kind == GateKind.starting_gate) startingGates.Add(g);
                else if (g.Kind == GateKind.guardian_gate) guardianGates.Add(g);
            }

            if (startingGates.Count != 1)
            {
                errors.Add($"Map must have exactly 1 starting_gate, found {startingGates.Count}");
            }
            else if (startingGates[0].PahiwatigEnabled)
            {
                errors.Add("Starting gate must have pahiwatigEnabled: false");
            }

            if (guardianGates.Count < 1 || guardianGates.Count > 4)
            {
                errors.Add($"Map should have 1 to 4 guardian_gates, found {guardianGates.Count}");
            }

            HulingHamonRegion aetheryaRegion = null;
            foreach (HulingHamonRegion h in map.HulingHamonRegions)
            {
                if (h.IsFinalDestination)
                {
                    aetheryaRegion = h;
                    break;
                }
            }

            if (aetheryaRegion == null)
            {
                errors.Add("Map must have an Aetherya region with isFinalDestination: true");
            }
            else if (aetheryaRegion.TriangleTileIds.Count != 24)
            {
                errors.Add($"Aetherya region must have exactly 24 triangles, found {aetheryaRegion.TriangleTileIds.Count}");
            }

            return new BoardInvariantsResult
            {
                Valid = errors.Count == 0,
                Errors = errors
            };
        }

        /// <summary>
        /// Compiles a MapDefinition into an ordered list of BoardSpaces:
        /// - Index 0: Starting Gate threshold (uncounted)
        /// - Index 1 to N-1: Linear movement spaces (Daan, Pagsubok, Kapalaran, Guardian Gates 1 to 4)
        /// - Index N: Aetherya / Huling Hamon final gate
        /// </summary>
        public static Board BuildBoard(MapDefinition map)
        {
            var tileMap = new Dictionary<string, TriangleTile>(map.TriangleTiles.Count);
            foreach (TriangleTile t in map.TriangleTiles)
            {
                tileMap[t.Id] = t;
            }

            var gateMap = new Dictionary<string, Gate>(map.Gates.Count);
            Gate startingGate = null;
            foreach (Gate g in map.Gates)
            {
                gateMap[g.Id] = g;
                if (startingGate == null && g.Kind == GateKind.starting_gate)
                {
                    startingGate = g;
                }
            }
            if (startingGate == null && map.Gates.Count > 0)
            {
                startingGate = map.Gates[0];
            }

            HulingHamonRegion aetheryaRegion = null;
            foreach (HulingHamonRegion h in map.HulingHamonRegions)
            {
                if (h.IsFinalDestination)
                {
                    aetheryaRegion = h;
                    break;
                }
            }
            if (aetheryaRegion == null && map.HulingHamonRegions.Count > 0)
            {
                aetheryaRegion = map.HulingHamonRegions[0];
            }

            Point2D GetTilesCenter(IReadOnlyList<string> tileIds)
            {
                if (tileIds == null) return new Point2D { X = 500.0, Y = 350.0 };
                double sumX = 0.0;
                double sumY = 0.0;
                int count = 0;
                foreach (string tid in tileIds)
                {
                    if (tileMap.TryGetValue(tid, out TriangleTile tile) && tile.Center != null)
                    {
                        sumX += tile.Center.X;
                        sumY += tile.Center.Y;
                        count++;
                    }
                }
                return count > 0
                    ? new Point2D { X = sumX / count, Y = sumY / count }
                    : new Point2D { X = 500.0, Y = 350.0 };
            }

            var spaces = new List<BoardSpace>();

            Point2D startCenter = startingGate != null
                ? GetTilesCenter(startingGate.TriangleTileIds)
                : new Point2D { X = 100.0, Y = 150.0 };

            var space0 = new BoardSpace
            {
                Index = 0,
                GateId = startingGate?.Id,
                Kind = SpaceKind.start,
                RealmIndex = 0,
                RealmName = "Talvaris",
                Label = "Starting Gate (Bungad)",
                Coordinates = startCenter,
                TriangleTileIds = startingGate != null ? new List<string>(startingGate.TriangleTileIds) : null
            };
            spaces.Add(space0);

            List<string> routeTileIds = DeriveRouteSequence(map, startingGate, aetheryaRegion);

            int currentGuardianGateOrder = 0;
            int currentRealmIndex = 0;
            var processedGateIds = new HashSet<string>();
            if (startingGate != null) processedGateIds.Add(startingGate.Id);

            int spaceIndex = 1;

            foreach (string tid in routeTileIds)
            {
                if (!tileMap.TryGetValue(tid, out TriangleTile tile)) continue;

                if (tile.IsStartingGateCell == true ||
                    (startingGate != null && startingGate.TriangleTileIds.Contains(tid)))
                {
                    continue;
                }

                string gateId = null;
                foreach (string gid in tile.GateIds)
                {
                    if (gateMap.TryGetValue(gid, out Gate g) && g.Kind == GateKind.guardian_gate)
                    {
                        gateId = gid;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(gateId))
                {
                    if (processedGateIds.Add(gateId))
                    {
                        currentGuardianGateOrder++;
                        currentRealmIndex = Math.Min(currentGuardianGateOrder, 4);

                        Gate gate = gateMap[gateId];
                        Point2D gateCenter = GetTilesCenter(gate.TriangleTileIds);

                        spaces.Add(new BoardSpace
                        {
                            Index = spaceIndex++,
                            GateId = gate.Id,
                            Kind = SpaceKind.guardian_gate,
                            GateOrder = currentGuardianGateOrder,
                            RealmIndex = currentRealmIndex,
                            RealmName = currentRealmIndex < RealmOrder.Length ? RealmOrder[currentRealmIndex] : "Talvaris",
                            Label = !string.IsNullOrEmpty(gate.Name) ? gate.Name : $"Pintuan {currentGuardianGateOrder}",
                            Coordinates = gateCenter,
                            TriangleTileIds = new List<string>(gate.TriangleTileIds)
                        });
                    }
                    continue;
                }

                if (tile.IsAetherya == true ||
                    (aetheryaRegion != null && aetheryaRegion.TriangleTileIds.Contains(tid)))
                {
                    continue;
                }

                SpaceKind kind = SpaceKind.daan;
                if (tile.TileType == GameplayTileType.pagsubok) kind = SpaceKind.pagsubok;
                else if (tile.TileType == GameplayTileType.kapalaran) kind = SpaceKind.kapalaran;
                else if (tile.TileType == GameplayTileType.daan) kind = SpaceKind.daan;

                spaces.Add(new BoardSpace
                {
                    Index = spaceIndex++,
                    TileId = tile.Id,
                    Kind = kind,
                    RealmIndex = currentRealmIndex,
                    RealmName = currentRealmIndex < RealmOrder.Length ? RealmOrder[currentRealmIndex] : "Talvaris",
                    Label = !string.IsNullOrEmpty(tile.Label)
                        ? tile.Label
                        : $"{kind.ToString().ToUpperInvariant()} Space {spaceIndex - 1}",
                    Coordinates = tile.Center ?? new Point2D { X = 0.0, Y = 0.0 },
                    TriangleTileIds = new List<string> { tile.Id }
                });
            }

            if (spaces.Count < 2)
            {
                TriangleTile fallbackTile = null;
                foreach (TriangleTile t in map.TriangleTiles)
                {
                    if (t.IsStartingGateCell != true && t.IsAetherya != true)
                    {
                        fallbackTile = t;
                        break;
                    }
                }

                Point2D aetheryaFallbackCenter = aetheryaRegion != null
                    ? GetTilesCenter(aetheryaRegion.TriangleTileIds)
                    : new Point2D { X = 500.0, Y = 350.0 };

                spaces.Add(new BoardSpace
                {
                    Index = spaceIndex++,
                    TileId = fallbackTile?.Id,
                    Kind = SpaceKind.daan,
                    RealmIndex = 0,
                    RealmName = "Talvaris",
                    Label = !string.IsNullOrEmpty(fallbackTile?.Label) ? fallbackTile.Label : "Daan ng Talvaris",
                    Coordinates = fallbackTile?.Center ?? new Point2D
                    {
                        X = (startCenter.X + aetheryaFallbackCenter.X) / 2.0,
                        Y = (startCenter.Y + aetheryaFallbackCenter.Y) / 2.0
                    },
                    TriangleTileIds = fallbackTile != null ? new List<string> { fallbackTile.Id } : new List<string>()
                });
            }

            Point2D aetheryaCenter = aetheryaRegion != null
                ? GetTilesCenter(aetheryaRegion.TriangleTileIds)
                : new Point2D { X = 500.0, Y = 350.0 };

            var finalSpace = new BoardSpace
            {
                Index = spaceIndex,
                Kind = SpaceKind.aetherya,
                RealmIndex = 4,
                RealmName = "Aetherya",
                Label = "Aetherya (Huling Hamon)",
                Coordinates = aetheryaCenter,
                TriangleTileIds = aetheryaRegion != null ? new List<string>(aetheryaRegion.TriangleTileIds) : null
            };
            spaces.Add(finalSpace);

            var guardianGateSpaces = new List<BoardSpace>();
            foreach (BoardSpace s in spaces)
            {
                if (s.Kind == SpaceKind.guardian_gate) guardianGateSpaces.Add(s);
            }

            return new Board
            {
                Spaces = spaces,
                ContentHash = ComputeMapContentHash(map),
                MapName = !string.IsNullOrEmpty(map.Name) ? map.Name : "ATHANASIA: Ang Hiwaga ng Diwa",
                SchemaVersion = map.SchemaVersion != 0 ? map.SchemaVersion : 2,
                StartingGateSpace = space0,
                AetheryaSpace = finalSpace,
                GuardianGateSpaces = guardianGateSpaces
            };
        }

        /// <summary>
        /// Derives a robust, sequential path from Starting Gate through Guardian Gates (1 to 4) to Aetherya.
        /// </summary>
        public static List<string> DeriveRouteSequence(
            MapDefinition map,
            Gate startingGate = null,
            HulingHamonRegion aetheryaRegion = null)
        {
            var tileMap = new Dictionary<string, TriangleTile>(map.TriangleTiles.Count);
            foreach (TriangleTile t in map.TriangleTiles)
            {
                tileMap[t.Id] = t;
            }

            RouteDefinition activeRoute = null;
            foreach (RouteDefinition r in map.Routes)
            {
                if (r.Id == map.ActiveRouteId)
                {
                    activeRoute = r;
                    break;
                }
            }
            if (activeRoute == null && map.Routes.Count > 0)
            {
                activeRoute = map.Routes[0];
            }

            var aetheryaSet = new HashSet<string>(aetheryaRegion?.TriangleTileIds ?? new List<string>());

            var guardianGates = new List<Gate>();
            foreach (Gate g in map.Gates)
            {
                if (g.Kind == GateKind.guardian_gate) guardianGates.Add(g);
            }

            Point2D startRef = new Point2D { X = 0.0, Y = 0.0 };
            if (startingGate != null && startingGate.TriangleTileIds.Count > 0 &&
                tileMap.TryGetValue(startingGate.TriangleTileIds[0], out TriangleTile srTile) &&
                srTile.Center != null)
            {
                startRef = srTile.Center;
            }

            guardianGates.Sort((a, b) =>
            {
                int posA = a.RoutePosition ?? 0;
                int posB = b.RoutePosition ?? 0;
                if (posA != posB)
                {
                    return (a.RoutePosition ?? 99).CompareTo(b.RoutePosition ?? 99);
                }

                Point2D aPos = (a.TriangleTileIds.Count > 0 && tileMap.TryGetValue(a.TriangleTileIds[0], out TriangleTile ta) && ta.Center != null)
                    ? ta.Center
                    : new Point2D { X = 0.0, Y = 0.0 };
                Point2D bPos = (b.TriangleTileIds.Count > 0 && tileMap.TryGetValue(b.TriangleTileIds[0], out TriangleTile tb) && tb.Center != null)
                    ? tb.Center
                    : new Point2D { X = 0.0, Y = 0.0 };

                double distA = Math.Sqrt((aPos.X - startRef.X) * (aPos.X - startRef.X) + (aPos.Y - startRef.Y) * (aPos.Y - startRef.Y));
                double distB = Math.Sqrt((bPos.X - startRef.X) * (bPos.X - startRef.X) + (bPos.Y - startRef.Y) * (bPos.Y - startRef.Y));
                return distA.CompareTo(distB);
            });

            // 1. Explicit tileIds check
            if (activeRoute != null && activeRoute.TileIds != null && activeRoute.TileIds.Count > 2)
            {
                var valid = new List<string>();
                foreach (string tid in activeRoute.TileIds)
                {
                    if (tileMap.ContainsKey(tid)) valid.Add(tid);
                }
                var validSet = new HashSet<string>(valid);

                bool coversAllGuardianGates = true;
                foreach (Gate g in guardianGates)
                {
                    bool covered = false;
                    foreach (string gtid in g.TriangleTileIds)
                    {
                        if (validSet.Contains(gtid))
                        {
                            covered = true;
                            break;
                        }
                    }
                    if (!covered)
                    {
                        coversAllGuardianGates = false;
                        break;
                    }
                }

                int walkableCount = 0;
                foreach (string tid in valid)
                {
                    bool inStart = startingGate != null && startingGate.TriangleTileIds.Contains(tid);
                    if (!aetheryaSet.Contains(tid) && !inStart)
                    {
                        walkableCount++;
                    }
                }

                if (coversAllGuardianGates && walkableCount >= 2)
                {
                    return valid;
                }
            }

            // Weighted adjacency graph
            var weightedGraph = new Dictionary<string, Dictionary<string, int>>();
            void AddWeightedEdge(string u, string v, int cost)
            {
                if (!weightedGraph.TryGetValue(u, out Dictionary<string, int> uMap))
                {
                    uMap = new Dictionary<string, int>();
                    weightedGraph[u] = uMap;
                }
                if (!weightedGraph.TryGetValue(v, out Dictionary<string, int> vMap))
                {
                    vMap = new Dictionary<string, int>();
                    weightedGraph[v] = vMap;
                }
                if (!uMap.TryGetValue(v, out int prevUV) || cost < prevUV) uMap[v] = cost;
                if (!vMap.TryGetValue(u, out int prevVU) || cost < prevVU) vMap[u] = cost;
            }

            foreach (Gate gate in map.Gates)
            {
                var validGateTiles = new List<string>();
                foreach (string tid in gate.TriangleTileIds)
                {
                    if (tileMap.ContainsKey(tid)) validGateTiles.Add(tid);
                }
                for (int i = 0; i < validGateTiles.Count; i++)
                {
                    for (int j = i + 1; j < validGateTiles.Count; j++)
                    {
                        AddWeightedEdge(validGateTiles[i], validGateTiles[j], 0);
                    }
                }
            }

            if (activeRoute?.Edges != null)
            {
                foreach (RouteEdge edge in activeRoute.Edges)
                {
                    if (tileMap.ContainsKey(edge.FromTileId) && tileMap.ContainsKey(edge.ToTileId))
                    {
                        AddWeightedEdge(edge.FromTileId, edge.ToTileId, 0);
                    }
                }
            }

            if (map.Adjacency != null)
            {
                foreach (KeyValuePair<string, List<string>> kvp in map.Adjacency)
                {
                    if (!tileMap.ContainsKey(kvp.Key)) continue;
                    foreach (string n in kvp.Value)
                    {
                        if (tileMap.ContainsKey(n))
                        {
                            AddWeightedEdge(kvp.Key, n, 1);
                        }
                    }
                }
            }

            string startTileId = !string.IsNullOrEmpty(startingGate?.TriggerTileId)
                ? startingGate.TriggerTileId
                : (startingGate != null && startingGate.TriangleTileIds.Count > 0
                    ? startingGate.TriangleTileIds[0]
                    : (!string.IsNullOrEmpty(activeRoute?.StartTileId)
                        ? activeRoute.StartTileId
                        : (map.TriangleTiles.Count > 0 ? map.TriangleTiles[0].Id : null)));

            string endTileId = !string.IsNullOrEmpty(aetheryaRegion?.EntryTriggerTileId)
                ? aetheryaRegion.EntryTriggerTileId
                : (!string.IsNullOrEmpty(activeRoute?.EndTileId)
                    ? activeRoute.EndTileId
                    : (aetheryaRegion != null && aetheryaRegion.TriangleTileIds.Count > 0
                        ? aetheryaRegion.TriangleTileIds[0]
                        : null));

            var waypoints = new List<string>();
            if (!string.IsNullOrEmpty(startTileId) && tileMap.ContainsKey(startTileId))
            {
                waypoints.Add(startTileId);
            }

            foreach (Gate g in guardianGates)
            {
                string gTile = !string.IsNullOrEmpty(g.TriggerTileId) ? g.TriggerTileId : null;
                if (string.IsNullOrEmpty(gTile))
                {
                    foreach (string id in g.TriangleTileIds)
                    {
                        if (tileMap.ContainsKey(id))
                        {
                            gTile = id;
                            break;
                        }
                    }
                }
                if (!string.IsNullOrEmpty(gTile) && !waypoints.Contains(gTile))
                {
                    waypoints.Add(gTile);
                }
            }

            if (!string.IsNullOrEmpty(endTileId) && tileMap.ContainsKey(endTileId) && !waypoints.Contains(endTileId))
            {
                waypoints.Add(endTileId);
            }

            List<string> ShortestPath(string fromId, string toId, bool isFinalLeg)
            {
                if (fromId == toId) return new List<string> { fromId };

                var dist = new Dictionary<string, int> { [fromId] = 0 };
                var parent = new Dictionary<string, string>();
                var deque = new List<string> { fromId };

                while (deque.Count > 0)
                {
                    int bestIdx = 0;
                    int bestDist = dist.TryGetValue(deque[0], out int d0) ? d0 : int.MaxValue;
                    for (int i = 1; i < deque.Count; i++)
                    {
                        int d = dist.TryGetValue(deque[i], out int di) ? di : int.MaxValue;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestIdx = i;
                        }
                    }

                    string curr = deque[bestIdx];
                    deque.RemoveAt(bestIdx);

                    if (curr == toId)
                    {
                        var path = new List<string>();
                        string step = toId;
                        while (!string.IsNullOrEmpty(step))
                        {
                            path.Insert(0, step);
                            parent.TryGetValue(step, out step);
                        }
                        return path;
                    }

                    if (weightedGraph.TryGetValue(curr, out Dictionary<string, int> neighbors))
                    {
                        foreach (KeyValuePair<string, int> kvp in neighbors)
                        {
                            string n = kvp.Key;
                            int baseCost = kvp.Value;
                            int aetheryaPenalty = (!isFinalLeg && n != toId && aetheryaSet.Contains(n)) ? 10 : 0;
                            int nextDist = bestDist + baseCost + aetheryaPenalty;
                            int prevDist = dist.TryGetValue(n, out int pd) ? pd : int.MaxValue;
                            if (nextDist < prevDist)
                            {
                                dist[n] = nextDist;
                                parent[n] = curr;
                                deque.Add(n);
                            }
                        }
                    }
                }

                if (!tileMap.TryGetValue(fromId, out TriangleTile fromTile) ||
                    !tileMap.TryGetValue(toId, out TriangleTile toTile) ||
                    fromTile.Center == null || toTile.Center == null)
                {
                    return new List<string> { fromId, toId };
                }

                var allTiles = new List<TriangleTile>();
                foreach (TriangleTile t in tileMap.Values)
                {
                    if (t.Id != fromId && t.Id != toId && t.IsAetherya != true && t.IsStartingGateCell != true && t.Center != null)
                    {
                        allTiles.Add(t);
                    }
                }

                allTiles.Sort((a, b) =>
                {
                    double distA =
                        Math.Sqrt((a.Center.X - fromTile.Center.X) * (a.Center.X - fromTile.Center.X) + (a.Center.Y - fromTile.Center.Y) * (a.Center.Y - fromTile.Center.Y)) +
                        Math.Sqrt((a.Center.X - toTile.Center.X) * (a.Center.X - toTile.Center.X) + (a.Center.Y - toTile.Center.Y) * (a.Center.Y - toTile.Center.Y));
                    double distB =
                        Math.Sqrt((b.Center.X - fromTile.Center.X) * (b.Center.X - fromTile.Center.X) + (b.Center.Y - fromTile.Center.Y) * (b.Center.Y - fromTile.Center.Y)) +
                        Math.Sqrt((b.Center.X - toTile.Center.X) * (b.Center.X - toTile.Center.X) + (b.Center.Y - toTile.Center.Y) * (b.Center.Y - toTile.Center.Y));
                    return distA.CompareTo(distB);
                });

                var result = new List<string> { fromId };
                int bridgeCount = Math.Min(3, allTiles.Count);
                for (int i = 0; i < bridgeCount; i++)
                {
                    result.Add(allTiles[i].Id);
                }
                result.Add(toId);
                return result;
            }

            var fullSequence = new List<string>();
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                bool isFinalLeg = i == waypoints.Count - 2;
                List<string> segment = ShortestPath(waypoints[i], waypoints[i + 1], isFinalLeg);
                foreach (string s in segment)
                {
                    if (fullSequence.Count == 0 || fullSequence[fullSequence.Count - 1] != s)
                    {
                        fullSequence.Add(s);
                    }
                }
            }

            int nonGateWalkable = 0;
            foreach (string tid in fullSequence)
            {
                bool inStart = startingGate != null && startingGate.TriangleTileIds.Contains(tid);
                if (!aetheryaSet.Contains(tid) && !inStart)
                {
                    nonGateWalkable++;
                }
            }
            if (nonGateWalkable >= 1)
            {
                return fullSequence;
            }

            Point2D startPos = (!string.IsNullOrEmpty(startTileId) && tileMap.TryGetValue(startTileId, out TriangleTile st) && st.Center != null)
                ? st.Center
                : new Point2D { X = 0.0, Y = 0.0 };

            var fallback = new List<TriangleTile>();
            foreach (TriangleTile t in map.TriangleTiles)
            {
                if (t.IsStartingGateCell != true && t.IsAetherya != true)
                {
                    fallback.Add(t);
                }
            }

            fallback.Sort((a, b) =>
            {
                Point2D ca = a.Center ?? new Point2D { X = 0.0, Y = 0.0 };
                Point2D cb = b.Center ?? new Point2D { X = 0.0, Y = 0.0 };
                double distA = Math.Sqrt((ca.X - startPos.X) * (ca.X - startPos.X) + (ca.Y - startPos.Y) * (ca.Y - startPos.Y));
                double distB = Math.Sqrt((cb.X - startPos.X) * (cb.X - startPos.X) + (cb.Y - startPos.Y) * (cb.Y - startPos.Y));
                return distA.CompareTo(distB);
            });

            var fallbackIds = new List<string>(fallback.Count);
            foreach (TriangleTile t in fallback) fallbackIds.Add(t.Id);
            return fallbackIds;
        }
    }
}
