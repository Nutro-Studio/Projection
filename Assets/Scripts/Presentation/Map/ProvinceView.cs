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

        private static readonly Color IdleOutlineColor = new(0.12f, 0.15f, 0.18f, 0.65f);
        private static readonly Color SelectedOutlineColor = new(1f, 0.92f, 0.45f, 1f);
        private static readonly Color TargetOutlineColor = new(0.45f, 0.95f, 1f, 1f);

        private static readonly Color PresenceTint = new(0.55f, 0.88f, 1f, 1f);
        private static readonly Color OpenRebellionTint = new(1f, 0.45f, 0.2f, 1f);

        // Distance between unit chips, in province-local units.
        private const float ChipSpacing = 0.24f;
        private const float ChipHitRadiusLocal = 0.13f;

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

        private SpriteRenderer _renderer;
        private Vector3 _baseScale;
        private Color _ownerColor;
        private bool _isMoveTarget;

        public int ProvinceId => _provinceId;

        private void Awake()
        {
            _renderer = GetComponent<SpriteRenderer>();
            _baseScale = transform.localScale;

            int chips = _unitChips?.Length ?? 0;
            _groupOwners = new int[chips];
            _groupTypes = new UnitType[chips];
            _groupCounts = new int[chips];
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
            _terrain.enabled = terrain != null;
        }

        public ProvinceSeed ToSeed() =>
            new(_provinceId, string.Empty, _hasFort, _neighbours, _startingOwnerId, _startingUnits,
                _startingMissionaries, _hasStartingChurch, _startingRebellionCellOwnerId,
                _startingTraders, _tradingPostOwnerId, _hasStartingPresence, _startingRebellionUnits);

        public void ShowState(ProvinceState province, Color ownerColor, bool hasOwner,
            int viewerPlayerId = ProvinceState.NeutralOwner)
        {
            _ownerColor = ownerColor;

            bool hasUndercoverCell = province.RebellionCell != null && !province.RebellionCell.IsOpenRebellion;
            int cellOwnerId = province.RebellionCell?.OwnerId ?? ProvinceState.NeutralOwner;
            bool hideUndercoverGuerrillas = hasUndercoverCell && cellOwnerId != viewerPlayerId;

            int visibleUnits = 0;
            int groups = 0;
            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                if (hideUndercoverGuerrillas && unit.OwnerPlayerId == cellOwnerId) continue;
                visibleUnits++;
                groups = AddToGroup(unit, groups);
            }

            if (_unitCount != null) _unitCount.text = visibleUnits.ToString();
            ShowUnitChips(groups);
            _fortBadge.enabled = province.HasFort;
            _ownerBanner.enabled = hasOwner;
            _ownerBanner.color = Color.Lerp(ownerColor, Color.black, BannerDarken);

            if (_churchBadge != null) _churchBadge.enabled = province.HasChurch;

            if (_presenceBadge != null)
            {
                _presenceBadge.enabled = province.PresenceToken != null;
                _presenceBadge.color = PresenceTint;
            }

            if (_rebellionBadge != null)
            {
                bool showCell = province.RebellionCell != null
                                && (province.RebellionCell.IsOpenRebellion ||
                                    province.RebellionCell.OwnerId == viewerPlayerId);
                _rebellionBadge.enabled = showCell;
                if (showCell)
                {
                    bool isOpen = province.RebellionCell.IsOpenRebellion;
                    if (_openRebellionSprite != null && _undercoverCellSprite != null)
                    {
                        _rebellionBadge.sprite = isOpen ? _openRebellionSprite : _undercoverCellSprite;
                    }

                    _rebellionBadge.color = isOpen ? OpenRebellionTint : Color.white;
                }
            }

            if (_tradingPostBadge != null) _tradingPostBadge.enabled = province.HasTradingPost;

            if (_nameLabel != null)
            {
                _nameLabel.text = $"#{province.Id}";
            }

            ApplyColor();
        }

        public void ShowHighlight(bool isSelected, bool isMoveTarget)
        {
            _isMoveTarget = isMoveTarget;
            float scale = isSelected ? SelectedScale : isMoveTarget ? TargetScale : 1f;
            transform.localScale = _baseScale * scale;

            if (_outline != null)
            {
                _outline.enabled = true;
                _outline.color = isSelected
                    ? SelectedOutlineColor
                    : isMoveTarget
                        ? TargetOutlineColor
                        : IdleOutlineColor;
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
                chip.Ring.color = PlayerPalette.ForPlayerId(_groupOwners[i]);
                chip.Icon.sprite = IconFor(_groupTypes[i]);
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