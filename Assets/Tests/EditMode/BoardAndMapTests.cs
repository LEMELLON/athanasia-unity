using System;
using System.Collections.Generic;
using System.Linq;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using NUnit.Framework;

namespace Athanasia.Tests.EditMode
{
    using Board = Athanasia.Core.Models.Board;

    [TestFixture]
    public class BoardAndMapTests
    {
        [Test]
        public void TriangularLattice_SupportsVerticalColumnsAndPointUpOrientations()
        {
            var origin = new Point2D { X = 10.0, Y = 20.0 };
            double spacing = 2.0;

            Point2D pointUp = TriangularLattice.GetVertexWorldPosition(1, 2, spacing, origin, TriangularLattice.OrientationPointUp);
            // x = origin.X + (q + r * 0.5) * spacing = 10 + (1 + 1) * 2 = 14
            // y = origin.Y + r * SQRT_3_DIV_2 * spacing = 20 + 2 * SQRT_3_DIV_2 * 2
            Assert.AreEqual(14.0, pointUp.X, 1e-6);
            Assert.AreEqual(20.0 + 4.0 * TriangularLattice.SQRT_3_DIV_2, pointUp.Y, 1e-6);

            Point2D verticalCols = TriangularLattice.GetVertexWorldPosition(1, 2, spacing, origin, TriangularLattice.OrientationVerticalColumns);
            // x = origin.X + r * SQRT_3_DIV_2 * spacing = 10 + 4 * SQRT_3_DIV_2
            // y = origin.Y + (q + r * 0.5) * spacing = 20 + (1 + 1) * 2 = 24
            Assert.AreEqual(10.0 + 4.0 * TriangularLattice.SQRT_3_DIV_2, verticalCols.X, 1e-6);
            Assert.AreEqual(24.0, verticalCols.Y, 1e-6);
        }

        [Test]
        public void TriangularLattice_GenerateAetheryaGeometry_Produces24TrianglesAnd12BoundaryVertices()
        {
            AetheryaGeometryResult aetherya = TriangularLattice.GenerateAetheryaGeometry(
                new Point2D { X = 0.0, Y = 0.0 },
                1.0,
                TriangularLattice.OrientationVerticalColumns);

            Assert.IsNotNull(aetherya);
            Assert.AreEqual(24, aetherya.Tiles.Count);
            Assert.IsNotNull(aetherya.AetheryaRegion);
            Assert.AreEqual(24, aetherya.AetheryaRegion.TriangleTileIds.Count);
            Assert.AreEqual(12, aetherya.BoundaryVertexIds.Count);
            Assert.IsTrue(aetherya.Tiles.All(t => t.IsAetherya == true));
        }

        [Test]
        public void GateEngine_ValidatesSixTriangleHexagonalFootprint()
        {
            var origin = new Point2D { X = 0.0, Y = 0.0 };
            var vertexMap = new Dictionary<string, GridVertex>();
            var tileMap = new Dictionary<string, TriangleTile>();

            int centerQ = -9;
            int centerR = 1;
            var specs = new[]
            {
                (TriangleOrientation.up, centerQ, centerR),
                (TriangleOrientation.up, centerQ - 1, centerR),
                (TriangleOrientation.up, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR - 1),
                (TriangleOrientation.down, centerQ - 1, centerR),
            };

            var tileIds = new List<string>(6);
            foreach (var (orient, q, r) in specs)
            {
                TriangleTile tile = TriangularLattice.CreateTriangleTile(
                    orient,
                    q,
                    r,
                    1.0,
                    origin,
                    vertexMap,
                    TriangularLattice.OrientationVerticalColumns);
                tileMap[tile.Id] = tile;
                tileIds.Add(tile.Id);
            }

            GateValidationResult validResult = GateEngine.ValidateGateFootprint(tileIds, tileMap, vertexMap);
            Assert.IsTrue(validResult.Valid, validResult.Message);
            Assert.AreEqual(TriangularLattice.VertexId(centerQ, centerR), validResult.CentralVertexId);
            Assert.AreEqual(6, validResult.BoundaryVertexIds.Count);

            // Fewer than 6 triangles must fail
            GateValidationResult invalidCount = GateEngine.ValidateGateFootprint(tileIds.Take(5).ToList(), tileMap, vertexMap);
            Assert.IsFalse(invalidCount.Valid);
        }

        [Test]
        public void GateEngine_EnforcesFourGuardianGateCapAndAetheryaNonOverlap()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();

            Assert.AreEqual(4, GateEngine.CountGuardianGates(map.Gates));
            Assert.IsNotNull(GateEngine.GetStartingGate(map.Gates));

            // 5th guardian gate must be rejected
            GateCollisionResult capResult = GateEngine.CheckGatePlacementCollision(
                -15,
                15,
                map.TriangleTiles,
                map.Gates,
                GateKind.guardian_gate);
            Assert.IsFalse(capResult.Valid);

            // Placing a starting gate overlapping Aetherya (center 1, 2) must be rejected
            GateCollisionResult aetheryaOverlap = GateEngine.CheckGatePlacementCollision(
                1,
                2,
                map.TriangleTiles,
                new List<Gate>(),
                GateKind.starting_gate);
            Assert.IsFalse(aetheryaOverlap.Valid);
        }

        [Test]
        public void CanonicalMapFactory_BuildsValidMapWithZeroErrors106Spaces5GatesAnd24TriAetherya()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
            Assert.IsNotNull(map);

            List<ValidationIssue> issues = ValidationEngine.ValidateMap(map);
            List<ValidationIssue> errors = issues.Where(i => i.Severity == ValidationSeverity.error).ToList();
            Assert.AreEqual(0, errors.Count, string.Join("; ", errors.Select(e => e.Message)));

            BoardInvariantsResult invariants = BoardAdapter.ValidateBoardInvariants(map);
            Assert.IsTrue(invariants.Valid, string.Join("; ", invariants.Errors));

            Assert.AreEqual(5, map.Gates.Count, "1 starting gate + 4 guardian gates = 5 gates");
            Assert.AreEqual(1, map.HulingHamonRegions.Count);
            Assert.AreEqual(24, map.HulingHamonRegions[0].TriangleTileIds.Count);

            // Route derivation check
            RouteDefinition activeRoute = map.Routes.First(r => r.Id == map.ActiveRouteId);
            var tileMap = map.TriangleTiles.ToDictionary(t => t.Id);
            RouteDerivationResult routeResult = RouteEngine.DeriveSimplePathSequence(
                activeRoute.StartTileId,
                activeRoute.EndTileId,
                activeRoute.Edges,
                tileMap,
                map.Gates);
            Assert.IsTrue(routeResult.Success, routeResult.Error);

            Board board = BoardAdapter.BuildBoard(map);
            Assert.IsNotNull(board);
            Assert.AreEqual(106, board.Spaces.Count);
            Assert.AreEqual(SpaceKind.start, board.Spaces[0].Kind);
            Assert.AreEqual(SpaceKind.aetherya, board.Spaces[board.Spaces.Count - 1].Kind);
            Assert.AreEqual(4, board.GuardianGateSpaces.Count);
            Assert.IsFalse(string.IsNullOrEmpty(board.ContentHash));
        }
    }
}
