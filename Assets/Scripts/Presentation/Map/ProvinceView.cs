using System;
using Core.Board;
using Core.Combat;
using Core.Setup;
using TMPro;
using UnityEngine;

namespace Presentation.Map
{
    [RequireComponent(typeof(SpriteRenderer), typeof(Collider2D))]
    public class ProvinceView : MonoBehaviour
    {
        private const float SelectedScale = 1.12f;
        private const float TargetScale = 1.06f;
        private const float TargetLighten = 0.35f;

        // The terrain keeps its own colours and only leans towards the owner, whose colour shows on the rim.
        private const float TerrainTint = 0.18f;

        // The banner sits on the owner's own hexagon, so it needs a darker shade to stay visible.
        private const float BannerDarken = 0.45f;

        private static readonly Color SelectedOutlineColor = new(1f, 0.92f, 0.45f, 1f);
        private static readonly Color TargetOutlineColor = new(0.45f, 0.95f, 1f, 1f);

        private static Sprite _circleFillSprite;
        private static Sprite _circleRingSprite;
        private static Sprite _pillFillSprite;
        private static Sprite _pillBorderSprite;
        private static Sprite _capitalStarSprite;

        private static readonly Color PresenceTint = new(0.55f, 0.88f, 1f, 1f);
        private static readonly Color OpenRebellionTint = new(1f, 0.45f, 0.2f, 1f);

        // Distance between unit chips, in province-local units.
        private const float ChipSpacing = 0.48f;
        private const float ChipHitRadiusLocal = 0.26f;
        private const float ChipScale = 1.25f;

        /// <summary>
        /// One owner + unit type group: a ring in the owner's colour, a white type icon and the unit count.
        /// </summary>
        [Serializable]
        private struct UnitChip
        {
            public Transform Root;
            public SpriteRenderer Ring;
            public SpriteRenderer Icon;
            public TextMeshPro Count;
        }

        [SerializeField] private int _provinceId;
        [SerializeField] private string _displayName;
        [SerializeField] private int _startingOwnerId;
        [SerializeField] private int _startingUnits;
        [SerializeField] private int _startingMissionaries;
        [SerializeField] private bool _hasStartingChurch;
        [SerializeField] private int _startingRebellionCellOwnerId = ProvinceSeed.NoRebellionCell;
        [SerializeField] private bool _hasFort;
        [SerializeField] private int[] _neighbours;
        [SerializeField] private SpriteRenderer _outline;
        [SerializeField] private SpriteRenderer _terrain;
        [SerializeField] private TextMeshPro _nameLabel;
        [SerializeField] private SpriteRenderer _ownerBanner;
        [SerializeField] private TextMeshPro _unitCount;
        [SerializeField] private SpriteRenderer _fortBadge;
        [SerializeField] private SpriteRenderer _churchBadge;
        [SerializeField] private SpriteRenderer _presenceBadge;
        [SerializeField] private SpriteRenderer _rebellionBadge;
        [SerializeField] private int _startingTraders;
        [SerializeField] private int _tradingPostOwnerId = ProvinceState.NoTradingPost;
        [SerializeField] private SpriteRenderer _tradingPostBadge;
        [SerializeField] private bool _hasStartingPresence;
        [SerializeField] private int _startingRebellionUnits;

        [Header("Units, buildings and tokens")]
        [SerializeField] private UnitChip[] _unitChips;
        [SerializeField] private Sprite _soldierIcon;
        [SerializeField] private Sprite _missionaryIcon;
        [SerializeField] private Sprite _traderIcon;
        [SerializeField] private Sprite _undercoverCellSprite;
        [SerializeField] private Sprite _openRebellionSprite;

        private int[] _groupOwners;
        private UnitType[] _groupTypes;
        private int[] _groupCounts;
        private int _activeGroupCount;
        private readonly System.Collections.Generic.Dictionary<(UnitType, int), Sprite> _unitSpriteCache = new();

        private SpriteRenderer _renderer;
        private SpriteRenderer _settlementRenderer;
        private Transform _nameplateRoot;
        private SpriteRenderer _nameplateBg;
        private SpriteRenderer _nameplateBorder;
        private SpriteRenderer _nameplateCapitalStar;
        private Vector3 _baseScale;
        private Color _ownerColor;
        private bool _isMoveTarget;

        public int ProvinceId => _provinceId;

