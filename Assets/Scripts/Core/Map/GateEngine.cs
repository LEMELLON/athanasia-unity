using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Map
{
    public class GateValidationResult
    {
        public bool Valid { get; set; }
        public string Message { get; set; }
        public string CentralVertexId { get; set; }
        public List<string> BoundaryVertexIds { get; set; }
    }

    public class GateCreationOptions
    {
        public string RealmFromId { get; set; }
        public string RealmToId { get; set; }
        public string TriggerTileId { get; set; }
        public GateState? State { get; set; }
        public string InteractionType { get; set; }
        public string GmNotes { get; set; }
    }

    public class CreateGateResult
    {
        public Gate Gate { get; set; }
        public string Error { get; set; }
    }

    public class GateCollisionResult
    {
        public bool Valid { get; set; }
        public string Reason { get; set; }
    }

    public class RelocateGateResult
    {
        public bool Success { get; set; }
        public Gate UpdatedGate { get; set; }
        public List<TriangleTile> NewTiles { get; set; }
        public List<TriangleTile> UpdatedTiles { get; set; }
        public List<string> DeletedTileIds { get; set; }
        public string Error { get; set; }
    }

    public class PlaceGateResult
    {
        public bool Success { get; set; }
        public Gate Gate { get; set; }
        public List<TriangleTile> NewTiles { get; set; }
        public string Error { get; set; }
    }

    public static class GateEngine
    {
        public static int CountGuardianGates(IReadOnlyList<Gate> gates)
        {
            if (gates == null) return 0;
            int count = 0;
            foreach (Gate g in gates)
            {
                if (g.Kind == GateKind.guardian_gate) count++;
            }
            return count;
        }

        public static Gate GetStartingGate(IReadOnlyList<Gate> gates)
        {
            if (gates == null) return null;
            foreach (Gate g in gates)
            {
                if (g.Kind == GateKind.starting_gate) return g;
            }
            return null;
        }

        /// <summary>
        /// Validates whether 6 given triangles form a valid hexagonal footprint.
        /// </summary>
        public static GateValidationResult ValidateGateFootprint(
            IReadOnlyList<string> tileIds,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyDictionary<string, GridVertex> vertexMap)
        {
            if (tileIds == null || tileIds.Count != 6)
            {
                int count = tileIds?.Count ?? 0;
                return new GateValidationResult
                {
                    Valid = false,
                    Message = $"A Gate must have exactly 6 triangles. Received {count}."
                };
            }

            var uniqueIds = new HashSet<string>(tileIds);
            if (uniqueIds.Count != 6)
            {
                return new GateValidationResult
                {
                    Valid = false,
                    Message = "The 6 selected triangles must all be distinct."
                };
            }

            var selectedTiles = new List<TriangleTile>(6);
            foreach (string id in tileIds)
            {
                if (!tileMap.TryGetValue(id, out TriangleTile tile))
                {
                    return new GateValidationResult
                    {
                        Valid = false,
                        Message = $"Triangle tile {id} does not exist."
                    };
                }
                if (!tile.Enabled)
                {
                    return new GateValidationResult
                    {
                        Valid = false,
                        Message = $"Triangle tile {id} is disabled."
                    };
                }
                selectedTiles.Add(tile);
            }

            var vertexCounts = new Dictionary<string, int>();
            foreach (TriangleTile tile in selectedTiles)
            {
                foreach (string v in tile.VertexIds)
                {
                    vertexCounts.TryGetValue(v, out int current);
                    vertexCounts[v] = current + 1;
                }
            }

            var centralVertices = new List<string>();
            var boundaryVertices = new List<string>();

            foreach (KeyValuePair<string, int> kvp in vertexCounts)
            {
                if (kvp.Value == 6)
                {
                    centralVertices.Add(kvp.Key);
                }
                else if (kvp.Value == 2)
                {
                    boundaryVertices.Add(kvp.Key);
                }
                else
                {
                    return new GateValidationResult
                    {
                        Valid = false,
                        Message = $"Invalid arrangement: vertex {kvp.Key} appears in {kvp.Value} triangles. Expected 6 (center) or 2 (perimeter)."
                    };
                }
            }

            if (centralVertices.Count != 1)
            {
                return new GateValidationResult
                {
                    Valid = false,
                    Message = $"The 6 triangles must meet at exactly 1 central vertex. Found {centralVertices.Count}."
                };
            }

            if (boundaryVertices.Count != 6)
            {
                return new GateValidationResult
                {
                    Valid = false,
                    Message = $"A hexagonal footprint must have exactly 6 perimeter vertices. Found {boundaryVertices.Count}."
                };
            }

            string centerId = centralVertices[0];
            if (!vertexMap.TryGetValue(centerId, out GridVertex centerVertex) || centerVertex.Position == null)
            {
                return new GateValidationResult
                {
                    Valid = false,
                    Message = $"Central vertex {centerId} position missing."
                };
            }

            Point2D centerPos = centerVertex.Position;
            var sortedBoundary = new List<string>(boundaryVertices);
            sortedBoundary.Sort((a, b) =>
            {
                if (!vertexMap.TryGetValue(a, out GridVertex va) || va.Position == null ||
                    !vertexMap.TryGetValue(b, out GridVertex vb) || vb.Position == null)
                {
                    return 0;
                }
                double angleA = Math.Atan2(va.Position.Y - centerPos.Y, va.Position.X - centerPos.X);
                double angleB = Math.Atan2(vb.Position.Y - centerPos.Y, vb.Position.X - centerPos.X);
                return angleA.CompareTo(angleB);
            });

            var edgeCounts = new Dictionary<string, int>();
            foreach (TriangleTile tile in selectedTiles)
            {
                string v1 = tile.VertexIds[0];
                string v2 = tile.VertexIds[1];
                string v3 = tile.VertexIds[2];

                string[] edges =
                {
                    TriangularLattice.BuildCanonicalEdgeKey(v1, v2),
                    TriangularLattice.BuildCanonicalEdgeKey(v2, v3),
                    TriangularLattice.BuildCanonicalEdgeKey(v3, v1)
                };

                foreach (string e in edges)
                {
                    edgeCounts.TryGetValue(e, out int current);
                    edgeCounts[e] = current + 1;
                }
            }

            int interiorEdges = 0;
            int perimeterEdges = 0;
            foreach (int count in edgeCounts.Values)
            {
                if (count == 2) interiorEdges++;
                else if (count == 1) perimeterEdges++;
            }

            if (interiorEdges != 6 || perimeterEdges != 6)
            {
                return new GateValidationResult
                {
                    Valid = false,
                    Message = $"Topological check failed: expected 6 inner edges and 6 outer edges. Found {interiorEdges} inner, {perimeterEdges} outer."
                };
            }

            return new GateValidationResult
            {
                Valid = true,
                CentralVertexId = centerId,
                BoundaryVertexIds = sortedBoundary
            };
        }

        /// <summary>
        /// Creates a validated Gate object from 6 triangle tiles.
        /// </summary>
        public static CreateGateResult CreateGateObject(
            string id,
            GateKind kind,
            string name,
            IReadOnlyList<string> triangleTileIds,
            IReadOnlyDictionary<string, TriangleTile> tileMap,
            IReadOnlyDictionary<string, GridVertex> vertexMap,
            GateCreationOptions options = null)
        {
            GateValidationResult result = ValidateGateFootprint(triangleTileIds, tileMap, vertexMap);
            if (!result.Valid)
            {
                return new CreateGateResult { Gate = null, Error = result.Message };
            }

            GateCreationOptions opts = options ?? new GateCreationOptions();
            var gate = new Gate
            {
                Id = id,
                Kind = kind,
                Name = name,
                TriangleTileIds = new List<string>(triangleTileIds),
                OutlineVertexIds = result.BoundaryVertexIds,
                CenterVertexId = result.CentralVertexId,
                TriggerTileId = !string.IsNullOrEmpty(opts.TriggerTileId) ? opts.TriggerTileId : triangleTileIds[0],
                PahiwatigEnabled = kind == GateKind.guardian_gate,
                RealmFromId = opts.RealmFromId,
                RealmToId = opts.RealmToId,
                State = opts.State ?? (kind == GateKind.starting_gate ? GateState.unlocked : GateState.locked),
                InteractionType = kind == GateKind.starting_gate ? "starting-threshold" : "pahiwatig-gate",
                GmNotes = opts.GmNotes
            };

            return new CreateGateResult { Gate = gate };
        }

        /// <summary>
        /// Checks if placing a Guardian Gate around (centerQ, centerR) would collide or violate max 4 limit.
        /// </summary>
        public static GateCollisionResult CheckGatePlacementCollision(
            int centerQ,
            int centerR,
            IReadOnlyList<TriangleTile> existingTiles,
            IReadOnlyList<Gate> existingGates,
            GateKind kind = GateKind.guardian_gate)
        {
            if (kind == GateKind.guardian_gate)
            {
                int currentGuardianCount = CountGuardianGates(existingGates);
                if (currentGuardianCount >= 4)
                {
                    return new GateCollisionResult
                    {
                        Valid = false,
                        Reason = "The map requires exactly 4 guardian Gates. All 4 guardian Gates are already placed."
                    };
                }
            }

            List<string> gateTileIds = TriangularLattice.GetHexagonalGateTriangleIds(centerQ, centerR);
            var existingTileMap = new Dictionary<string, TriangleTile>(existingTiles.Count);
            foreach (TriangleTile t in existingTiles)
            {
                existingTileMap[t.Id] = t;
            }

            foreach (string id in gateTileIds)
            {
                if (existingTileMap.TryGetValue(id, out TriangleTile tile))
                {
                    bool isAetherya = (tile.IsAetherya == true) ||
                                      (tile.HulingHamonRegionIds != null && tile.HulingHamonRegionIds.Contains("region_aetherya"));
                    if (isAetherya)
                    {
                        return new GateCollisionResult
                        {
                            Valid = false,
                            Reason = "Gate cannot overlap Aetherya (Huling Hamon sanctuary)."
                        };
                    }
                }
            }

            foreach (Gate gate in existingGates)
            {
                foreach (string id in gateTileIds)
                {
                    if (gate.TriangleTileIds.Contains(id))
                    {
                        return new GateCollisionResult
                        {
                            Valid = false,
                            Reason = $"Gate overlaps with existing {gate.Name}."
                        };
                    }
                }
            }

            return new GateCollisionResult { Valid = true };
        }

        /// <summary>
        /// Finds the gate that contains the given tile ID (if any).
        /// </summary>
        public static Gate GetTileGate(string tileId, IReadOnlyList<Gate> gates)
        {
            if (gates == null) return null;
            foreach (Gate g in gates)
            {
                if (g.TriangleTileIds != null && g.TriangleTileIds.Contains(tileId))
                {
                    return g;
                }
            }
            return null;
        }

        /// <summary>
        /// Gets all external neighbor tile IDs that share a full edge with ANY of the gate's 6 constituent triangles.
        /// </summary>
        public static List<string> GetGatePerimeterNeighbors(
            Gate gate,
            IReadOnlyDictionary<string, List<string>> adjacency)
        {
            var gateTilesSet = new HashSet<string>(gate.TriangleTileIds);
            var perimeterNeighbors = new HashSet<string>();
            var result = new List<string>();

            foreach (string tid in gate.TriangleTileIds)
            {
                if (adjacency != null && adjacency.TryGetValue(tid, out List<string> neighbors))
                {
                    foreach (string n in neighbors)
                    {
                        if (!gateTilesSet.Contains(n) && perimeterNeighbors.Add(n))
                        {
                            result.Add(n);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Checks whether two tiles are considered adjacent for route connection and pathfinding,
        /// treating each 6-triangle Gate as a single unified tile.
        /// </summary>
        public static bool IsPathAdjacent(
            string tileAId,
            string tileBId,
            IReadOnlyList<Gate> gates,
            IReadOnlyDictionary<string, List<string>> adjacency)
        {
            if (tileAId == tileBId) return false;

            Gate gateA = GetTileGate(tileAId, gates);
            Gate gateB = GetTileGate(tileBId, gates);

            if (gateA != null && gateB != null && gateA.Id == gateB.Id)
            {
                return false;
            }

            if (gateA != null && gateB == null)
            {
                return GetGatePerimeterNeighbors(gateA, adjacency).Contains(tileBId);
            }

            if (gateA == null && gateB != null)
            {
                return GetGatePerimeterNeighbors(gateB, adjacency).Contains(tileAId);
            }

            if (gateA != null && gateB != null && gateA.Id != gateB.Id)
            {
                var perimA = new HashSet<string>(GetGatePerimeterNeighbors(gateA, adjacency));
                foreach (string t in gateB.TriangleTileIds)
                {
                    if (perimA.Contains(t)) return true;
                }
                return false;
            }

            if (adjacency != null && adjacency.TryGetValue(tileAId, out List<string> directNeighbors))
            {
                return directNeighbors.Contains(tileBId);
            }
            return false;
        }

        /// <summary>
        /// Relocates any gate (Starting Gate or Guardian Gate) to new central lattice coordinates (newCenterQ, newCenterR).
        /// Creates lattice triangles if they don't exist yet, updates tile tags, and returns updated structures.
        /// </summary>
        public static RelocateGateResult RelocateGate(
            string gateId,
            int newCenterQ,
            int newCenterR,
            double spacing,
            Point2D origin,
            IReadOnlyList<TriangleTile> existingTiles,
            IReadOnlyList<Gate> existingGates,
            IDictionary<string, GridVertex> vertexMap,
            string orientation = TriangularLattice.OrientationPointUp)
        {
            Gate targetGate = null;
            foreach (Gate g in existingGates)
            {
                if (g.Id == gateId)
                {
                    targetGate = g;
                    break;
                }
            }

            if (targetGate == null)
            {
                return new RelocateGateResult { Success = false, Error = $"Gate {gateId} not found." };
            }

            List<string> gateTileIds = TriangularLattice.GetHexagonalGateTriangleIds(newCenterQ, newCenterR);
            var existingTileMap = new Dictionary<string, TriangleTile>(existingTiles.Count);
            foreach (TriangleTile t in existingTiles)
            {
                existingTileMap[t.Id] = t;
            }

            foreach (string id in gateTileIds)
            {
                if (existingTileMap.TryGetValue(id, out TriangleTile tile))
                {
                    bool isAetherya = (tile.IsAetherya == true) ||
                                      (tile.HulingHamonRegionIds != null && tile.HulingHamonRegionIds.Contains("region_aetherya"));
                    if (isAetherya)
                    {
                        return new RelocateGateResult
                        {
                            Success = false,
                            Error = "Gate cannot overlap Aetherya (Huling Hamon sanctuary)."
                        };
                    }
                }
            }

            foreach (Gate g in existingGates)
            {
                if (g.Id == gateId) continue;
                foreach (string id in gateTileIds)
                {
                    if (g.TriangleTileIds.Contains(id))
                    {
                        return new RelocateGateResult
                        {
                            Success = false,
                            Error = $"Gate overlaps with existing {g.Name}."
                        };
                    }
                }
            }

            var triangleSpecs = new (TriangleOrientation Orientation, int Q, int R)[]
            {
                (TriangleOrientation.up, newCenterQ, newCenterR),
                (TriangleOrientation.up, newCenterQ - 1, newCenterR),
                (TriangleOrientation.up, newCenterQ, newCenterR - 1),
                (TriangleOrientation.down, newCenterQ, newCenterR - 1),
                (TriangleOrientation.down, newCenterQ - 1, newCenterR - 1),
                (TriangleOrientation.down, newCenterQ - 1, newCenterR)
            };

            var addedTiles = new List<TriangleTile>();
            foreach (var spec in triangleSpecs)
            {
                string id = spec.Orientation == TriangleOrientation.up
                    ? TriangularLattice.UpTriangleId(spec.Q, spec.R)
                    : TriangularLattice.DownTriangleId(spec.Q, spec.R);
                if (!existingTileMap.ContainsKey(id))
                {
                    TriangleTile newTile = TriangularLattice.CreateTriangleTile(
                        spec.Orientation,
                        spec.Q,
                        spec.R,
                        spacing,
                        origin,
                        vertexMap,
                        orientation);
                    addedTiles.Add(newTile);
                    existingTileMap[newTile.Id] = newTile;
                }
            }

            List<string> outlineVertexIds = TriangularLattice.GetHexagonalGateBoundaryVertexIds(newCenterQ, newCenterR);
            foreach (string vid in outlineVertexIds)
            {
                string[] parts = vid.Split('_');
                int q = int.Parse(parts[1]);
                int r = int.Parse(parts[2]);
                TriangularLattice.EnsureVertex(q, r, spacing, origin, vertexMap, orientation);
            }

            TriangularLattice.EnsureVertex(newCenterQ, newCenterR, spacing, origin, vertexMap, orientation);
            string centerVid = TriangularLattice.VertexId(newCenterQ, newCenterR);

            var oldTileIdsSet = new HashSet<string>(targetGate.TriangleTileIds);
            var newTileIdsSet = new HashSet<string>(gateTileIds);

            var updatedTilesList = new List<TriangleTile>();
            var deletedTileIds = new List<string>();

            foreach (TriangleTile tile in existingTileMap.Values)
            {
                TriangleTile t = CloneTile(tile);
                if (oldTileIdsSet.Contains(t.Id) && !newTileIdsSet.Contains(t.Id))
                {
                    var remainingGates = new List<string>();
                    foreach (string gid in t.GateIds)
                    {
                        if (gid != gateId) remainingGates.Add(gid);
                    }

                    bool isAetheryaTile = (t.IsAetherya == true) ||
                                          (t.HulingHamonRegionIds != null && t.HulingHamonRegionIds.Contains("region_aetherya"));
                    if (remainingGates.Count == 0 && !isAetheryaTile)
                    {
                        deletedTileIds.Add(t.Id);
                        continue;
                    }
                    else
                    {
                        t.GateIds = remainingGates;
                        if (t.IsStartingGateCell == true && targetGate.Kind == GateKind.starting_gate)
                        {
                            t.IsStartingGateCell = false;
                        }
                        if (t.TileType == GameplayTileType.start)
                        {
                            t.TileType = GameplayTileType.ordinary;
                        }
                    }
                }

                if (newTileIdsSet.Contains(t.Id))
                {
                    if (!t.GateIds.Contains(gateId))
                    {
                        t.GateIds.Add(gateId);
                    }
                    if (targetGate.Kind == GateKind.starting_gate)
                    {
                        t.IsStartingGateCell = true;
                        t.TileType = GameplayTileType.start;
                        t.Label = "Starting Gate";
                        t.Terrain = TerrainType.earth;
                        t.RealmId = "realm_talvaris";
                    }
                    else
                    {
                        t.TileType = GameplayTileType.ordinary;
                        t.Label = targetGate.Name;
                    }
                }

                updatedTilesList.Add(t);
            }

            var updatedGate = new Gate
            {
                Id = targetGate.Id,
                Kind = targetGate.Kind,
                Name = targetGate.Name,
                TriangleTileIds = gateTileIds,
                OutlineVertexIds = outlineVertexIds,
                CenterVertexId = centerVid,
                TriggerTileId = gateTileIds[0],
                EntryEdgeId = targetGate.EntryEdgeId,
                ExitEdgeId = targetGate.ExitEdgeId,
                RoutePosition = targetGate.RoutePosition,
                PahiwatigEnabled = targetGate.PahiwatigEnabled,
                RealmFromId = targetGate.RealmFromId,
                RealmToId = targetGate.RealmToId,
                State = targetGate.State,
                InteractionType = targetGate.InteractionType,
                GmNotes = targetGate.GmNotes
            };

            return new RelocateGateResult
            {
                Success = true,
                UpdatedGate = updatedGate,
                NewTiles = addedTiles,
                UpdatedTiles = updatedTilesList,
                DeletedTileIds = deletedTileIds
            };
        }

        /// <summary>
        /// Places a Guardian Gate with one click.
        /// Strictly enforces that max 4 guardian gates can exist.
        /// </summary>
        public static PlaceGateResult PlaceGuardianGateAtLatticeVertex(
            int centerQ,
            int centerR,
            string name,
            double spacing,
            Point2D origin,
            IReadOnlyList<TriangleTile> existingTiles,
            IReadOnlyList<Gate> existingGates,
            IDictionary<string, GridVertex> vertexMap,
            string realmFromId = null,
            string realmToId = null,
            string orientation = TriangularLattice.OrientationPointUp)
        {
            GateCollisionResult collision = CheckGatePlacementCollision(
                centerQ,
                centerR,
                existingTiles,
                existingGates,
                GateKind.guardian_gate);
            if (!collision.Valid)
            {
                return new PlaceGateResult { Success = false, Error = collision.Reason };
            }

            List<string> gateTileIds = TriangularLattice.GetHexagonalGateTriangleIds(centerQ, centerR);
            var existingTileMap = new Dictionary<string, TriangleTile>(existingTiles.Count);
            foreach (TriangleTile t in existingTiles)
            {
                existingTileMap[t.Id] = t;
            }
            var addedTiles = new List<TriangleTile>();

            var triangleSpecs = new (TriangleOrientation Orientation, int Q, int R)[]
            {
                (TriangleOrientation.up, centerQ, centerR),
                (TriangleOrientation.up, centerQ - 1, centerR),
                (TriangleOrientation.up, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR)
            };

            foreach (var spec in triangleSpecs)
            {
                string id = spec.Orientation == TriangleOrientation.up
                    ? TriangularLattice.UpTriangleId(spec.Q, spec.R)
                    : TriangularLattice.DownTriangleId(spec.Q, spec.R);
                if (!existingTileMap.ContainsKey(id))
                {
                    TriangleTile newTile = TriangularLattice.CreateTriangleTile(
                        spec.Orientation,
                        spec.Q,
                        spec.R,
                        spacing,
                        origin,
                        vertexMap,
                        orientation);
                    addedTiles.Add(newTile);
                    existingTileMap[newTile.Id] = newTile;
                }
            }

            int guardianIndex = CountGuardianGates(existingGates) + 1;
            long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string gateId = $"guardian_gate_{guardianIndex}_{timestamp}";
            List<string> outlineVertexIds = TriangularLattice.GetHexagonalGateBoundaryVertexIds(centerQ, centerR);

            foreach (string vid in outlineVertexIds)
            {
                string[] parts = vid.Split('_');
                int q = int.Parse(parts[1]);
                int r = int.Parse(parts[2]);
                TriangularLattice.EnsureVertex(q, r, spacing, origin, vertexMap, orientation);
            }

            var gate = new Gate
            {
                Id = gateId,
                Kind = GateKind.guardian_gate,
                Name = !string.IsNullOrEmpty(name) ? name : $"Guardian Gate {guardianIndex}",
                TriangleTileIds = gateTileIds,
                OutlineVertexIds = outlineVertexIds,
                CenterVertexId = TriangularLattice.VertexId(centerQ, centerR),
                TriggerTileId = gateTileIds[0],
                PahiwatigEnabled = true,
                RealmFromId = realmFromId,
                RealmToId = realmToId,
                State = GateState.locked,
                InteractionType = "pahiwatig-gate",
                GmNotes = $"Guardian encounter for Gate {guardianIndex}. Unlocks progression to next realm."
            };

            return new PlaceGateResult
            {
                Success = true,
                Gate = gate,
                NewTiles = addedTiles
            };
        }

        private static TriangleTile CloneTile(TriangleTile src)
        {
            return new TriangleTile
            {
                Id = src.Id,
                VertexIds = new List<string>(src.VertexIds),
                Orientation = src.Orientation,
                Lattice = src.Lattice != null ? new LatticePoint { Q = src.Lattice.Q, R = src.Lattice.R } : null,
                Enabled = src.Enabled,
                RealmId = src.RealmId,
                Terrain = src.Terrain,
                TileType = src.TileType,
                Label = src.Label,
                GmNotes = src.GmNotes,
                RouteIds = new List<string>(src.RouteIds),
                GateIds = new List<string>(src.GateIds),
                HulingHamonRegionIds = new List<string>(src.HulingHamonRegionIds),
                IsAetherya = src.IsAetherya,
                IsStartingGateCell = src.IsStartingGateCell,
                Center = src.Center != null ? new Point2D { X = src.Center.X, Y = src.Center.Y } : null
            };
        }
    }
}
