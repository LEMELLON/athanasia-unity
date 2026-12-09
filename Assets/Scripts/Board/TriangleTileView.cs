using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using Athanasia.Theme;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Athanasia.Board
{
    /// <summary>
    /// Renders a single triangular board cell using a procedural 3-vertex Mesh,
    /// PolygonCollider2D for raycast/pointer clicks, and a LineRenderer selection rim.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(PolygonCollider2D))]
    public class TriangleTileView : MonoBehaviour, IPointerClickHandler
    {
        private const string UrpSpriteUnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private PolygonCollider2D _collider;
        private LineRenderer _rimRenderer;
        private MaterialPropertyBlock _propBlock;
        private Mesh _mesh;
        private Material _ownedMaterial;

        private TriangleTile _tile;
        private AthanasiaThemeSO _theme;
        private bool _isEditorMode;
        private bool _isSelected;
        private bool _isHighlighted;
        private Color _highlightColor = new Color(0.831f, 0.659f, 0.263f, 1f);

        public string TileId => _tile != null ? _tile.Id : string.Empty;
        public TriangleTile Tile => _tile;

        public event Action<TriangleTileView> OnTileClicked;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
                _mesh = null;
            }

            if (_ownedMaterial != null)
            {
                Destroy(_ownedMaterial);
                _ownedMaterial = null;
            }
        }

        public void Initialize(
            TriangleTile tile,
            IReadOnlyDictionary<string, GridVertex> vertexMap,
            AthanasiaThemeSO theme = null,
            Material sharedMaterial = null)
        {
            EnsureComponents();
            _tile = tile ?? throw new ArgumentNullException(nameof(tile));
            _theme = theme;

            if (sharedMaterial != null)
            {
                _meshRenderer.sharedMaterial = sharedMaterial;
            }
            else if (_meshRenderer.sharedMaterial == null)
            {
                _ownedMaterial = CreateUrpUnlitMaterial();
                _meshRenderer.sharedMaterial = _ownedMaterial;
            }

            BuildGeometry(tile, vertexMap);
            UpdateVisual(theme);
        }

        public void SetEditorMode(bool editorMode)
        {
            _isEditorMode = editorMode;
            UpdateVisual(_theme);
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            UpdateRim();
        }

        public void SetHighlighted(bool highlighted, Color? color = null)
        {
            _isHighlighted = highlighted;
            if (color.HasValue)
            {
                _highlightColor = color.Value;
            }
            UpdateRim();
        }

        public void UpdateVisual(AthanasiaThemeSO theme = null)
        {
            if (theme != null)
            {
                _theme = theme;
            }

            if (_tile == null || _meshRenderer == null)
            {
                return;
            }

            Color fillColor = ResolveTileColor(_tile, _theme, _isEditorMode);
            _meshRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, fillColor);
            _propBlock.SetColor(ColorId, fillColor);
            _meshRenderer.SetPropertyBlock(_propBlock);

            UpdateRim();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            OnTileClicked?.Invoke(this);
        }

        private void EnsureComponents()
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
            if (_collider == null) _collider = GetComponent<PolygonCollider2D>();
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

            _meshRenderer.sortingOrder = -5;

            if (_rimRenderer == null)
            {
                Transform existingRim = transform.Find("SelectionRim");
                GameObject rimGo;
                if (existingRim != null)
                {
                    rimGo = existingRim.gameObject;
                }
                else
                {
                    rimGo = new GameObject("SelectionRim");
                    rimGo.transform.SetParent(transform, false);
                }

                _rimRenderer = rimGo.GetComponent<LineRenderer>();
                if (_rimRenderer == null)
                {
                    _rimRenderer = rimGo.AddComponent<LineRenderer>();
                }

                _rimRenderer.useWorldSpace = false;
                _rimRenderer.loop = true;
                _rimRenderer.positionCount = 3;
                _rimRenderer.numCapVertices = 2;
                _rimRenderer.numCornerVertices = 2;
                _rimRenderer.sortingOrder = -4;
                _rimRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _rimRenderer.receiveShadows = false;

                if (_rimRenderer.sharedMaterial == null)
                {
                    _rimRenderer.sharedMaterial = CreateUrpUnlitMaterial();
                }
            }
        }

        private void BuildGeometry(TriangleTile tile, IReadOnlyDictionary<string, GridVertex> vertexMap)
        {
            if (tile.VertexIds == null || tile.VertexIds.Count < 3 || vertexMap == null)
            {
                return;
            }

            Vector2[] worldPts = new Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                if (!vertexMap.TryGetValue(tile.VertexIds[i], out GridVertex v) || v?.Position == null)
                {
                    return;
                }
                worldPts[i] = new Vector2((float)v.Position.X, (float)v.Position.Y);
            }

            Vector2 center = tile.Center != null
                ? new Vector2((float)tile.Center.X, (float)tile.Center.Y)
                : (worldPts[0] + worldPts[1] + worldPts[2]) / 3f;

            transform.localPosition = new Vector3(center.x, center.y, 0f);

            Vector2[] local2D = new Vector2[3];
            Vector3[] local3D = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                local2D[i] = worldPts[i] - center;
                local3D[i] = new Vector3(local2D[i].x, local2D[i].y, 0f);
            }

            // Ensure counter-clockwise winding for consistent front-facing normals.
            float cross = (local2D[1].x - local2D[0].x) * (local2D[2].y - local2D[0].y)
                        - (local2D[1].y - local2D[0].y) * (local2D[2].x - local2D[0].x);
            if (cross < 0f)
            {
                (local2D[1], local2D[2]) = (local2D[2], local2D[1]);
                (local3D[1], local3D[2]) = (local3D[2], local3D[1]);
            }

            if (_mesh == null)
            {
                _mesh = new Mesh { name = $"TriMesh_{tile.Id}" };
            }
            else
            {
                _mesh.Clear();
            }

            _mesh.vertices = local3D;
            _mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0.5f, 1f)
            };
            _mesh.triangles = new[] { 0, 1, 2 };
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            _meshFilter.sharedMesh = _mesh;

            _collider.pathCount = 1;
            _collider.SetPath(0, local2D);

            for (int i = 0; i < 3; i++)
            {
                _rimRenderer.SetPosition(i, new Vector3(local2D[i].x, local2D[i].y, -0.005f));
            }
        }

        private void UpdateRim()
        {
            if (_rimRenderer == null)
            {
                return;
            }

            if (_isSelected)
            {
                Color gold = _theme != null ? _theme.AntiqueGold : new Color(0.831f, 0.659f, 0.263f, 1f);
                _rimRenderer.enabled = true;
                _rimRenderer.startWidth = 0.032f;
                _rimRenderer.endWidth = 0.032f;
                _rimRenderer.startColor = gold;
                _rimRenderer.endColor = gold;
            }
            else if (_isHighlighted)
            {
                _rimRenderer.enabled = true;
                _rimRenderer.startWidth = 0.025f;
                _rimRenderer.endWidth = 0.025f;
                _rimRenderer.startColor = _highlightColor;
                _rimRenderer.endColor = _highlightColor;
            }
            else if (_isEditorMode)
            {
                Color ink = _theme != null
                    ? AthanasiaThemeSO.WithAlpha(_theme.InkSepia, 0.45f)
                    : new Color(0.165f, 0.118f, 0.078f, 0.45f);
                _rimRenderer.enabled = true;
                _rimRenderer.startWidth = 0.014f;
                _rimRenderer.endWidth = 0.014f;
                _rimRenderer.startColor = ink;
                _rimRenderer.endColor = ink;
            }
            else
            {
                _rimRenderer.enabled = false;
            }
        }

        private static Color ResolveTileColor(TriangleTile tile, AthanasiaThemeSO theme, bool editorMode)
        {
            if (!tile.Enabled)
            {
                return new Color(0.2f, 0.15f, 0.1f, editorMode ? 0.18f : 0f);
            }

            float alpha;
            Color baseColor;

            if (tile.IsAetherya == true)
            {
                baseColor = theme != null ? theme.Aetherya : new Color32(0x5D, 0x3B, 0x82, 0xFF);
                alpha = editorMode ? 0.55f : 0.22f;
                return AthanasiaThemeSO.WithAlpha(baseColor, alpha);
            }

            switch (tile.TileType)
            {
                case GameplayTileType.daan:
                    baseColor = theme != null ? theme.TileDaan : new Color32(0xF5, 0xF2, 0xEB, 0xFF);
                    alpha = editorMode ? 0.65f : 0.34f;
                    break;
                case GameplayTileType.pagsubok:
                    baseColor = theme != null ? theme.TilePagsubok : new Color32(0x99, 0x1B, 0x1B, 0xFF);
                    alpha = editorMode ? 0.72f : 0.42f;
                    break;
                case GameplayTileType.kapalaran:
                    baseColor = theme != null ? theme.TileKapalaran : new Color32(0x1F, 0x5E, 0x20, 0xFF);
                    alpha = editorMode ? 0.72f : 0.42f;
                    break;
                case GameplayTileType.start:
                    baseColor = theme != null ? theme.AntiqueGold : new Color32(0xD4, 0xA8, 0x43, 0xFF);
                    alpha = editorMode ? 0.65f : 0.25f;
                    break;
                case GameplayTileType.ordinary:
                    baseColor = theme != null ? theme.ParchmentLight : new Color32(0xE7, 0xD4, 0xA8, 0xFF);
                    alpha = editorMode ? 0.35f : 0.12f;
                    break;
                case GameplayTileType.empty:
                default:
                    baseColor = theme != null ? theme.ParchmentDark : new Color32(0x8B, 0x6C, 0x3E, 0xFF);
                    alpha = editorMode ? 0.15f : 0.03f;
                    break;
            }

            return AthanasiaThemeSO.WithAlpha(baseColor, alpha);
        }

        private static Material CreateUrpUnlitMaterial()
        {
            Shader shader = Shader.Find(UrpSpriteUnlitShader);
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }
            return new Material(shader) { color = Color.white };
        }
    }
}