        private void Awake()
        {
            _renderer = GetComponent<SpriteRenderer>();
            _baseScale = transform.localScale;

            EnsureCircleSprites();
            EnsureNameplateSprites();
            ApplyCircularShape();
            EnsureNameplateHierarchy();

            int chips = _unitChips?.Length ?? 0;
            _groupOwners = new int[chips];
            _groupTypes = new UnitType[chips];
            _groupCounts = new int[chips];
        }

        private void ApplyCircularShape()
        {
            if (_renderer != null)
            {
                _renderer.enabled = false;
            }

            var shadow = transform.Find("Shadow");
            if (shadow != null && shadow.TryGetComponent<SpriteRenderer>(out var shadowRenderer))
            {
                shadowRenderer.enabled = false;
            }

            if (_outline != null)
            {
                _outline.sprite = _circleRingSprite;
                _outline.transform.localScale = Vector3.one * 1.14f;
                _outline.enabled = false;
            }

            if (_terrain != null)
            {
                _terrain.enabled = false;
            }

            if (_settlementRenderer == null)
            {
                var settlementGo = new GameObject("Settlement");
                settlementGo.transform.SetParent(transform, false);
                settlementGo.transform.localPosition = Vector3.zero;
                settlementGo.transform.localScale = Vector3.one;
                _settlementRenderer = settlementGo.AddComponent<SpriteRenderer>();
                _settlementRenderer.sortingOrder = 2;
                _settlementRenderer.enabled = false;
            }

            if (TryGetComponent<PolygonCollider2D>(out var polyCollider))
            {
                const int segments = 24;
                const float radius = 0.48f;
                var pts = new Vector2[segments];
                for (int i = 0; i < segments; i++)
                {
                    float angle = (i / (float)segments) * Mathf.PI * 2f;
                    pts[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                }

                polyCollider.points = pts;
            }
        }

        private static void EnsureCircleSprites()
        {
            if (_circleFillSprite != null && _circleRingSprite != null) return;

            const int size = 128;
            const float ppu = 134f; // ~0.955 local units diameter, slightly smaller than hexagon incircle
            var pivot = new Vector2(0.5f, 0.5f);

            var fillTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var fillPixels = new Color32[size * size];
            var ringPixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float outerRadius = size * 0.48f;
            float innerRingRadius = size * 0.40f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float fillAlpha = Mathf.Clamp01(outerRadius - dist + 0.5f);
                    float ringOuter = Mathf.Clamp01(outerRadius - dist + 0.5f);
                    float ringInner = Mathf.Clamp01(dist - innerRingRadius + 0.5f);
                    float ringAlpha = Mathf.Min(ringOuter, ringInner);

                    int idx = y * size + x;
                    fillPixels[idx] = new Color32(255, 255, 255, (byte)(fillAlpha * 255f));
                    ringPixels[idx] = new Color32(255, 255, 255, (byte)(ringAlpha * 255f));
                }
            }

            fillTex.SetPixels32(fillPixels);
            fillTex.Apply(false, true);
            ringTex.SetPixels32(ringPixels);
            ringTex.Apply(false, true);

            _circleFillSprite = Sprite.Create(fillTex, new Rect(0, 0, size, size), pivot, ppu);
            _circleRingSprite = Sprite.Create(ringTex, new Rect(0, 0, size, size), pivot, ppu);
        }

