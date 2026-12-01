using System;
using Presentation.Hud;
using Core.Board;
using Core.Simulation;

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
            _impassableRenderer?.UpdateProvinceOwners(_session.Provinces);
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