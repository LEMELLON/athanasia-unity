using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Map
{
    public class AetheryaGeometryResult
    {
        public List<GridVertex> Vertices { get; set; } = new List<GridVertex>();
        public List<TriangleTile> Tiles { get; set; } = new List<TriangleTile>();
        public HulingHamonRegion AetheryaRegion { get; set; }
        public Dictionary<string, List<string>> Adjacency { get; set; } = new Dictionary<string, List<string>>();
        public List<string> BoundaryVertexIds { get; set; } = new List<string>();
    }

    public class AdjacencyBuildResult
    {
        public Dictionary<string, List<string>> Adjacency { get; set; } = new Dictionary<string, List<string>>();
        public Dictionary<string, List<string>> EdgeToTiles { get; set; } = new Dictionary<string, List<string>>();
    }

    public class NearestLatticeVertexResult
    {
        public int Q { get; set; }
        public int R { get; set; }
        public double Dist { get; set; }
    }

    public class CandidateLatticeTriangleResult
    {
        public TriangleOrientation Orientation { get; set; }
        public int Q { get; set; }
        public int R { get; set; }
    }

    public static class TriangularLattice
    {
        public static readonly double SQRT_3_DIV_2 = Math.Sqrt(3.0) / 2.0;

        public const string OrientationVerticalColumns = "vertical-columns";
        public const string OrientationPointUp = "point-up";

        /// <summary>
        /// Creates a canonical edge key from two vertex IDs regardless of order.
        /// </summary>
        public static string BuildCanonicalEdgeKey(string v1, string v2)
        {
            return string.CompareOrdinal(v1, v2) < 0 ? $"{v1}--{v2}" : $"{v2}--{v1}";
        }

        public static string VertexId(int q, int r)
        {
            return $"v_{q}_{r}";
        }

        public static string UpTriangleId(int q, int r)
        {
            return $"tri_u_{q}_{r}";
        }

        public static string DownTriangleId(int q, int r)
        {
            return $"tri_d_{q}_{r}";
        }

        /// <summary>
        /// Computes world position of a vertex on the triangular lattice.
        /// Supports both "vertical-columns" (x = origin.X + r * SQRT_3_DIV_2 * spacing, y = origin.Y + (q + r * 0.5) * spacing)
        /// and "point-up" (default legacy: x = origin.X + (q + r * 0.5) * spacing, y = origin.Y + r * SQRT_3_DIV_2 * spacing).
        /// </summary>
        public static Point2D GetVertexWorldPosition(
            int q,
            int r,
            double spacing,
            Point2D origin,
            string orientation = OrientationPointUp)
        {
            if (string.Equals(orientation, OrientationVerticalColumns, StringComparison.Ordinal))
            {
                return new Point2D
                {
                    X = origin.X + r * SQRT_3_DIV_2 * spacing,
                    Y = origin.Y + (q + r * 0.5) * spacing
                };
            }

            return new Point2D
            {
                X = origin.X + (q + r * 0.5) * spacing,
                Y = origin.Y + r * SQRT_3_DIV_2 * spacing
            };
        }

        /// <summary>
        /// Ensures a vertex exists in the vertexMap, creating it if needed.
        /// </summary>
        public static GridVertex EnsureVertex(
            int q,
            int r,
            double spacing,
            Point2D origin,
            IDictionary<string, GridVertex> vertexMap,
            string orientation = OrientationPointUp)
        {
            string vid = VertexId(q, r);
            if (!vertexMap.TryGetValue(vid, out GridVertex v))
            {
                v = new GridVertex
                {
                    Id = vid,
                    Lattice = new LatticePoint { Q = q, R = r },
                    Position = GetVertexWorldPosition(q, r, spacing, origin, orientation)
                };
                vertexMap[vid] = v;
            }
            return v;
        }

        /// <summary>
        /// Creates an authoritative TriangleTile for any (orientation, q, r) position on the lattice.
        /// </summary>
        public static TriangleTile CreateTriangleTile(
            TriangleOrientation orientation,
            int q,
            int r,
            double spacing,
            Point2D origin,
            IDictionary<string, GridVertex> vertexMap,
            string gridOrientation = OrientationPointUp)
        {
            GridVertex v1;
            GridVertex v2;
            GridVertex v3;
            string id;

            if (orientation == TriangleOrientation.up)
            {
                // Up-facing triangle: (q, r), (q+1, r), (q, r+1)
                v1 = EnsureVertex(q, r, spacing, origin, vertexMap, gridOrientation);
                v2 = EnsureVertex(q + 1, r, spacing, origin, vertexMap, gridOrientation);
                v3 = EnsureVertex(q, r + 1, spacing, origin, vertexMap, gridOrientation);
                id = UpTriangleId(q, r);
            }
            else
            {
                // Down-facing triangle: (q, r+1), (q+1, r+1), (q+1, r)
                v1 = EnsureVertex(q, r + 1, spacing, origin, vertexMap, gridOrientation);
                v2 = EnsureVertex(q + 1, r + 1, spacing, origin, vertexMap, gridOrientation);
                v3 = EnsureVertex(q + 1, r, spacing, origin, vertexMap, gridOrientation);
                id = DownTriangleId(q, r);
            }

            Point2D center = new Point2D
            {
                X = (v1.Position.X + v2.Position.X + v3.Position.X) / 3.0,
                Y = (v1.Position.Y + v2.Position.Y + v3.Position.Y) / 3.0
            };

            return new TriangleTile
            {
                Id = id,
                VertexIds = new List<string> { v1.Id, v2.Id, v3.Id },
                Orientation = orientation,
                Lattice = new LatticePoint { Q = q, R = r },
                Enabled = true,
                TileType = GameplayTileType.ordinary,
                Terrain = TerrainType.neutral,
                RouteIds = new List<string>(),
                GateIds = new List<string>(),
                HulingHamonRegionIds = new List<string>(),
                Center = center
            };
        }

        /// <summary>
        /// Generates the canonical AETHERYA region geometry:
        /// - Exactly 24 triangular cells
        /// - Six outer sides
        /// - Exactly 2 small triangle-edge units along each outer hexagon side
        /// - One logical region object containing 24 underlying cells
        /// </summary>
        public static AetheryaGeometryResult GenerateAetheryaGeometry(
            Point2D origin = null,
            double spacing = 100.0,
            string orientation = OrientationPointUp)
        {
            if (origin == null)
            {
                origin = new Point2D { X = 500.0, Y = 350.0 };
            }

            var vertexMap = new Dictionary<string, GridVertex>();
            var tiles = new List<TriangleTile>();

            int[][] row0Up = { new[] { 1, 0 }, new[] { 2, 0 } };
            int[][] row0Down = { new[] { 0, 0 }, new[] { 1, 0 }, new[] { 2, 0 } };

            int[][] row1Up = { new[] { 0, 1 }, new[] { 1, 1 }, new[] { 2, 1 } };
            int[][] row1Down = { new[] { -1, 1 }, new[] { 0, 1 }, new[] { 1, 1 }, new[] { 2, 1 } };

            int[][] row2Up = { new[] { -1, 2 }, new[] { 0, 2 }, new[] { 1, 2 }, new[] { 2, 2 } };
            int[][] row2Down = { new[] { -1, 2 }, new[] { 0, 2 }, new[] { 1, 2 } };

            int[][] row3Up = { new[] { -1, 3 }, new[] { 0, 3 }, new[] { 1, 3 } };
            int[][] row3Down = { new[] { -1, 3 }, new[] { 0, 3 } };

            void AddGroup(int[][] coords, TriangleOrientation triOrientation)
            {
                foreach (int[] coord in coords)
                {
                    int q = coord[0];
                    int r = coord[1];
                    TriangleTile tile = CreateTriangleTile(triOrientation, q, r, spacing, origin, vertexMap, orientation);
                    tile.IsAetherya = true;
                    tile.RealmId = "realm_aetherya";
                    tile.HulingHamonRegionIds = new List<string> { "region_aetherya" };
                    tile.Label = "Aetherya";
                    tiles.Add(tile);
                }
            }

            AddGroup(row0Up, TriangleOrientation.up);
            AddGroup(row0Down, TriangleOrientation.down);
            AddGroup(row1Up, TriangleOrientation.up);
            AddGroup(row1Down, TriangleOrientation.down);
            AddGroup(row2Up, TriangleOrientation.up);
            AddGroup(row2Down, TriangleOrientation.down);
            AddGroup(row3Up, TriangleOrientation.up);
            AddGroup(row3Down, TriangleOrientation.down);

            if (tiles.Count != 24)
            {
                throw new InvalidOperationException($"Aetherya must have exactly 24 triangles, generated {tiles.Count}");
            }

            int[][] boundaryVertexCoords =
            {
                new[] { 1, 0 }, new[] { 2, 0 }, new[] { 3, 0 },
                new[] { 3, 1 }, new[] { 3, 2 },
                new[] { 2, 3 }, new[] { 1, 4 },
                new[] { 0, 4 }, new[] { -1, 4 },
                new[] { -1, 3 }, new[] { -1, 2 },
                new[] { 0, 1 }
            };

            var boundaryVertexIds = new List<string>(boundaryVertexCoords.Length);
            foreach (int[] coord in boundaryVertexCoords)
            {
                EnsureVertex(coord[0], coord[1], spacing, origin, vertexMap, orientation);
                boundaryVertexIds.Add(VertexId(coord[0], coord[1]));
            }

            var tileIds = new List<string>(tiles.Count);
            foreach (TriangleTile t in tiles)
            {
                tileIds.Add(t.Id);
            }

            var aetheryaRegion = new HulingHamonRegion
            {
                Id = "region_aetherya",
                Name = "Aetherya (Huling Hamon)",
                TriangleTileIds = tileIds,
                OutlineVertexIds = boundaryVertexIds,
                IsFinalDestination = true,
                IsMandatory = true,
                GmNotes = "The sacred final destination sanctuary of Athanasia. Contains exactly 24 triangular cells forming a regular hexagon."
            };

            AdjacencyBuildResult adjResult = BuildAdjacency(tiles);

            return new AetheryaGeometryResult
            {
                Vertices = new List<GridVertex>(vertexMap.Values),
                Tiles = tiles,
                AetheryaRegion = aetheryaRegion,
                Adjacency = adjResult.Adjacency,
                BoundaryVertexIds = boundaryVertexIds
            };
        }

        /// <summary>
        /// Returns the exact 6 constituent triangle IDs of a regular hexagonal Gate around central vertex (qc, rc).
        /// </summary>
        public static List<string> GetHexagonalGateTriangleIds(int qc, int rc)
        {
            return new List<string>
            {
                UpTriangleId(qc, rc),
                UpTriangleId(qc - 1, rc),
                UpTriangleId(qc, rc - 1),
                DownTriangleId(qc, rc - 1),
                DownTriangleId(qc - 1, rc - 1),
                DownTriangleId(qc - 1, rc)
            };
        }

        /// <summary>
        /// Returns the 6 perimeter vertex IDs in angular order around central vertex (qc, rc) for a Gate.
        /// </summary>
        public static List<string> GetHexagonalGateBoundaryVertexIds(int qc, int rc)
        {
            return new List<string>
            {
                VertexId(qc + 1, rc),     // East
                VertexId(qc, rc + 1),     // South-East
                VertexId(qc - 1, rc + 1), // South-West
                VertexId(qc - 1, rc),     // West
                VertexId(qc, rc - 1),     // North-West
                VertexId(qc + 1, rc - 1)  // North-East
            };
        }

        /// <summary>
        /// Builds reciprocal shared-edge adjacency from enabled triangle tiles.
        /// Strict rule: Two tiles are adjacent iff they share a complete edge (2 shared vertex IDs).
        /// </summary>
        public static AdjacencyBuildResult BuildAdjacency(IReadOnlyList<TriangleTile> tiles)
        {
            var edgeToTiles = new Dictionary<string, List<string>>();
            var enabledTiles = new List<TriangleTile>();
            var enabledTileMap = new Dictionary<string, TriangleTile>();

            foreach (TriangleTile t in tiles)
            {
                if (t.Enabled)
                {
                    enabledTiles.Add(t);
                    enabledTileMap[t.Id] = t;
                }
            }

            foreach (TriangleTile tile in enabledTiles)
            {
                if (tile.VertexIds == null || tile.VertexIds.Count < 3) continue;
                string v1 = tile.VertexIds[0];
                string v2 = tile.VertexIds[1];
                string v3 = tile.VertexIds[2];

                string[] edges =
                {
                    BuildCanonicalEdgeKey(v1, v2),
                    BuildCanonicalEdgeKey(v2, v3),
                    BuildCanonicalEdgeKey(v3, v1)
                };

                foreach (string e in edges)
                {
                    if (!edgeToTiles.TryGetValue(e, out List<string> list))
                    {
                        list = new List<string>();
                        edgeToTiles[e] = list;
                    }
                    list.Add(tile.Id);
                }
            }

            var adjacency = new Dictionary<string, List<string>>();
            foreach (TriangleTile tile in enabledTiles)
            {
                adjacency[tile.Id] = new List<string>();
            }

            foreach (KeyValuePair<string, List<string>> kvp in edgeToTiles)
            {
                List<string> tileIds = kvp.Value;
                if (tileIds.Count == 2)
                {
                    string t1 = tileIds[0];
                    string t2 = tileIds[1];
                    if (enabledTileMap.ContainsKey(t1) && enabledTileMap.ContainsKey(t2))
                    {
                        if (!adjacency[t1].Contains(t2)) adjacency[t1].Add(t2);
                        if (!adjacency[t2].Contains(t1)) adjacency[t2].Add(t1);
                    }
                }
            }

            return new AdjacencyBuildResult
            {
                Adjacency = adjacency,
                EdgeToTiles = edgeToTiles
            };
        }

        /// <summary>
        /// Point in triangle check using sign / cross product.
        /// Independent of clockwise / counterclockwise winding.
        /// </summary>
        public static bool PointInTriangle(Point2D p, Point2D a, Point2D b, Point2D c)
        {
            double Sign(Point2D p1, Point2D p2, Point2D p3)
            {
                return (p1.X - p3.X) * (p2.Y - p3.Y) - (p2.X - p3.X) * (p1.Y - p3.Y);
            }

            double d1 = Sign(p, a, b);
            double d2 = Sign(p, b, c);
            double d3 = Sign(p, c, a);

            bool hasNeg = d1 < -1e-6 || d2 < -1e-6 || d3 < -1e-6;
            bool hasPos = d1 > 1e-6 || d2 > 1e-6 || d3 > 1e-6;

            return !(hasNeg && hasPos);
        }

        /// <summary>
        /// Hit tests world coordinate against all enabled tiles.
        /// </summary>
        public static TriangleTile HitTestTile(
            Point2D worldPos,
            IReadOnlyList<TriangleTile> tiles,
            IReadOnlyDictionary<string, GridVertex> vertexMap)
        {
            for (int i = tiles.Count - 1; i >= 0; i--)
            {
                TriangleTile tile = tiles[i];
                if (!tile.Enabled || tile.VertexIds == null || tile.VertexIds.Count < 3) continue;

                if (!vertexMap.TryGetValue(tile.VertexIds[0], out GridVertex v1)) continue;
                if (!vertexMap.TryGetValue(tile.VertexIds[1], out GridVertex v2)) continue;
                if (!vertexMap.TryGetValue(tile.VertexIds[2], out GridVertex v3)) continue;

                if (PointInTriangle(worldPos, v1.Position, v2.Position, v3.Position))
                {
                    return tile;
                }
            }
            return null;
        }

        /// <summary>
        /// Finds the nearest lattice vertex to a given world position.
        /// Useful for one-click hexagonal Gate placement.
        /// </summary>
        public static NearestLatticeVertexResult FindNearestLatticeVertex(
            Point2D worldPos,
            double spacing,
            Point2D origin,
            string orientation = OrientationPointUp)
        {
            double continuousR;
            int roundedR;
            double continuousQ;
            int roundedQ;

            if (string.Equals(orientation, OrientationVerticalColumns, StringComparison.Ordinal))
            {
                continuousR = (worldPos.X - origin.X) / (SQRT_3_DIV_2 * spacing);
                roundedR = (int)Math.Round(continuousR);
                continuousQ = (worldPos.Y - origin.Y) / spacing - roundedR * 0.5;
                roundedQ = (int)Math.Round(continuousQ);
            }
            else
            {
                continuousR = (worldPos.Y - origin.Y) / (SQRT_3_DIV_2 * spacing);
                roundedR = (int)Math.Round(continuousR);
                continuousQ = (worldPos.X - origin.X) / spacing - roundedR * 0.5;
                roundedQ = (int)Math.Round(continuousQ);
            }

            Point2D nearestPos = GetVertexWorldPosition(roundedQ, roundedR, spacing, origin, orientation);
            double dx = worldPos.X - nearestPos.X;
            double dy = worldPos.Y - nearestPos.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            return new NearestLatticeVertexResult
            {
                Q = roundedQ,
                R = roundedR,
                Dist = dist
            };
        }

        /// <summary>
        /// Determines potential candidate triangle positions near worldPos for Add Triangle tool.
        /// </summary>
        public static CandidateLatticeTriangleResult FindCandidateLatticeTriangle(
            Point2D worldPos,
            double spacing,
            Point2D origin,
            string orientation = OrientationPointUp)
        {
            bool isVerticalColumns = string.Equals(orientation, OrientationVerticalColumns, StringComparison.Ordinal);
            double continuousR = isVerticalColumns
                ? (worldPos.X - origin.X) / (SQRT_3_DIV_2 * spacing)
                : (worldPos.Y - origin.Y) / (SQRT_3_DIV_2 * spacing);
            int rFloor = (int)Math.Floor(continuousR);

            var testTriangles = new List<CandidateLatticeTriangleResult>();
            for (int r = rFloor - 1; r <= rFloor + 1; r++)
            {
                double continuousQ = isVerticalColumns
                    ? (worldPos.Y - origin.Y) / spacing - r * 0.5
                    : (worldPos.X - origin.X) / spacing - r * 0.5;
                int qFloor = (int)Math.Floor(continuousQ);
                for (int q = qFloor - 2; q <= qFloor + 2; q++)
                {
                    testTriangles.Add(new CandidateLatticeTriangleResult
                    {
                        Orientation = TriangleOrientation.up,
                        Q = q,
                        R = r
                    });
                    testTriangles.Add(new CandidateLatticeTriangleResult
                    {
                        Orientation = TriangleOrientation.down,
                        Q = q,
                        R = r
                    });
                }
            }

            var tempVertexMap = new Dictionary<string, GridVertex>();
            foreach (CandidateLatticeTriangleResult candidate in testTriangles)
            {
                TriangleTile tile = CreateTriangleTile(
                    candidate.Orientation,
                    candidate.Q,
                    candidate.R,
                    spacing,
                    origin,
                    tempVertexMap,
                    orientation);
                Point2D v1 = tempVertexMap[tile.VertexIds[0]].Position;
                Point2D v2 = tempVertexMap[tile.VertexIds[1]].Position;
                Point2D v3 = tempVertexMap[tile.VertexIds[2]].Position;
                if (PointInTriangle(worldPos, v1, v2, v3))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Checks if two tiles share a complete edge.
        /// </summary>
        public static bool AreTilesFullEdgeAdjacent(TriangleTile tileA, TriangleTile tileB)
        {
            if (tileA == null || tileB == null || !tileA.Enabled || !tileB.Enabled) return false;
            int sharedCount = 0;
            foreach (string vA in tileA.VertexIds)
            {
                if (tileB.VertexIds.Contains(vA))
                {
                    sharedCount++;
                }
            }
            return sharedCount == 2;
        }
    }
}
