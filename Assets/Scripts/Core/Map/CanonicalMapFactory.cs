using System;
using System.Collections.Generic;
using Athanasia.Core.Data;
using Athanasia.Core.Models;

namespace Athanasia.Core.Map
{
    /// <summary>
    /// Builds canonical ATHANASIA board definitions aligned to the 1080x1080
    /// painted tabletop artwork (athanasia_map_bg.jpg at 100 PPU, centered at (0, 0)).
    /// </summary>
    public static class CanonicalMapFactory
    {
        public const double CanonicalSpacing = 0.42211;
        public const double CanonicalOriginX = -3.1149;
        public const double CanonicalOriginY = 3.3528;
        public const string CanonicalGridOrientation = TriangularLattice.OrientationVerticalColumns;
        public const string CanonicalAetheryaEntryTileId = "tri_u_-1_2";

        private readonly struct ConnectorSpec
        {
            public readonly TriangleOrientation Orientation;
            public readonly int Q;
            public readonly int R;
            public readonly GameplayTileType TileType;
            public readonly string RealmId;
            public readonly TerrainType Terrain;

            public ConnectorSpec(
                TriangleOrientation orientation,
                int q,
                int r,
                GameplayTileType tileType,
                string realmId,
                TerrainType terrain)
            {
                Orientation = orientation;
                Q = q;
                R = r;
                TileType = tileType;
                RealmId = realmId;
                Terrain = terrain;
            }
        }

        private static readonly ConnectorSpec[] CanonicalConnectors =
        {
            // Segment 0: Starting Gate (-9, 1) -> Guardian Gate 1 (-20, 9) in Talvaris (34 tiles)
            new ConnectorSpec(TriangleOrientation.up, -10, 2, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -10, 2, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -10, 3, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -10, 3, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -10, 4, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -11, 4, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -11, 5, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -12, 5, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -12, 6, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -13, 6, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -13, 7, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -14, 7, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -14, 7, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -14, 6, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -14, 6, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -14, 5, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -14, 5, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -15, 5, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -15, 5, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -16, 5, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -16, 5, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -16, 4, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -16, 4, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -16, 3, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -16, 3, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -17, 3, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -17, 4, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -18, 4, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -18, 5, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -19, 5, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -19, 6, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -20, 6, GameplayTileType.pagsubok, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.up, -20, 7, GameplayTileType.daan, "realm_talvaris", TerrainType.earth),
            new ConnectorSpec(TriangleOrientation.down, -20, 7, GameplayTileType.kapalaran, "realm_talvaris", TerrainType.earth),

            // Segment 1: Guardian Gate 1 (-20, 9) -> Guardian Gate 2 (-19, 15) in Liyabarya (28 tiles)
            new ConnectorSpec(TriangleOrientation.up, -21, 10, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -21, 10, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -21, 11, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -22, 11, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -22, 12, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -23, 12, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -23, 13, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -24, 13, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -24, 13, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -25, 13, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -25, 14, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -26, 14, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -26, 15, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -26, 15, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -26, 16, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -26, 16, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -25, 16, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -25, 16, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -24, 16, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -24, 16, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -24, 17, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -24, 17, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -23, 17, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -23, 17, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -22, 17, GameplayTileType.kapalaran, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -22, 16, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.up, -21, 16, GameplayTileType.pagsubok, "realm_alabarya", TerrainType.fire),
            new ConnectorSpec(TriangleOrientation.down, -21, 15, GameplayTileType.daan, "realm_alabarya", TerrainType.fire),

            // Segment 2: Guardian Gate 2 (-19, 15) -> Guardian Gate 3 (-10, 11) in Alonawon (22 tiles)
            new ConnectorSpec(TriangleOrientation.up, -18, 14, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -18, 14, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -18, 15, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -18, 15, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -18, 16, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -18, 16, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -17, 16, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -17, 16, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -16, 16, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -16, 16, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -15, 16, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -15, 15, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -14, 15, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -14, 14, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -14, 14, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -14, 13, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -14, 13, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -14, 12, GameplayTileType.daan, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -13, 12, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -13, 11, GameplayTileType.pagsubok, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.up, -12, 11, GameplayTileType.kapalaran, "realm_alonawon", TerrainType.water),
            new ConnectorSpec(TriangleOrientation.down, -12, 11, GameplayTileType.daan, "realm_alonawon", TerrainType.water),

            // Segment 3: Guardian Gate 3 (-10, 11) -> Guardian Gate 4 (-2, 3) in Himaraya (16 tiles)
            new ConnectorSpec(TriangleOrientation.up, -9, 10, GameplayTileType.pagsubok, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -9, 10, GameplayTileType.kapalaran, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -8, 10, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -8, 9, GameplayTileType.pagsubok, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -7, 9, GameplayTileType.kapalaran, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -7, 8, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -6, 8, GameplayTileType.pagsubok, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -6, 7, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -6, 7, GameplayTileType.kapalaran, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -6, 6, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -6, 6, GameplayTileType.pagsubok, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -6, 5, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -5, 5, GameplayTileType.kapalaran, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -5, 4, GameplayTileType.pagsubok, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.up, -4, 4, GameplayTileType.kapalaran, "realm_himaraya", TerrainType.air),
            new ConnectorSpec(TriangleOrientation.down, -4, 3, GameplayTileType.daan, "realm_himaraya", TerrainType.air),
        };

