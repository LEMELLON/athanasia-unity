using System.Collections.Generic;
using Newtonsoft.Json;

namespace Athanasia.Core.Models
{
    public class LatticePoint
    {
        [JsonProperty("q")]
        public int Q { get; set; }

        [JsonProperty("r")]
        public int R { get; set; }
    }

    public class Point2D
    {
        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }
    }

    public class GridVertex
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("lattice")]
        public LatticePoint Lattice { get; set; }

        [JsonProperty("position")]
        public Point2D Position { get; set; }
    }

    public class TriangleTile
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("vertexIds")]
        public List<string> VertexIds { get; set; } = new List<string>();

        [JsonProperty("orientation")]
        public TriangleOrientation Orientation { get; set; }

        [JsonProperty("lattice")]
        public LatticePoint Lattice { get; set; }

        [JsonProperty("enabled")]
        public bool Enabled { get; set; }

        [JsonProperty("realmId", NullValueHandling = NullValueHandling.Ignore)]
        public string RealmId { get; set; }

        [JsonProperty("terrain", NullValueHandling = NullValueHandling.Ignore)]
        public TerrainType? Terrain { get; set; }

        [JsonProperty("tileType")]
        public GameplayTileType TileType { get; set; }

        [JsonProperty("label", NullValueHandling = NullValueHandling.Ignore)]
        public string Label { get; set; }

        [JsonProperty("gmNotes", NullValueHandling = NullValueHandling.Ignore)]
        public string GmNotes { get; set; }

        [JsonProperty("routeIds")]
        public List<string> RouteIds { get; set; } = new List<string>();

        [JsonProperty("gateIds")]
        public List<string> GateIds { get; set; } = new List<string>();

        [JsonProperty("hulingHamonRegionIds")]
        public List<string> HulingHamonRegionIds { get; set; } = new List<string>();

        [JsonProperty("isAetherya", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsAetherya { get; set; }

        [JsonProperty("isStartingGateCell", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsStartingGateCell { get; set; }

        [JsonProperty("center")]
        public Point2D Center { get; set; }
    }

    public class RealmDefinition
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("element")]
        public string Element { get; set; }

        [JsonProperty("color")]
        public string Color { get; set; }

        [JsonProperty("accentColor")]
        public string AccentColor { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }
    }

    public class Gate
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("kind")]
        public GateKind Kind { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("triangleTileIds")]
        public List<string> TriangleTileIds { get; set; } = new List<string>();

        [JsonProperty("outlineVertexIds", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> OutlineVertexIds { get; set; }

        [JsonProperty("centerVertexId", NullValueHandling = NullValueHandling.Ignore)]
        public string CenterVertexId { get; set; }

        [JsonProperty("triggerTileId", NullValueHandling = NullValueHandling.Ignore)]
        public string TriggerTileId { get; set; }

        [JsonProperty("entryEdgeId", NullValueHandling = NullValueHandling.Ignore)]
        public string EntryEdgeId { get; set; }

        [JsonProperty("exitEdgeId", NullValueHandling = NullValueHandling.Ignore)]
        public string ExitEdgeId { get; set; }

        [JsonProperty("routePosition", NullValueHandling = NullValueHandling.Ignore)]
        public int? RoutePosition { get; set; }

        [JsonProperty("pahiwatigEnabled")]
        public bool PahiwatigEnabled { get; set; }

        [JsonProperty("realmFromId", NullValueHandling = NullValueHandling.Ignore)]
        public string RealmFromId { get; set; }

        [JsonProperty("realmToId", NullValueHandling = NullValueHandling.Ignore)]
        public string RealmToId { get; set; }

        [JsonProperty("state")]
        public GateState State { get; set; }

        [JsonProperty("interactionType")]
        public string InteractionType { get; set; }

        [JsonProperty("gmNotes", NullValueHandling = NullValueHandling.Ignore)]
        public string GmNotes { get; set; }
    }

    public class HulingHamonRegion
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("triangleTileIds")]
        public List<string> TriangleTileIds { get; set; } = new List<string>();

        [JsonProperty("outlineVertexIds", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> OutlineVertexIds { get; set; }

        [JsonProperty("entryTriggerTileId", NullValueHandling = NullValueHandling.Ignore)]
        public string EntryTriggerTileId { get; set; }

        [JsonProperty("entryEdgeId", NullValueHandling = NullValueHandling.Ignore)]
        public string EntryEdgeId { get; set; }

        [JsonProperty("finalDestinationTileId", NullValueHandling = NullValueHandling.Ignore)]
        public string FinalDestinationTileId { get; set; }

        [JsonProperty("isFinalDestination")]
        public bool IsFinalDestination { get; set; } = true;

        [JsonProperty("gmNotes", NullValueHandling = NullValueHandling.Ignore)]
        public string GmNotes { get; set; }

        [JsonProperty("isMandatory", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsMandatory { get; set; }
    }

    public class RouteEdge
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("fromTileId")]
        public string FromTileId { get; set; }

        [JsonProperty("toTileId")]
        public string ToTileId { get; set; }

        [JsonProperty("direction")]
        public RouteDirection Direction { get; set; }

        [JsonProperty("connectionType")]
        public string ConnectionType { get; set; }

        [JsonProperty("specialObjectId", NullValueHandling = NullValueHandling.Ignore)]
        public string SpecialObjectId { get; set; }
    }

    public class RouteDefinition
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("mode")]
        public string Mode { get; set; } = "simple";

        [JsonProperty("startTileId")]
        public string StartTileId { get; set; }

        [JsonProperty("endTileId", NullValueHandling = NullValueHandling.Ignore)]
        public string EndTileId { get; set; }

        [JsonProperty("edges")]
        public List<RouteEdge> Edges { get; set; } = new List<RouteEdge>();

        [JsonProperty("tileIds")]
        public List<string> TileIds { get; set; } = new List<string>();

        [JsonProperty("allowLoops")]
        public bool AllowLoops { get; set; }

        [JsonProperty("status")]
        public RouteStatus Status { get; set; }
    }

    public class MapBackgroundAlignment
    {
        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }

        [JsonProperty("scale")]
        public double Scale { get; set; } = 1.0;

        [JsonProperty("rotation")]
        public double Rotation { get; set; }
    }

    public class MapBackground
    {
        [JsonProperty("assetId", NullValueHandling = NullValueHandling.Ignore)]
        public string AssetId { get; set; }

        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("intrinsicWidth")]
        public double IntrinsicWidth { get; set; }

        [JsonProperty("intrinsicHeight")]
        public double IntrinsicHeight { get; set; }

        [JsonProperty("locked")]
        public bool Locked { get; set; }

        [JsonProperty("alignment")]
        public MapBackgroundAlignment Alignment { get; set; } = new MapBackgroundAlignment();
    }

    public class MapGridConfig
    {
        [JsonProperty("type")]
        public string Type { get; set; } = "triangular";

        /// <summary>
        /// Supports "vertical-columns", "point-up", and "point-down".
        /// </summary>
        [JsonProperty("orientation")]
        public string Orientation { get; set; } = "point-up";

        [JsonProperty("spacing")]
        public double Spacing { get; set; }

        [JsonProperty("origin")]
        public Point2D Origin { get; set; } = new Point2D();
    }

    public class MapDefinition
    {
        [JsonProperty("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonProperty("mapId")]
        public string MapId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description", NullValueHandling = NullValueHandling.Ignore)]
        public string Description { get; set; }

        [JsonProperty("background")]
        public MapBackground Background { get; set; } = new MapBackground();

        [JsonProperty("grid")]
        public MapGridConfig Grid { get; set; } = new MapGridConfig();

        [JsonProperty("vertices")]
        public List<GridVertex> Vertices { get; set; } = new List<GridVertex>();

        [JsonProperty("triangleTiles")]
        public List<TriangleTile> TriangleTiles { get; set; } = new List<TriangleTile>();

        [JsonProperty("adjacency")]
        public Dictionary<string, List<string>> Adjacency { get; set; } = new Dictionary<string, List<string>>();

        [JsonProperty("realms")]
        public List<RealmDefinition> Realms { get; set; } = new List<RealmDefinition>();

        [JsonProperty("gates")]
        public List<Gate> Gates { get; set; } = new List<Gate>();

        [JsonProperty("hulingHamonRegions")]
        public List<HulingHamonRegion> HulingHamonRegions { get; set; } = new List<HulingHamonRegion>();

        [JsonProperty("routes")]
        public List<RouteDefinition> Routes { get; set; } = new List<RouteDefinition>();

        [JsonProperty("activeRouteId")]
        public string ActiveRouteId { get; set; }

        [JsonProperty("version")]
        public int Version { get; set; }

        [JsonProperty("isPublished", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsPublished { get; set; }

        [JsonProperty("createdAt", NullValueHandling = NullValueHandling.Ignore)]
        public string CreatedAt { get; set; }

        [JsonProperty("updatedAt", NullValueHandling = NullValueHandling.Ignore)]
        public string UpdatedAt { get; set; }
    }

    public class ValidationIssue
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("severity")]
        public ValidationSeverity Severity { get; set; }

        [JsonProperty("category")]
        public string Category { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        [JsonProperty("affectedIds")]
        public List<string> AffectedIds { get; set; } = new List<string>();

        [JsonProperty("suggestedFix", NullValueHandling = NullValueHandling.Ignore)]
        public string SuggestedFix { get; set; }

        [JsonProperty("focusTargetId", NullValueHandling = NullValueHandling.Ignore)]
        public string FocusTargetId { get; set; }
    }
}