        private static void EnsureNameplateSprites()
        {
            if (_pillFillSprite != null && _pillBorderSprite != null && _capitalStarSprite != null) return;

            const int w = 128;
            const int h = 32;
            var pivot = new Vector2(0.5f, 0.5f);
            float radius = h * 0.46f;
            float borderThickness = 2.4f;

            var fillTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var borderTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var fillPixels = new Color32[w * h];
            var borderPixels = new Color32[w * h];
            float halfW = w * 0.5f - radius;
            float centerX = (w - 1) * 0.5f;
            float centerY = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - centerX) - halfW);
                    float dy = y - centerY;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float outerAlpha = Mathf.Clamp01(radius - dist + 0.6f);
                    float innerAlpha = Mathf.Clamp01(dist - (radius - borderThickness) + 0.6f);
                    float borderAlpha = Mathf.Min(outerAlpha, innerAlpha);

                    int idx = y * w + x;
                    fillPixels[idx] = new Color32(255, 255, 255, (byte)(outerAlpha * 255f));
                    borderPixels[idx] = new Color32(255, 255, 255, (byte)(borderAlpha * 255f));
                }
            }

            fillTex.SetPixels32(fillPixels);
            fillTex.Apply(false, true);
            borderTex.SetPixels32(borderPixels);
            borderTex.Apply(false, true);

            _pillFillSprite = Sprite.Create(fillTex, new Rect(0, 0, w, h), pivot, w);
            _pillBorderSprite = Sprite.Create(borderTex, new Rect(0, 0, w, h), pivot, w);

            // 5-point star sprite for capitals
            const int s = 32;
            var starTex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var starPixels = new Color32[s * s];
            float sc = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float px = (x - sc) / (s * 0.45f);
                    float py = (y - sc) / (s * 0.45f);
                    float r = Mathf.Sqrt(px * px + py * py);
                    float angle = Mathf.Atan2(py, px) - Mathf.PI * 0.5f;
                    float sector = Mathf.Abs(Mathf.Repeat(angle + Mathf.PI / 5f, Mathf.PI * 2f / 5f) - Mathf.PI / 5f);
                    float starR = Mathf.Lerp(0.95f, 0.40f, sector / (Mathf.PI / 5f));
                    float alpha = Mathf.Clamp01((starR - r) * 8f + 0.5f);
                    starPixels[y * s + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            starTex.SetPixels32(starPixels);
            starTex.Apply(false, true);
            _capitalStarSprite = Sprite.Create(starTex, new Rect(0, 0, s, s), pivot, s);
        }

        private void EnsureNameplateHierarchy()
        {
            if (_ownerBanner != null) _ownerBanner.enabled = false;

            if (_nameplateRoot != null) return;

            var rootGo = new GameObject("CivNameplate");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = _nameLabel != null
                ? _nameLabel.transform.localPosition
                : new Vector3(0f, -0.44f, 0f);
            _nameplateRoot = rootGo.transform;

            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(_nameplateRoot, false);
            _nameplateBg = bgGo.AddComponent<SpriteRenderer>();
            _nameplateBg.sprite = _pillFillSprite;
            _nameplateBg.sortingOrder = 8;

            var borderGo = new GameObject("Border");
            borderGo.transform.SetParent(_nameplateRoot, false);
            _nameplateBorder = borderGo.AddComponent<SpriteRenderer>();
            _nameplateBorder.sprite = _pillBorderSprite;
            _nameplateBorder.sortingOrder = 9;

            var starGo = new GameObject("CapitalStar");
            starGo.transform.SetParent(_nameplateRoot, false);
            _nameplateCapitalStar = starGo.AddComponent<SpriteRenderer>();
            _nameplateCapitalStar.sprite = _capitalStarSprite;
            _nameplateCapitalStar.sortingOrder = 10;
            _nameplateCapitalStar.enabled = false;

            if (_nameLabel != null)
            {
                _nameLabel.sortingOrder = 11;
                _nameLabel.color = new Color(0.97f, 0.96f, 0.92f, 1f);
            }
        }

        public void ConfigureFromSeed(ProvinceSeed seed)
        {
            _provinceId = seed.Id;
            _displayName = string.Empty;
            _startingOwnerId = seed.OwnerId;
            _startingUnits = seed.RegularUnits;
            _startingMissionaries = seed.Missionaries;
            _hasStartingChurch = seed.HasChurch;
            _hasStartingPresence = seed.HasPresenceToken;
            _startingRebellionCellOwnerId = seed.RebellionCellOwnerId;
            _startingRebellionUnits = seed.RebellionUnits;
            _hasFort = seed.HasFort;
            _startingTraders = seed.Traders;
            _tradingPostOwnerId = seed.TradingPostOwnerId;

            var neighbours = new int[seed.Neighbours.Count];
            for (int i = 0; i < seed.Neighbours.Count; i++) neighbours[i] = seed.Neighbours[i];
            _neighbours = neighbours;
        }

        public void SetTerrain(Sprite terrain)
        {
            if (_terrain == null) return;

            _terrain.sprite = terrain;
            _terrain.enabled = false;
        }

        public void SetSettlement(Sprite settlement)
        {
            if (_settlementRenderer == null) return;

            _settlementRenderer.sprite = settlement;
            _settlementRenderer.enabled = settlement != null;
        }

        public ProvinceSeed ToSeed() =>
            new(_provinceId, string.Empty, _hasFort, _neighbours, _startingOwnerId, _startingUnits,
                _startingMissionaries, _hasStartingChurch, _startingRebellionCellOwnerId,
                _startingTraders, _tradingPostOwnerId, _hasStartingPresence, _startingRebellionUnits);

        public void ShowState(ProvinceState province, Color ownerColor, bool hasOwner,
            int viewerPlayerId = ProvinceState.NeutralOwner,
            Func<int, FactionType> getOwnerFaction = null,
            Color? secondaryColor = null,
            bool isCapital = false)
        {
            _ownerColor = ownerColor;
            Color accentColor = secondaryColor ?? (hasOwner ? Color.Lerp(ownerColor, Color.white, 0.55f) : PlayerPalette.NeutralSecondary);
            FactionType? viewerFaction = getOwnerFaction != null && viewerPlayerId != ProvinceState.NeutralOwner
                ? getOwnerFaction(viewerPlayerId)
                : null;

            int visibleUnits = 0;
            int groups = 0;
            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                FactionType ownerFaction = getOwnerFaction != null ? getOwnerFaction(unit.OwnerPlayerId) : unit.OriginalFaction;
                if (!ProvinceVisibility.IsUnitVisibleTo(province, unit, ownerFaction, viewerPlayerId, viewerFaction))
                {
                    continue;
                }
                visibleUnits++;
                groups = AddToGroup(unit, groups);
            }

            if (_unitCount != null) _unitCount.text = visibleUnits.ToString();
            ShowUnitChips(groups);
            _fortBadge.enabled = false;
            if (_ownerBanner != null) _ownerBanner.enabled = false;

            if (_churchBadge != null) _churchBadge.enabled = false;

            if (_presenceBadge != null)
            {
                _presenceBadge.enabled = province.PresenceToken != null;
                _presenceBadge.color = PresenceTint;
            }

            if (_rebellionBadge != null)
            {
                bool showCell = false;
                bool hasOpen = false;
                for (int i = 0; i < province.RebellionCells.Count; i++)
                {
                    var cell = province.RebellionCells[i];
                    if (cell.IsOpenRebellion)
                    {
                        showCell = true;
                        hasOpen = true;
                    }
                    else if (cell.OwnerId == viewerPlayerId || viewerFaction == FactionType.Guerrillas)
                    {
                        showCell = true;
                    }
                }

                _rebellionBadge.enabled = showCell;
                if (showCell)
                {
                    if (_openRebellionSprite != null && _undercoverCellSprite != null)
                    {
                        _rebellionBadge.sprite = hasOpen ? _openRebellionSprite : _undercoverCellSprite;
                    }

                    _rebellionBadge.color = hasOpen ? OpenRebellionTint : Color.white;
                }
            }

            if (_tradingPostBadge != null) _tradingPostBadge.enabled = false;

            string displayName = string.IsNullOrEmpty(province.Name) ? $"#{province.Id}" : province.Name;
            if (_nameLabel != null)
            {
                _nameLabel.text = displayName;
            }

            UpdateNameplateVisuals(displayName, ownerColor, accentColor, hasOwner, isCapital);
            ApplyColor();
        }

        private void UpdateNameplateVisuals(
            string displayName,
            Color ownerColor,
            Color accentColor,
            bool hasOwner,
            bool isCapital)
        {
            EnsureNameplateHierarchy();

            float pillWidth = Mathf.Clamp(0.68f + displayName.Length * 0.068f + (isCapital ? 0.16f : 0f), 0.84f, 1.92f);
            const float pillHeight = 0.26f;

            if (_nameplateBg != null)
            {
                _nameplateBg.transform.localScale = new Vector3(pillWidth, pillHeight * 4f, 1f);
                Color bgColor = hasOwner
                    ? Color.Lerp(ownerColor, new Color(0.08f, 0.09f, 0.12f), 0.52f)
                    : new Color(0.16f, 0.18f, 0.21f);
                bgColor.a = hasOwner ? 0.94f : 0.82f;
                _nameplateBg.color = bgColor;
            }

            if (_nameplateBorder != null)
            {
                _nameplateBorder.transform.localScale = new Vector3(pillWidth, pillHeight * 4f, 1f);
                Color borderColor = hasOwner ? accentColor : new Color(0.58f, 0.62f, 0.68f);
                borderColor.a = hasOwner ? 0.96f : 0.72f;
                _nameplateBorder.color = borderColor;
            }

            if (_nameplateCapitalStar != null)
            {
                _nameplateCapitalStar.enabled = hasOwner && isCapital;
                _nameplateCapitalStar.color = accentColor;
                _nameplateCapitalStar.transform.localPosition = new Vector3(-(pillWidth * 0.5f) + 0.12f, 0f, 0f);
                _nameplateCapitalStar.transform.localScale = Vector3.one * 0.14f;
            }

            if (_nameLabel != null && _nameplateRoot != null)
            {
                var pos = _nameplateRoot.localPosition;
                _nameLabel.transform.localPosition = new Vector3(
                    pos.x + (hasOwner && isCapital ? 0.07f : 0f),
                    pos.y,
                    pos.z);
            }
        }

        public void ShowHighlight(bool isSelected, bool isMoveTarget)
        {
            _isMoveTarget = isMoveTarget;
            float scale = isSelected ? SelectedScale : isMoveTarget ? TargetScale : 1f;
            transform.localScale = _baseScale * scale;

            if (_outline != null)
            {
                _outline.enabled = isSelected || isMoveTarget;
                _outline.color = isSelected ? SelectedOutlineColor : TargetOutlineColor;
            }

            ApplyColor();
        }

        /// <summary>
        /// Counts the unit into its owner + type group. Units beyond the last chip join the last group's count.
        /// </summary>
        private int AddToGroup(UnitInstance unit, int groups)
        {
            for (int g = 0; g < groups; g++)
            {
                if (_groupOwners[g] == unit.OwnerPlayerId && _groupTypes[g] == unit.Type)
                {
                    _groupCounts[g]++;
                    return groups;
                }
            }

            if (groups == _groupCounts.Length)
            {
                if (groups > 0) _groupCounts[groups - 1]++;
                return groups;
            }

            _groupOwners[groups] = unit.OwnerPlayerId;
            _groupTypes[groups] = unit.Type;
            _groupCounts[groups] = 1;
            return groups + 1;
        }

        private void ShowUnitChips(int groups)
        {
            _activeGroupCount = groups;
            if (_unitChips == null) return;

            float firstX = -(groups - 1) * ChipSpacing * 0.5f;
            for (int i = 0; i < _unitChips.Length; i++)
            {
                var chip = _unitChips[i];
                bool isShown = i < groups;
                chip.Root.gameObject.SetActive(isShown);
                if (!isShown) continue;

                var position = chip.Root.localPosition;
                chip.Root.localPosition = new Vector3(firstX + i * ChipSpacing, position.y, position.z);
                chip.Root.localScale = Vector3.one * ChipScale;
                chip.Ring.color = PlayerPalette.ForPlayerId(_groupOwners[i]);
                chip.Icon.sprite = GetOrBakeUnitSprite(_groupTypes[i], _groupOwners[i]);
                chip.Count.text = _groupCounts[i].ToString();
            }
        }

        public bool TryGetUnitChipAt(Vector2 worldPosition, out int ownerPlayerId, out UnitType unitType)
        {
            ownerPlayerId = ProvinceState.NeutralOwner;
            unitType = UnitType.RegularMilitary;

            if (_unitChips == null || _activeGroupCount <= 0) return false;

            float maxDist = ChipHitRadiusLocal * Mathf.Abs(transform.lossyScale.x);
            float bestDistSq = maxDist * maxDist;
            int bestIndex = -1;

            int count = Mathf.Min(_activeGroupCount, _unitChips.Length);
            for (int i = 0; i < count; i++)
            {
                var root = _unitChips[i].Root;
                if (root == null || !root.gameObject.activeInHierarchy) continue;

                Vector2 delta = worldPosition - (Vector2)root.position;
                float distSq = delta.sqrMagnitude;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0) return false;

            ownerPlayerId = _groupOwners[bestIndex];
            unitType = _groupTypes[bestIndex];
            return true;
        }

        private Sprite GetOrBakeUnitSprite(UnitType type, int ownerPlayerId)
        {
            var key = (type, ownerPlayerId);
            if (_unitSpriteCache.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }

            Color ownerColor = PlayerPalette.ForPlayerId(ownerPlayerId);
            Sprite baked = UnitSpriteBaker.Bake(type, ownerColor);
            _unitSpriteCache[key] = baked;
            return baked;
        }

        private void OnDestroy()
        {
            foreach (var sprite in _unitSpriteCache.Values)
            {
                if (sprite == null) continue;
                if (sprite.texture != null) Destroy(sprite.texture);
                Destroy(sprite);
            }

            _unitSpriteCache.Clear();
        }

        private Sprite IconFor(UnitType type) => type switch
        {
            UnitType.Missionary => _missionaryIcon,
            UnitType.Trader => _traderIcon,
            _ => _soldierIcon
        };

        private void ApplyColor()
        {
            _renderer.color = _isMoveTarget ? Color.Lerp(_ownerColor, Color.white, TargetLighten) : _ownerColor;
            if (_terrain != null) _terrain.color = Color.Lerp(Color.white, _ownerColor, TerrainTint);
        }
    }
}