        /// <summary>
        /// Creates the initial starter map with Starting Gate + Aetherya only
        /// (0 guardian gates, 0 routes), aligned to athanasia_map_bg.jpg.
        /// </summary>
        public static MapDefinition CreateStarterMap()
        {
            var origin = new Point2D { X = CanonicalOriginX, Y = CanonicalOriginY };
            AetheryaGeometryResult aetherya = TriangularLattice.GenerateAetheryaGeometry(
                origin,
                CanonicalSpacing,
                CanonicalGridOrientation);

            var vertexMap = new Dictionary<string, GridVertex>();
            foreach (GridVertex v in aetherya.Vertices)
            {
                vertexMap[v.Id] = v;
            }

            (Gate startingGate, List<TriangleTile> startGateTiles) = BuildHexGate(
                "starting_gate_canonical",
                GateKind.starting_gate,
                "Starting Gate (Bungad)",
                -9,
                1,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: null,
                realmToId: "realm_talvaris",
                terrain: TerrainType.earth);
            startingGate.GmNotes = "The canonical starting spawn and journey threshold for all players.";

            var allTiles = new List<TriangleTile>(aetherya.Tiles.Count + startGateTiles.Count);
            allTiles.AddRange(aetherya.Tiles);
            allTiles.AddRange(startGateTiles);

            AdjacencyBuildResult adjResult = TriangularLattice.BuildAdjacency(allTiles);

            return new MapDefinition
            {
                SchemaVersion = 2,
                MapId = "athanasia_starter_map_v2",
                Name = "ATHANASIA: Ang Hiwaga ng Diwa",
                Description = "ATHANASIA board journey starting at the Starting Gate and ending at Aetherya.",
                Background = CreateCanonicalBackground(),
                Grid = CreateCanonicalGrid(origin),
                Vertices = new List<GridVertex>(vertexMap.Values),
                TriangleTiles = allTiles,
                Adjacency = adjResult.Adjacency,
                Realms = new List<RealmDefinition>(AvatarCatalog.CANONICAL_REALMS),
                Gates = new List<Gate> { startingGate },
                HulingHamonRegions = new List<HulingHamonRegion> { aetherya.AetheryaRegion },
                Routes = new List<RouteDefinition>(),
                ActiveRouteId = string.Empty,
                Version = 1,
                IsPublished = false,
                CreatedAt = DateTime.UtcNow.ToString("o"),
                UpdatedAt = DateTime.UtcNow.ToString("o"),
            };
        }

