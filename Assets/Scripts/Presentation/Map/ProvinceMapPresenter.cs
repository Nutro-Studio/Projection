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
        private readonly GameSession _session;
        private readonly HudInteraction _interaction;
        private readonly ProvinceView[] _views;
        private readonly MapImpassableRenderer _impassableRenderer;
        private readonly SettlementTier[] _settlementTiers;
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
            _settlementTiers = new SettlementTier[_views.Length];
            _settlementSprites = new Sprite[_views.Length];
            _sessionSalt = Environment.TickCount;

            RefreshAllProvinces();
            ShowHighlights();

            _session.OnProvinceStateChanged += ShowProvince;
            _session.StateChanged += RefreshAllProvinces;
            _interaction.Changed += ShowHighlights;
        }

        public void Dispose()
        {
            _session.OnProvinceStateChanged -= ShowProvince;
            _session.StateChanged -= RefreshAllProvinces;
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
            _views[province.Id].ShowState(
                province,
                color,
                owner != null,
                _session.CurrentPlayer.PlayerId,
                id => _session.GetPlayer(id)?.Faction ?? Core.Combat.FactionType.Militants);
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
            else if (_settlementTiers[id] == SettlementTier.Town || _settlementTiers[id] == SettlementTier.Village)
            {
                targetTier = _settlementTiers[id];
            }
            else
            {
                // Randomly scatter towns and villages across non-capital realm & newly captured provinces
                int roll = Mathf.Abs(unchecked(_sessionSalt * 397 ^ (id * 7919 + 104729))) % 100;
                targetTier = roll < 45 ? SettlementTier.Town : SettlementTier.Village;
            }

            if (_settlementTiers[id] == targetTier) return;

            DestroySettlementSprite(id);
            _settlementTiers[id] = targetTier;

            if (targetTier != SettlementTier.None)
            {
                int seed = unchecked(_sessionSalt ^ (id * 486187739 + (int)targetTier * 16777619));
                _settlementSprites[id] = SettlementSpriteBaker.Bake(targetTier, seed);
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
