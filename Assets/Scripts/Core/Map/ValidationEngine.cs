using System;
using System.Collections.Generic;
using Athanasia.Core.Models;

namespace Athanasia.Core.Map
{
    public static class ValidationEngine
    {
        public static List<ValidationIssue> ValidateMap(MapDefinition map)
        {
            var issues = new List<ValidationIssue>();

            var vertexMap = new Dictionary<string, GridVertex>(map.Vertices.Count);
            foreach (GridVertex v in map.Vertices)
            {
                vertexMap[v.Id] = v;
            }

            var tileMap = new Dictionary<string, TriangleTile>(map.TriangleTiles.Count);
            foreach (TriangleTile t in map.TriangleTiles)
            {
                tileMap[t.Id] = t;
            }

            // 1. BOARD & AETHERYA VALIDATION (Section 7.1)
            HulingHamonRegion aetheryaRegion = null;
            foreach (HulingHamonRegion r in map.HulingHamonRegions)
            {
                if (r.Id == "region_aetherya" || r.IsMandatory == true)
                {
                    aetheryaRegion = r;
                    break;
                }
            }
            if (aetheryaRegion == null && map.HulingHamonRegions.Count > 0)
            {
                aetheryaRegion = map.HulingHamonRegions[0];
            }

            if (aetheryaRegion == null)
            {
                issues.Add(new ValidationIssue
                {
                    Id = "aetherya_missing",
                    Severity = ValidationSeverity.error,
                    Category = "aetherya",
                    Message = "Aetherya is missing. It is the mandatory final destination of the journey.",
                    AffectedIds = new List<string>(),
                    SuggestedFix = "Reset to initial state or restore the Aetherya final sanctuary."
                });
            }
            else
            {
                if (aetheryaRegion.TriangleTileIds.Count != 24)
                {
                    issues.Add(new ValidationIssue
                    {
                        Id = "aetherya_cell_count",
                        Severity = ValidationSeverity.error,
                        Category = "aetherya",
                        Message = $"Aetherya must contain exactly 24 triangular cells (currently has {aetheryaRegion.TriangleTileIds.Count}).",
                        AffectedIds = new List<string>(aetheryaRegion.TriangleTileIds),
                        SuggestedFix = "Ensure Aetherya retains its canonical 24-cell regular hexagon geometry."
                    });
                }

                foreach (string tId in aetheryaRegion.TriangleTileIds)
                {
                    if (!tileMap.TryGetValue(tId, out TriangleTile tile) || !tile.Enabled)
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = $"aetherya_missing_cell_{tId}",
                            Severity = ValidationSeverity.error,
                            Category = "aetherya",
                            Message = $"Aetherya required cell {tId} is missing or disabled.",
                            AffectedIds = new List<string> { tId },
                            FocusTargetId = tId
                        });
                    }
                }
            }

            // 2. STARTING GATE VALIDATION (Section 7.2)
            var startingGates = new List<Gate>();
            var guardianGates = new List<Gate>();
            foreach (Gate g in map.Gates)
            {
                if (g.Kind == GateKind.starting_gate) startingGates.Add(g);
                else if (g.Kind == GateKind.guardian_gate) guardianGates.Add(g);
            }

            if (startingGates.Count == 0)
            {
                issues.Add(new ValidationIssue
                {
                    Id = "starting_gate_missing",
                    Severity = ValidationSeverity.error,
                    Category = "starting_gate",
                    Message = "No Starting Gate found. The player journey must begin at a dedicated Starting Gate.",
                    AffectedIds = new List<string>(),
                    SuggestedFix = "Add or restore the Starting Gate at the beginning of the journey."
                });
            }
            else if (startingGates.Count > 1)
            {
                var ids = new List<string>(startingGates.Count);
                foreach (Gate g in startingGates) ids.Add(g.Id);
                issues.Add(new ValidationIssue
                {
                    Id = "starting_gate_multiple",
                    Severity = ValidationSeverity.error,
                    Category = "starting_gate",
                    Message = $"More than one Starting Gate exists ({startingGates.Count}). Exactly one is allowed.",
                    AffectedIds = ids,
                    SuggestedFix = "Remove duplicate Starting Gates."
                });
            }
            else
            {
                Gate startGate = startingGates[0];
                if (startGate.PahiwatigEnabled)
                {
                    issues.Add(new ValidationIssue
                    {
                        Id = "starting_gate_pahiwatig_invalid",
                        Severity = ValidationSeverity.error,
                        Category = "starting_gate",
                        Message = "Starting Gate must not activate Pahiwatig. It is an initial spawn threshold only.",
                        AffectedIds = new List<string> { startGate.Id },
                        SuggestedFix = "Disable Pahiwatig on the Starting Gate."
                    });
                }

                GateValidationResult startFootprint = GateEngine.ValidateGateFootprint(startGate.TriangleTileIds, tileMap, vertexMap);
                if (!startFootprint.Valid)
                {
                    issues.Add(new ValidationIssue
                    {
                        Id = $"starting_gate_footprint_{startGate.Id}",
                        Severity = ValidationSeverity.error,
                        Category = "starting_gate",
                        Message = $"Starting Gate footprint error: {startFootprint.Message}",
                        AffectedIds = new List<string>(startGate.TriangleTileIds),
                        FocusTargetId = startGate.TriangleTileIds.Count > 0 ? startGate.TriangleTileIds[0] : null
                    });
                }
            }

            // 3. GUARDIAN GATE VALIDATION (Section 7.3)
            if (guardianGates.Count < 4)
            {
                issues.Add(new ValidationIssue
                {
                    Id = "guardian_gates_under_count",
                    Severity = ValidationSeverity.warning,
                    Category = "guardian_gate",
                    Message = $"Expected 4 guardian Gates controlling progression, found {guardianGates.Count}.",
                    AffectedIds = new List<string>(),
                    SuggestedFix = "Place all 4 guardian Gates using the Place Locations stage."
                });
            }
            else if (guardianGates.Count > 4)
            {
                var extraIds = new List<string>();
                for (int i = 4; i < guardianGates.Count; i++) extraIds.Add(guardianGates[i].Id);
                issues.Add(new ValidationIssue
                {
                    Id = "guardian_gates_over_count",
                    Severity = ValidationSeverity.error,
                    Category = "guardian_gate",
                    Message = $"Expected exactly 4 guardian Gates, found {guardianGates.Count}. A 5th guardian Gate is rejected.",
                    AffectedIds = extraIds,
                    SuggestedFix = "Remove extra guardian Gates."
                });
            }

            var seenGateTileIds = new HashSet<string>();
            var aetheryaTileSet = new HashSet<string>(aetheryaRegion?.TriangleTileIds ?? new List<string>());

            foreach (Gate gate in map.Gates)
            {
                GateValidationResult footprintResult = GateEngine.ValidateGateFootprint(
                    gate.TriangleTileIds,
                    tileMap,
                    vertexMap);
                if (!footprintResult.Valid)
                {
                    issues.Add(new ValidationIssue
                    {
                        Id = $"gate_invalid_footprint_{gate.Id}",
                        Severity = ValidationSeverity.error,
                        Category = gate.Kind == GateKind.starting_gate ? "starting_gate" : "guardian_gate",
                        Message = $"Gate \"{gate.Name}\" footprint error: {footprintResult.Message}",
                        AffectedIds = new List<string>(gate.TriangleTileIds),
                        FocusTargetId = gate.TriangleTileIds.Count > 0 ? gate.TriangleTileIds[0] : null
                    });
                }

                foreach (string tId in gate.TriangleTileIds)
                {
                    if (aetheryaTileSet.Contains(tId))
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = $"gate_overlap_aetherya_{gate.Id}",
                            Severity = ValidationSeverity.error,
                            Category = "geometry",
                            Message = $"Gate \"{gate.Name}\" overlaps with Aetherya (Huling Hamon).",
                            AffectedIds = new List<string> { tId },
                            FocusTargetId = tId
                        });
                        break;
                    }
                }

                foreach (string tId in gate.TriangleTileIds)
                {
                    if (seenGateTileIds.Contains(tId))
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = $"gate_overlap_other_{gate.Id}",
                            Severity = ValidationSeverity.error,
                            Category = "geometry",
                            Message = $"Gate \"{gate.Name}\" overlaps with another Gate on tile {tId}.",
                            AffectedIds = new List<string> { tId },
                            FocusTargetId = tId
                        });
                    }
                    seenGateTileIds.Add(tId);
                }

                if (gate.Kind == GateKind.guardian_gate && !gate.PahiwatigEnabled)
                {
                    issues.Add(new ValidationIssue
                    {
                        Id = $"guardian_gate_missing_pahiwatig_{gate.Id}",
                        Severity = ValidationSeverity.error,
                        Category = "guardian_gate",
                        Message = $"Guardian Gate \"{gate.Name}\" must have Pahiwatig enabled for realm progression.",
                        AffectedIds = new List<string> { gate.Id }
                    });
                }
            }

            // 4. LINEAR ROUTE VALIDATION (Section 7.4 & 7.5)
            if (map.Routes.Count > 0)
            {
                RouteDefinition activeRoute = map.Routes[0];
                Gate startGate = startingGates.Count > 0 ? startingGates[0] : null;

                if (startGate != null)
                {
                    if (!startGate.TriangleTileIds.Contains(activeRoute.StartTileId))
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = "route_start_not_starting_gate",
                            Severity = ValidationSeverity.error,
                            Category = "route",
                            Message = "The route must begin at the Starting Gate. Arbitrary start points are forbidden.",
                            AffectedIds = new List<string> { activeRoute.StartTileId },
                            SuggestedFix = "Set route origin to the Starting Gate threshold."
                        });
                    }
                }

                foreach (RouteEdge edge in activeRoute.Edges)
                {
                    bool hasFrom = tileMap.TryGetValue(edge.FromTileId, out TriangleTile from);
                    bool hasTo = tileMap.TryGetValue(edge.ToTileId, out TriangleTile to);

                    if (!hasFrom || !from.Enabled || !hasTo || !to.Enabled)
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = $"route_edge_missing_{edge.Id}",
                            Severity = ValidationSeverity.error,
                            Category = "route",
                            Message = $"Route edge {edge.idFallback(edge.Id)} references missing or disabled cells.",
                            AffectedIds = new List<string> { edge.FromTileId, edge.ToTileId }
                        });
                        continue;
                    }

                    List<string> neighbors = map.Adjacency != null && map.Adjacency.TryGetValue(edge.FromTileId, out List<string> nList)
                        ? nList
                        : new List<string>();

                    bool isSameGate = false;
                    if (from.GateIds.Count > 0 && to.GateIds.Count > 0)
                    {
                        foreach (string gid in from.GateIds)
                        {
                            if (to.GateIds.Contains(gid))
                            {
                                isSameGate = true;
                                break;
                            }
                        }
                    }

                    if (!neighbors.Contains(edge.ToTileId) &&
                        !isSameGate &&
                        !string.Equals(edge.ConnectionType, "special-object-transition", StringComparison.Ordinal))
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = $"route_edge_not_adjacent_{edge.Id}",
                            Severity = ValidationSeverity.error,
                            Category = "walkability",
                            Message = $"Route edge connects non-adjacent triangles ({edge.FromTileId} -> {edge.ToTileId}).",
                            AffectedIds = new List<string> { edge.FromTileId, edge.ToTileId },
                            FocusTargetId = edge.FromTileId
                        });
                    }
                }

                if (activeRoute.Edges.Count > 0)
                {
                    RouteDerivationResult derivation = RouteEngine.DeriveSimplePathSequence(
                        activeRoute.StartTileId,
                        activeRoute.EndTileId,
                        activeRoute.Edges,
                        tileMap);

                    if (!derivation.Success)
                    {
                        issues.Add(new ValidationIssue
                        {
                            Id = "route_derivation_failed",
                            Severity = ValidationSeverity.error,
                            Category = "route",
                            Message = $"Route error: {derivation.Error}",
                            AffectedIds = !string.IsNullOrEmpty(derivation.ErrorTileId)
                                ? new List<string> { derivation.ErrorTileId }
                                : new List<string>(),
                            SuggestedFix = "Ensure a single continuous linear serpentine chain from Starting Gate to Aetherya.",
                            FocusTargetId = derivation.ErrorTileId
                        });
                    }
                    else
                    {
                        foreach (Gate gg in guardianGates)
                        {
                            bool hasGateTileInRoute = false;
                            foreach (string tId in gg.TriangleTileIds)
                            {
                                if (derivation.TileIds.Contains(tId))
                                {
                                    hasGateTileInRoute = true;
                                    break;
                                }
                            }
                            if (!hasGateTileInRoute)
                            {
                                issues.Add(new ValidationIssue
                                {
                                    Id = $"guardian_gate_bypassed_{gg.Id}",
                                    Severity = ValidationSeverity.warning,
                                    Category = "guardian_gate",
                                    Message = $"Guardian Gate \"{gg.Name}\" is not included in the movement path. The route cannot bypass required guardian Gates.",
                                    AffectedIds = new List<string>(gg.TriangleTileIds),
                                    FocusTargetId = gg.TriangleTileIds.Count > 0 ? gg.TriangleTileIds[0] : null
                                });
                            }
                        }
                    }
                }
            }

            return issues;
        }

        private static string idFallback(this RouteEdge edge, string id) => id ?? string.Empty;
    }
}