        /// <summary>
        /// Creates the complete Canonical Journey map matching athanasia_map_bg.jpg:
        /// - 1 Starting Gate at (-9, 1)
        /// - 4 Guardian Gates at (-20, 9), (-19, 15), (-10, 11), (-2, 3)
        /// - 24-triangle Aetherya sanctuary at (0, 0)
        /// - 100 painted connector triangles (34 + 28 + 22 + 16)
        /// - Single continuous serpentine route (106 waypoints)
        /// </summary>
        public static MapDefinition CreateCanonicalJourneyMap()
        {
            var origin = new Point2D { X = CanonicalOriginX, Y = CanonicalOriginY };
            AetheryaGeometryResult aetherya = TriangularLattice.GenerateAetheryaGeometry(
                origin,
                CanonicalSpacing,
                CanonicalGridOrientation);
            aetherya.AetheryaRegion.EntryTriggerTileId = CanonicalAetheryaEntryTileId;

            var vertexMap = new Dictionary<string, GridVertex>();
            foreach (GridVertex v in aetherya.Vertices)
            {
                vertexMap[v.Id] = v;
            }

            (Gate startGate, List<TriangleTile> startTiles) = BuildHexGate(
                "starting_gate_1",
                GateKind.starting_gate,
                "Starting Gate (Bungad)",
                -9,
                1,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: null,
                realmToId: "realm_talvaris",
                terrain: TerrainType.earth);

            (Gate gate1, List<TriangleTile> gate1Tiles) = BuildHexGate(
                "guardian_gate_1",
                GateKind.guardian_gate,
                "Guardian Gate 1: Liyab",
                -20,
                9,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: "realm_talvaris",
                realmToId: "realm_alabarya",
                terrain: TerrainType.fire,
                routePosition: 1);

            (Gate gate2, List<TriangleTile> gate2Tiles) = BuildHexGate(
                "guardian_gate_2",
                GateKind.guardian_gate,
                "Guardian Gate 2: Agos",
                -19,
                15,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: "realm_alabarya",
                realmToId: "realm_alonawon",
                terrain: TerrainType.water,
                routePosition: 2);

            (Gate gate3, List<TriangleTile> gate3Tiles) = BuildHexGate(
                "guardian_gate_3",
                GateKind.guardian_gate,
                "Guardian Gate 3: Amihan",
                -10,
                11,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: "realm_alonawon",
                realmToId: "realm_himaraya",
                terrain: TerrainType.air,
                routePosition: 3);

            (Gate gate4, List<TriangleTile> gate4Tiles) = BuildHexGate(
                "guardian_gate_4",
                GateKind.guardian_gate,
                "Guardian Gate 4: Aetherya",
                -2,
                3,
                CanonicalSpacing,
                origin,
                vertexMap,
                realmFromId: "realm_himaraya",
                realmToId: "realm_aetherya",
                terrain: TerrainType.neutral,
                routePosition: 4);

            var connectorTiles = new List<TriangleTile>(CanonicalConnectors.Length);
            for (int i = 0; i < CanonicalConnectors.Length; i++)
            {
                ConnectorSpec spec = CanonicalConnectors[i];
                TriangleTile tile = TriangularLattice.CreateTriangleTile(
                    spec.Orientation,
                    spec.Q,
                    spec.R,
                    CanonicalSpacing,
                    origin,
                    vertexMap,
                    CanonicalGridOrientation);
                tile.TileType = spec.TileType;
                tile.RealmId = spec.RealmId;
                tile.Terrain = spec.Terrain;
                tile.Label = FormatConnectorLabel(spec.TileType, i + 1);
                connectorTiles.Add(tile);
            }

            var allTilesMap = new Dictionary<string, TriangleTile>();
            void AddRangeUnique(IEnumerable<TriangleTile> source)
            {
                foreach (TriangleTile t in source)
                {
                    allTilesMap[t.Id] = t;
                }
            }

            AddRangeUnique(aetherya.Tiles);
            AddRangeUnique(startTiles);
            AddRangeUnique(gate1Tiles);
            AddRangeUnique(gate2Tiles);
            AddRangeUnique(gate3Tiles);
            AddRangeUnique(gate4Tiles);
            AddRangeUnique(connectorTiles);

            var allTiles = new List<TriangleTile>(allTilesMap.Values);
            AdjacencyBuildResult adjResult = TriangularLattice.BuildAdjacency(allTiles);

            var gates = new List<Gate> { startGate, gate1, gate2, gate3, gate4 };

            var orderedRouteTileIds = new List<string>(1 + CanonicalConnectors.Length + 4 + 1);
            orderedRouteTileIds.Add(startGate.TriggerTileId);
            for (int i = 0; i < 34; i++) orderedRouteTileIds.Add(connectorTiles[i].Id);
            orderedRouteTileIds.Add(gate1.TriggerTileId);
            for (int i = 34; i < 62; i++) orderedRouteTileIds.Add(connectorTiles[i].Id);
            orderedRouteTileIds.Add(gate2.TriggerTileId);
            for (int i = 62; i < 84; i++) orderedRouteTileIds.Add(connectorTiles[i].Id);
            orderedRouteTileIds.Add(gate3.TriggerTileId);
            for (int i = 84; i < 100; i++) orderedRouteTileIds.Add(connectorTiles[i].Id);
            orderedRouteTileIds.Add(gate4.TriggerTileId);
            orderedRouteTileIds.Add(CanonicalAetheryaEntryTileId);

            // Map each gate's trigger tile ID to its gate ID so gate transitions use special-object-transition.
            var triggerToGateId = new Dictionary<string, string>();
            foreach (Gate g in gates)
            {
                triggerToGateId[g.TriggerTileId] = g.Id;
            }

            const string routeId = "route_canonical_linear";
            var routeEdges = new List<RouteEdge>(orderedRouteTileIds.Count - 1);
            for (int i = 0; i < orderedRouteTileIds.Count - 1; i++)
            {
                string fromId = orderedRouteTileIds[i];
                string toId = orderedRouteTileIds[i + 1];

                string specialObjId = null;
                if (triggerToGateId.TryGetValue(fromId, out string fromGateId))
                {
                    specialObjId = fromGateId;
                }
                else if (triggerToGateId.TryGetValue(toId, out string toGateId))
                {
                    specialObjId = toGateId;
                }

                routeEdges.Add(new RouteEdge
                {
                    Id = $"edge_{i}_{fromId}_to_{toId}",
                    FromTileId = fromId,
                    ToTileId = toId,
                    Direction = RouteDirection.forward,
                    ConnectionType = specialObjId != null ? "special-object-transition" : "triangle-adjacency",
                    SpecialObjectId = specialObjId,
                });
            }

            foreach (string tileId in orderedRouteTileIds)
            {
                if (allTilesMap.TryGetValue(tileId, out TriangleTile routeTile) &&
                    !routeTile.RouteIds.Contains(routeId))
                {
                    routeTile.RouteIds.Add(routeId);
                }
            }

            var canonicalRoute = new RouteDefinition
            {
                Id = routeId,
                Name = "Pilgrim's Serpentine Journey",
                Mode = "simple",
                StartTileId = startGate.TriggerTileId,
                EndTileId = CanonicalAetheryaEntryTileId,
                Edges = routeEdges,
                TileIds = orderedRouteTileIds,
                AllowLoops = false,
                Status = RouteStatus.valid,
            };

            return new MapDefinition
            {
                SchemaVersion = 2,
                MapId = "athanasia_canonical_journey_v2",
                Name = "ATHANASIA: Ang Hiwaga ng Diwa (Canonical Journey)",
                Description = "Canonical linear board progression starting at the Starting Gate, traversing the 4 Guardian Gates, and culminating at Aetherya.",
                Background = CreateCanonicalBackground(),
                Grid = CreateCanonicalGrid(origin),
                Vertices = new List<GridVertex>(vertexMap.Values),
                TriangleTiles = allTiles,
                Adjacency = adjResult.Adjacency,
                Realms = new List<RealmDefinition>(AvatarCatalog.CANONICAL_REALMS),
                Gates = gates,
                HulingHamonRegions = new List<HulingHamonRegion> { aetherya.AetheryaRegion },
                Routes = new List<RouteDefinition> { canonicalRoute },
                ActiveRouteId = canonicalRoute.Id,
                Version = 1,
                IsPublished = true,
                CreatedAt = DateTime.UtcNow.ToString("o"),
                UpdatedAt = DateTime.UtcNow.ToString("o"),
            };
        }

