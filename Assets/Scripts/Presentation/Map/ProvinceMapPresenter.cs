using System;
using Presentation.Hud;
using Core.Board;
using Core.Simulation;
using UnityEngine;

namespace Presentation.Map
{
    /// <summary>
    /// Keeps the world-space province views in sync: ownership and garrison come from
    /// <see cref="GameSession.OnProvinceStateChanged"/>, selection from <see cref="HudInteraction.Changed"/>.
    /// </summary>
    public sealed class ProvinceMapPresenter : IDisposable
    {
        private struct SettlementKey : IEquatable<SettlementKey>
        {
            public SettlementTier Tier;
            public bool HasFort;
            public bool HasChurch;
            public bool HasTradingPost;

            public bool Equals(SettlementKey other) =>
                Tier == other.Tier
                && HasFort == other.HasFort
                && HasChurch == other.HasChurch
                && HasTradingPost == other.HasTradingPost;
        }

        private readonly GameSession _session;
        private readonly HudInteraction _interaction;
        private readonly ProvinceView[] _views;
        private readonly MapImpassableRenderer _impassableRenderer;
        private readonly SettlementKey[] _settlementKeys;
        private readonly Sprite[] _settlementSprites;
        private readonly int _sessionSalt;

        public ProvinceMapPresenter(
            GameSession session,
            HudInteraction interaction,
            ProvinceView[] views,
            MapImpassableRenderer impassableRenderer = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
            _views = views ?? throw new ArgumentNullException(nameof(views));
            _impassableRenderer = impassableRenderer;
            _settlementKeys = new SettlementKey[_views.Length];
            _settlementSprites = new Sprite[_views.Length];
            _sessionSalt = Environment.TickCount;

            RefreshAllProvinces();
            ShowHighlights();

            _session.OnProvinceStateChanged += ShowProvince;
            _session.StateChanged += RefreshAllProvinces;
            _session.StateChanged += ShowHighlights;
            _interaction.Changed += ShowHighlights;
        }

        public void Dispose()
        {
            _session.OnProvinceStateChanged -= ShowProvince;
            _session.StateChanged -= RefreshAllProvinces;
            _session.StateChanged -= ShowHighlights;
            _interaction.Changed -= ShowHighlights;

            for (int i = 0; i < _settlementSprites.Length; i++)
            {
                DestroySettlementSprite(i);
            }
        }

        private void RefreshAllProvinces()
        {
            for (int i = 0; i < _session.Provinces.Count; i++)
            {
                ShowProvince(_session.Provinces[i]);
            }

            _impassableRenderer?.UpdateProvinceOwners(_session.Provinces);
        }

        private void ShowProvince(ProvinceState province)
        {
            var owner = _session.GetPlayer(province.OwnerId);
            var color = owner == null ? PlayerPalette.Neutral : PlayerPalette.ForPlayerId(owner.PlayerId);
            var secondaryColor = owner == null
                ? PlayerPalette.NeutralSecondary
                : PlayerPalette.ComplementaryForPlayerId(owner.PlayerId);
            _views[province.Id].ShowState(
                province,
                color,
                owner != null,
                _session.CurrentPlayer.PlayerId,
                id => _session.GetPlayer(id)?.Faction ?? Core.Combat.FactionType.Militants,
                secondaryColor,
                _session.IsSetupCapital(province.Id));
            UpdateSettlementVisual(province);
            _impassableRenderer?.UpdateProvinceOwners(_session.Provinces);
        }

        private void UpdateSettlementVisual(ProvinceState province)
        {
            int id = province.Id;
            if (id < 0 || id >= _views.Length) return;

            SettlementTier targetTier;
            if (province.OwnerId == ProvinceState.NeutralOwner)
            {
                targetTier = SettlementTier.None;
            }
            else if (_session.IsSetupCapital(id))
            {
                targetTier = SettlementTier.City;
            }
            else if (_settlementKeys[id].Tier == SettlementTier.Town || _settlementKeys[id].Tier == SettlementTier.Village)
            {
                targetTier = _settlementKeys[id].Tier;
            }
            else
            {
                int roll = Mathf.Abs(unchecked(_sessionSalt * 397 ^ (id * 7919 + 104729))) % 100;
                targetTier = roll < 45 ? SettlementTier.Town : SettlementTier.Village;
            }

            var targetKey = new SettlementKey
            {
                Tier = targetTier,
                HasFort = province.HasFort,
                HasChurch = province.HasChurch,
                HasTradingPost = province.HasTradingPost
            };

            if (_settlementKeys[id].Equals(targetKey)) return;

            DestroySettlementSprite(id);
            _settlementKeys[id] = targetKey;

            if (targetTier != SettlementTier.None
                || targetKey.HasFort
                || targetKey.HasChurch
                || targetKey.HasTradingPost)
            {
                int seed = unchecked(_sessionSalt ^ (id * 486187739 + (int)targetTier * 16777619));
                _settlementSprites[id] = SettlementSpriteBaker.Bake(
                    targetTier,
                    seed,
                    targetKey.HasFort,
                    targetKey.HasChurch,
                    targetKey.HasTradingPost);
            }

            _views[id].SetSettlement(_settlementSprites[id]);
        }

        private void DestroySettlementSprite(int id)
        {
            var sprite = _settlementSprites[id];
            if (sprite == null) return;

            if (sprite.texture != null)
            {
                UnityEngine.Object.Destroy(sprite.texture);
            }

            UnityEngine.Object.Destroy(sprite);
            _settlementSprites[id] = null;
        }

        private void ShowHighlights()
        {
            bool inSetup = !_session.IsSetupComplete;
            for (int i = 0; i < _views.Length; i++)
            {
                bool isSelected = _interaction.SelectedProvinceId == i;
                bool isTargetOrWaypoint = inSetup
                    ? _session.IsValidSetupTarget(i)
                    : _interaction.IsValidMoveTarget(i) || _interaction.IsCaravanWaypoint(i);
                _views[i].ShowHighlight(isSelected, isTargetOrWaypoint);
            }
        }
    }
}