        private static (Gate gate, List<TriangleTile> tiles) BuildHexGate(
            string id,
            GateKind kind,
            string name,
            int centerQ,
            int centerR,
            double spacing,
            Point2D origin,
            IDictionary<string, GridVertex> vertexMap,
            string realmFromId,
            string realmToId,
            TerrainType terrain,
            int? routePosition = null)
        {
            List<string> tileIds = TriangularLattice.GetHexagonalGateTriangleIds(centerQ, centerR);
            List<string> outline = TriangularLattice.GetHexagonalGateBoundaryVertexIds(centerQ, centerR);

            foreach (string vid in outline)
            {
                string[] parts = vid.Split('_');
                int q = int.Parse(parts[1]);
                int r = int.Parse(parts[2]);
                TriangularLattice.EnsureVertex(q, r, spacing, origin, vertexMap, CanonicalGridOrientation);
            }

            var specs = new[]
            {
                (TriangleOrientation.up, centerQ, centerR),
                (TriangleOrientation.up, centerQ - 1, centerR),
                (TriangleOrientation.up, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR),
            };

            var tiles = new List<TriangleTile>(6);
            foreach ((TriangleOrientation orient, int q, int r) in specs)
            {
                TriangleTile tile = TriangularLattice.CreateTriangleTile(
                    orient,
                    q,
                    r,
                    spacing,
                    origin,
                    vertexMap,
                    CanonicalGridOrientation);
                tile.GateIds = new List<string> { id };
                tile.RealmId = realmFromId ?? realmToId;
                tile.Terrain = terrain;
                tile.Label = name;
                if (kind == GateKind.starting_gate)
                {
                    tile.IsStartingGateCell = true;
                    tile.TileType = GameplayTileType.start;
                }
                tiles.Add(tile);
            }

            var gate = new Gate
            {
                Id = id,
                Kind = kind,
                Name = name,
                TriangleTileIds = tileIds,
                OutlineVertexIds = outline,
                CenterVertexId = TriangularLattice.VertexId(centerQ, centerR),
                TriggerTileId = tileIds[0],
                RoutePosition = routePosition,
                PahiwatigEnabled = kind == GateKind.guardian_gate,
                RealmFromId = realmFromId,
                RealmToId = realmToId,
                State = kind == GateKind.starting_gate ? GateState.unlocked : GateState.locked,
                InteractionType = kind == GateKind.starting_gate ? "starting-threshold" : "pahiwatig-gate",
            };

            return (gate, tiles);
        }

        private static MapBackground CreateCanonicalBackground()
        {
            return new MapBackground
            {
                Source = "Assets/Art/Map/athanasia_map_bg.jpg",
                IntrinsicWidth = 1080,
                IntrinsicHeight = 1080,
                Locked = true,
                Alignment = new MapBackgroundAlignment { X = 0, Y = 0, Scale = 1, Rotation = 0 },
            };
        }

        private static MapGridConfig CreateCanonicalGrid(Point2D origin)
        {
            return new MapGridConfig
            {
                Type = "triangular",
                Orientation = CanonicalGridOrientation,
                Spacing = CanonicalSpacing,
                Origin = origin,
            };
        }

        private static string FormatConnectorLabel(GameplayTileType tileType, int stepIndex)
        {
            switch (tileType)
            {
                case GameplayTileType.pagsubok:
                    return $"Pagsubok {stepIndex}";
                case GameplayTileType.kapalaran:
                    return $"Kapalaran {stepIndex}";
                default:
                    return $"Daan {stepIndex}";
            }
        }
    }
}
