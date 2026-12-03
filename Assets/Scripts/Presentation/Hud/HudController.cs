using System;
using Core.Combat;
using Core.Crisis;
using Core.Board;
using Core.Simulation;
using Presentation.Audio;
using Presentation.Config;
using Presentation.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    [RequireComponent(typeof(UIDocument))]
    public class HudController : MonoBehaviour
    {
        private const float BannerSeconds = 4f;
        private const float EndTurnConfirmSeconds = 3f;
        private const string EndTurnLabel = "End turn (Space)";
        private const string EndTurnConfirmLabel = "Confirm end turn (Space)";

        private GameSession _session;
        private HudInteraction _interaction;
        private ICrisisDirector _crisisDirector;
        private DiceRollView _diceRoll;

        private VisualElement _root;
        private VisualElement _playerFlag;
        private Label _playerLabel;
        private Label _apLabel;
        private Label _goldLabel;
        private Label _vpLabel;
        private Label _turnLabel;
        private Button _factionShiftButton;
        private VisualElement _provincePanel;
        private Label _provinceName;
        private Label _provinceOwner;
        private Label _provinceFort;
        private Label _unitListLabel;
        private VisualElement _provinceUnitList;
        private VisualElement _provinceActionsContainer;
        private VisualElement _unitPanel;
        private VisualElement _unitPanelIcon;
        private Label _unitPanelTitle;
        private Button _unitCloseButton;
        private Label _unitPanelSummary;
        private Button _moveButton;
        private VisualElement _splitRow;
        private Label _moveCountLabel;
        private Button _moveFewerButton;
        private Button _moveMoreButton;
        private VisualElement _unitActionsContainer;
        private VisualElement _shiftOverlay;
        private Label _shiftSubtitle;
        private VisualElement _shiftActionsContainer;
        private Button _shiftCloseButton;
        private Button _endTurnButton;
        private Label _statusLabel;
        private Label _banner;
        private VisualElement _victoryOverlay;
        private Label _victoryLabel;
        private float _bannerLeft;
        private VisualElement _topBar;
        private HowToPlayPanel _howToPlay;
        private SettingsPanel _settings;
        private PauseMenuView _pauseMenu;
        private TurnHandoffView _handoff;
        private StandingsView _standings;
        private StandingsView _victoryStandings;
        private int _lastPlayerId = -1;
        private ActionResult _lastReportedResult = ActionResult.Ok;
        private float _endTurnArmedLeft;
        private string _armedShiftKey;

        /// <summary>True while a menu, rules page or the turn hand-off screen covers the map.</summary>
        public bool IsInputBlocked =>
            _handoff.IsOpen || _pauseMenu.IsAnyOpen || _victoryOverlay.style.display == DisplayStyle.Flex;

        public void Initialize(GameSession session, HudInteraction interaction, ICrisisDirector crisisDirector)
        {
            _session = session;
            _interaction = interaction;
            _crisisDirector = crisisDirector;

            BindElements(GetComponent<UIDocument>().rootVisualElement);

            _session.StateChanged += Refresh;
            _session.BattleResolved += _diceRoll.Play;
            _session.ConversionResolved += _diceRoll.PlayConversion;
            _interaction.Changed += Refresh;
            _crisisDirector.OnRulesetShifted += ShowRulesetShift;
            _crisisDirector.OnVictoryAchieved += ShowVictory;

            Refresh();
        }

        public bool IsPointerOverUi(Vector2 screenPosition)
        {
            if (IsInputBlocked) return true;

            var panel = _root.panel;
            var flipped = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            return panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, flipped)) != null;
        }

        /// <summary>
        /// Space first finishes the dice presentation, so an open battle can't end the turn by accident.
        /// </summary>
        public void ConfirmOrEndTurn()
        {
            if (_handoff.IsOpen || _pauseMenu.IsAnyOpen) return;

            if (_diceRoll.IsVisible)
            {
                _diceRoll.Dismiss();
                return;
            }

            RequestEndTurn();
        }

        /// <summary>Enter starts the next player's turn from the hand-off screen.</summary>
        public void ConfirmHandoff() => _handoff.Start();

        /// <summary>Esc closes the topmost panel; otherwise cancels targeting or opens the pause menu.</summary>
        public void HandleEscape()
        {
            if (_handoff.IsOpen) return;

            if (!_pauseMenu.IsAnyOpen && _interaction.Targeting != TargetingMode.None)
            {
                _interaction.CancelTargeting();
                return;
            }

            _pauseMenu.HandleEscape();
        }

        /// <summary>
        /// Ending a turn with Action Points left needs a second press within a few seconds,
        /// so a stray Space or click doesn't throw the turn away.
        /// </summary>
        private void RequestEndTurn()
        {
            if (!_session.IsSetupComplete || _session.IsGameOver) return;

            int apLeft = _session.CurrentPlayer.ActionPoints;
            if (apLeft > 0 && _endTurnArmedLeft <= 0f)
            {
                _endTurnArmedLeft = EndTurnConfirmSeconds;
                _endTurnButton.text = EndTurnConfirmLabel;
                _statusLabel.text = HudText.EndTurnConfirm(apLeft);
                return;
            }

            DisarmEndTurn();
            _interaction.EndTurn();
        }

        private void DisarmEndTurn()
        {
            _endTurnArmedLeft = 0f;
            _endTurnButton.text = EndTurnLabel;
        }

        private void BindElements(VisualElement root)
        {
            _root = root;
            _root.pickingMode = PickingMode.Ignore;
            _playerFlag = root.Q<VisualElement>("player-flag");
            _playerLabel = root.Q<Label>("player-label");
            _apLabel = root.Q<Label>("ap-label");
            _goldLabel = root.Q<Label>("gold-label");
            _vpLabel = root.Q<Label>("vp-label");
            _turnLabel = root.Q<Label>("turn-label");
            _factionShiftButton = root.Q<Button>("faction-shift-button");

            _provincePanel = root.Q<VisualElement>("province-panel");
            _provinceName = root.Q<Label>("province-name");
            _provinceOwner = root.Q<Label>("province-owner");
            _provinceFort = root.Q<Label>("province-fort");
            _unitListLabel = root.Q<Label>("unit-list-label");
            _provinceUnitList = root.Q<VisualElement>("province-unit-list");
            _provinceActionsContainer = root.Q<VisualElement>("province-actions-container");

            _unitPanel = root.Q<VisualElement>("unit-panel");
            _unitPanelIcon = root.Q<VisualElement>("unit-panel-icon");
            _unitPanelTitle = root.Q<Label>("unit-panel-title");
            _unitCloseButton = root.Q<Button>("unit-close-button");
            _unitPanelSummary = root.Q<Label>("unit-panel-summary");
            _moveButton = root.Q<Button>("move-button");
            _splitRow = root.Q<VisualElement>("split-row");
            _moveCountLabel = root.Q<Label>("move-count-label");
            _moveFewerButton = root.Q<Button>("move-fewer-button");
            _moveMoreButton = root.Q<Button>("move-more-button");
            _unitActionsContainer = root.Q<VisualElement>("unit-actions-container");

            _shiftOverlay = root.Q<VisualElement>("shift-overlay");
            _shiftSubtitle = root.Q<Label>("shift-subtitle");
            _shiftActionsContainer = root.Q<VisualElement>("shift-actions-container");
            _shiftCloseButton = root.Q<Button>("shift-close-button");

            _endTurnButton = root.Q<Button>("end-turn-button");
            _statusLabel = root.Q<Label>("status-label");
            _banner = root.Q<Label>("ruleset-banner");
            _victoryOverlay = root.Q<VisualElement>("victory-overlay");
            _victoryLabel = root.Q<Label>("victory-label");
            _diceRoll = new DiceRollView(root);

            _factionShiftButton.clicked += _interaction.ToggleShiftDialog;
            _shiftCloseButton.clicked += _interaction.CloseShiftDialog;
            _unitCloseButton.clicked += _interaction.ClearUnitSelection;
            _moveButton.clicked += _interaction.BeginMove;
            _moveFewerButton.clicked += _interaction.DecreaseUnitsToMove;
            _moveMoreButton.clicked += _interaction.IncreaseUnitsToMove;
            _endTurnButton.clicked += RequestEndTurn;

            _topBar = root.Q<VisualElement>("top-bar");
            var hudRoot = root.Q<VisualElement>("hud-root");
            _standings = new StandingsView("Standings", "standings");
            hudRoot.Insert(1, _standings.Root);

            _victoryStandings = new StandingsView("Final standings", "victory-standings");
            var victoryCard = _victoryOverlay.ElementAt(0);
            victoryCard.Add(_victoryStandings.Root);
            var victoryButtons = new VisualElement();
            victoryButtons.AddToClassList("modal-buttons");
            victoryButtons.AddToClassList("victory-actions");
            victoryButtons.Add(ModalUi.Button("Main Menu",
                () => UnityEngine.SceneManagement.SceneManager.LoadScene(PauseMenuView.MainMenuSceneName), primary: true));
            victoryButtons.Add(ModalUi.Button("Quit", PauseMenuView.Quit));
            victoryCard.Add(victoryButtons);

            _howToPlay = new HowToPlayPanel(hudRoot);
            _settings = new SettingsPanel(hudRoot);
            _pauseMenu = new PauseMenuView(hudRoot, _howToPlay, _settings);
            _handoff = new TurnHandoffView(hudRoot);
            root.Q<Button>("menu-button").clicked += _pauseMenu.Open;
            root.Q<Button>("help-button").clicked += () => _howToPlay.Open();
            SoundBoard.AttachButtonClicks(root);

            _banner.style.display = DisplayStyle.None;
            _victoryOverlay.style.display = DisplayStyle.None;
            _shiftOverlay.style.display = DisplayStyle.None;
            _unitPanel.style.display = DisplayStyle.None;
        }

        private void Update()
        {
            if (_session == null) return;

            _diceRoll.Tick(Time.deltaTime);

            if (_endTurnArmedLeft > 0f)
            {
                _endTurnArmedLeft -= Time.unscaledDeltaTime;
                if (_endTurnArmedLeft <= 0f)
                {
                    DisarmEndTurn();
                    RefreshStatus();
                }
            }

            if (_handoff.IsOpen) return;

            if (_bannerLeft > 0f)
            {
                _bannerLeft -= Time.deltaTime;
                if (_bannerLeft <= 0f)
                {
                    _banner.style.display = DisplayStyle.None;
                }
            }
        }

        private void Refresh()
        {
            _interaction.SyncPendingTargeting();

            var player = _session.CurrentPlayer;
            _playerLabel.text = HudText.Player(player);
            _playerFlag.style.unityBackgroundImageTintColor = PlayerPalette.ForPlayerId(player.PlayerId);
            _apLabel.text = HudText.ActionPoints(player.ActionPoints, _session.Config.BaseActionPoints);
            _goldLabel.text = HudText.Gold(player.Gold);
            _vpLabel.text = HudText.VictoryPoints(player.VictoryPoints, _session.Config);
            _turnLabel.text = HudText.Turn(_session.TurnNumber);
            _endTurnButton.SetEnabled(_session.IsSetupComplete && !_session.IsGameOver);
            _topBar.style.borderBottomColor = PlayerPalette.ForPlayerId(player.PlayerId);
            _topBar.style.borderBottomWidth = 4;
            _standings.Refresh(_session);
            _howToPlay.SetPlayerLegend(PlayerLegend());
            ReportFailure();
            CheckTurnHandoff(player);

            RefreshShiftButton();
            RefreshProvincePanel();
            RefreshUnitPanel();
            RefreshShiftDialog();
            RefreshStatus();
        }

        private void RefreshShiftButton()
        {
            bool visible = _session.IsSetupComplete;
            _factionShiftButton.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            bool anyShiftAvailable = HasAnyShiftOption();
            _factionShiftButton.SetEnabled(!_session.IsGameOver && anyShiftAvailable);
            _factionShiftButton.EnableInClassList("action-button--primary", !_session.IsGameOver && anyShiftAvailable);
        }

        private bool HasAnyShiftOption()
        {
            if (_session.CanAscend() || _session.CanCapitulate()) return true;

            FactionType[] targets = { FactionType.Militants, FactionType.Zealots, FactionType.Guilds };
            for (int i = 0; i < targets.Length; i++)
            {
                if (_session.CanVoluntaryShift(targets[i])) return true;
            }

            return false;
        }

        private void RefreshProvincePanel()
        {
            if (!_session.IsSetupComplete)
            {
                _provincePanel.style.display = DisplayStyle.None;
                return;
            }

            int selected = _interaction.SelectedProvinceId;
            int viewerId = _session.CurrentPlayer.PlayerId;
            bool hasSelection = selected != HudInteraction.NoSelection;
            _provincePanel.style.display = hasSelection ? DisplayStyle.Flex : DisplayStyle.None;
            if (!hasSelection) return;

            var province = _session.Provinces[selected];
            _provinceName.text = HudText.ProvinceTitle(province);
            _provinceOwner.text = HudText.Owner(_session.GetPlayer(province.OwnerId));

            string markers = HudText.ProvinceMarkers(province, _session.GetPlayer, viewerId);
            _provinceFort.text = markers.Length > 0
                ? $"{HudText.Fort(province.HasFort)} | {markers}"
                : HudText.Fort(province.HasFort);

            RebuildProvinceUnitList(province, viewerId);
            RebuildProvinceActions(selected, province);
        }

        private void RebuildProvinceUnitList(ProvinceState province, int viewerId)
        {
            _provinceUnitList.Clear();

            bool hideUndercover = province.RebellionCell != null
                                  && !province.RebellionCell.IsOpenRebellion
                                  && province.RebellionCell.OwnerId != viewerId;
            int hiddenOwnerId = hideUndercover ? province.RebellionCell.OwnerId : ProvinceState.NeutralOwner;

            var ownerIds = new System.Collections.Generic.List<int>();
            bool hasViewerUnits = false;
            for (int i = 0; i < province.Units.Count; i++)
            {
                int ownerId = province.Units[i].OwnerPlayerId;
                if (ownerId == hiddenOwnerId) continue;
                if (ownerId == viewerId) hasViewerUnits = true;
                if (!ownerIds.Contains(ownerId))
                {
                    if (ownerId == viewerId)
                    {
                        ownerIds.Insert(0, ownerId);
                    }
                    else
                    {
                        ownerIds.Add(ownerId);
                    }
                }
            }

            if (ownerIds.Count == 0)
            {
                _unitListLabel.text = "Stationed Units: None";
                return;
            }

            _unitListLabel.text = hasViewerUnits ? "Stationed Units (click yours)" : "Stationed Units";

            UnitType[] unitTypes = { UnitType.RegularMilitary, UnitType.Missionary, UnitType.Trader };
            for (int p = 0; p < ownerIds.Count; p++)
            {
                int ownerId = ownerIds[p];
                for (int t = 0; t < unitTypes.Length; t++)
                {
                    UnitType unitType = unitTypes[t];
                    int total = 0;
                    int movable = 0;
                    for (int u = 0; u < province.Units.Count; u++)
                    {
                        var unit = province.Units[u];
                        if (unit.OwnerPlayerId != ownerId || unit.Type != unitType) continue;
                        total++;
                        if (!unit.HasActed) movable++;
                    }

                    if (total == 0) continue;

                    bool isOwn = ownerId == viewerId;
                    bool isSelected = isOwn && _interaction.SelectedUnitType == unitType;

                    VisualElement chip;
                    if (isOwn)
                    {
                        var capturedType = unitType;
                        var btn = new Button(() => _interaction.SelectUnit(capturedType)) { focusable = false };
                        btn.AddToClassList("unit-chip");
                        btn.AddToClassList("unit-chip--selectable");
                        if (isSelected) btn.AddToClassList("unit-chip--selected");
                        chip = btn;
                    }
                    else
                    {
                        chip = new VisualElement();
                        chip.AddToClassList("unit-chip");
                        chip.AddToClassList("unit-chip--enemy");
                    }

                    var dot = new VisualElement();
                    dot.AddToClassList("unit-chip__dot");
                    dot.style.backgroundColor = PlayerPalette.ForPlayerId(ownerId);

                    var icon = new VisualElement();
                    icon.AddToClassList("unit-chip__icon");
                    icon.AddToClassList(UnitIconClass(unitType));

                    var countLabel = new Label(total.ToString());
                    countLabel.AddToClassList("unit-chip__count");

                    var owner = _session.GetPlayer(ownerId);
                    string ownerName = owner != null ? $"P{owner.PlayerId} {HudText.Faction(owner.Faction)}" : $"P{ownerId}";
                    chip.tooltip = isOwn
                        ? $"{ownerName} {HudText.UnitTypeName(unitType)}: {total} ({movable} ready) — Click to command"
                        : $"{ownerName} {HudText.UnitTypeName(unitType)}: {total}";

                    chip.Add(dot);
                    chip.Add(icon);
                    chip.Add(countLabel);
                    _provinceUnitList.Add(chip);
                }
            }
        }

        private void RebuildProvinceActions(int selectedProvinceId, ProvinceState province)
        {
            _provinceActionsContainer.Clear();

            var player = _session.CurrentPlayer;
            var config = _session.Config;
            bool hasAp = !_session.IsGameOver && player.ActionPoints > 0;
            bool isOwnProvince = province.OwnerId == player.PlayerId;

            if (player.Faction != FactionType.Guilds
                && province.HasTradingPost
                && province.TradingPostOwnerId != player.PlayerId)
            {
                int guildId = province.TradingPostOwnerId;
                var guildPlayer = _session.GetPlayer(guildId);
                if (guildPlayer != null && !_session.IsEmbargoedBy(player.PlayerId, guildId))
                {
                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.EmbargoButton(guildPlayer),
                        hasAp,
                        () => _interaction.DeclareEmbargo(guildId));
                }
            }

            switch (player.Faction)
            {
                case FactionType.Militants:
                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuildFortButton(config),
                        hasAp && isOwnProvince && !province.HasFort && player.Gold >= config.FortCost,
                        _interaction.BuildFort,
                        !isOwnProvince ? HudText.OnlyOwnProvince : province.HasFort ? HudText.AlreadyHasFort : null);

                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuyButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.UnitCost,
                        _interaction.BuyUnit,
                        !isOwnProvince ? HudText.OnlyOwnProvince : null);

                    bool hasMilitantMilitary =
                        _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.RegularMilitary)
                            .Count > 0;
                    AddInquisitionButtonsIfApplicable(selectedProvinceId, hasAp && hasMilitantMilitary);
                    AddCleanseButtonsIfApplicable(selectedProvinceId, hasAp && hasMilitantMilitary);
                    break;

                case FactionType.Zealots:
                    bool hasOwnPresence = province.HasPresenceOwnedBy(player.PlayerId);
                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuyZealotUnitButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.ZealotUnitCost,
                        _interaction.BuyUnit,
                        !isOwnProvince ? HudText.OnlyOwnProvince : null);

                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuyMissionaryButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.MissionaryCost,
                        _interaction.BuyMissionary,
                        !isOwnProvince ? HudText.OnlyOwnProvince : null);

                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuildChurchButton(config),
                        hasAp && hasOwnPresence && !province.HasChurchOwnedBy(player.PlayerId) &&
                        player.Gold >= config.ChurchCost,
                        _interaction.BuildChurch,
                        !hasOwnPresence ? HudText.ChurchNeedsPresence
                        : province.HasChurchOwnedBy(player.PlayerId) ? HudText.AlreadyHasChurch : null);

                    bool hasZealotMilitary =
                        _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.RegularMilitary)
                            .Count > 0;
                    AddCleanseButtonsIfApplicable(selectedProvinceId, hasAp && hasZealotMilitary);
                    break;

                case FactionType.Guerrillas:
                    int cellCost = _session.GetRebellionCellCost(selectedProvinceId);
                    bool isNeutralProvince = province.OwnerId == ProvinceState.NeutralOwner;
                    var ownCell = province.GetRebellionCell(player.PlayerId);
                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.PlaceCellButton(cellCost),
                        hasAp && _session.CanPlaceRebellionCell(selectedProvinceId, player.PlayerId) &&
                        player.Gold >= cellCost,
                        _interaction.PlaceRebellionCell,
                        CellPlacementReason(selectedProvinceId, province, player.PlayerId));

                    if (ownCell != null)
                    {
                        AddActionButton(
                            _provinceActionsContainer,
                            HudText.BuyButton(config),
                            hasAp && player.Gold >= config.UnitCost,
                            _interaction.BuyUnit);

                        if (!ownCell.IsOpenRebellion)
                        {
                            AddActionButton(
                                _provinceActionsContainer,
                                HudText.InciteRebellionButton(),
                                hasAp && !isNeutralProvince,
                                _interaction.InciteRebellion,
                                isNeutralProvince ? HudText.InciteNeedsOwner : null);
                        }
                    }

                    break;

                case FactionType.Guilds:
                    bool hasTrader =
                        _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.Trader).Count > 0;

                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuyTraderButton(config),
                        hasAp && (isOwnProvince || province.TradingPostOwnerId == player.PlayerId)
                              && player.Gold >= config.TraderCost
                              && _session.CountPlayerUnitsOfType(player.PlayerId, UnitType.Trader) <
                              _session.CountOwnedTradingPosts(player.PlayerId),
                        _interaction.BuyTrader,
                        !(isOwnProvince || province.TradingPostOwnerId == player.PlayerId) ? HudText.TraderNeedsPost
                        : _session.CountPlayerUnitsOfType(player.PlayerId, UnitType.Trader) >=
                          _session.CountOwnedTradingPosts(player.PlayerId) ? HudText.TraderCap : null);

                    int postCost = _session.GetTradingPostBuildCost(player.PlayerId);
                    bool hasAdjacentPost = _session.HasAdjacentTradingPost(selectedProvinceId, player.PlayerId);
                    AddActionButton(
                        _provinceActionsContainer,
                        HudText.BuildTradingPostButton(postCost),
                        hasAp && !province.HasTradingPost && !hasAdjacentPost && player.Gold >= postCost,
                        _interaction.BuildTradingPost,
                        province.HasTradingPost ? HudText.AlreadyHasPost : hasAdjacentPost ? HudText.PostTooClose : null);

                    if (isOwnProvince)
                    {
                        AddActionButton(
                            _provinceActionsContainer,
                            HudText.BuyGuildUnitButton(config),
                            hasAp && player.Gold >= config.GuildUnitCost,
                            _interaction.BuyUnit);
                    }

                    if (hasTrader || province.TradingPostOwnerId == player.PlayerId)
                    {
                        var enemyIds = _session.GetCoexistingEnemyIds(selectedProvinceId);
                        for (int i = 0; i < enemyIds.Count; i++)
                        {
                            int sourceId = enemyIds[i];
                            var sourcePlayer = _session.GetPlayer(sourceId);
                            if (sourcePlayer == null) continue;

                            bool sourceEmbargoed = _session.IsEmbargoedBy(sourceId, player.PlayerId);
                            AddActionButton(
                                _provinceActionsContainer,
                                HudText.LevyEscortButton(sourcePlayer, config),
                                hasAp && !sourceEmbargoed && player.Gold >= config.DefaultLevyPrice,
                                () => _interaction.LevyEscort(sourceId),
                                sourceEmbargoed ? HudText.EmbargoedByThem : null);
                        }
                    }

                    break;
            }
        }

        private void RefreshUnitPanel()
        {
            if (!_session.IsSetupComplete || !_interaction.HasUnitSelection)
            {
                _unitPanel.style.display = DisplayStyle.None;
                return;
            }

            int selected = _interaction.SelectedProvinceId;
            var unitType = _interaction.SelectedUnitType.Value;
            var province = _session.Provinces[selected];
            var player = _session.CurrentPlayer;

            var units = _session.GetUnitsForPlayer(selected, player.PlayerId, unitType);
            if (units.Count == 0)
            {
                _unitPanel.style.display = DisplayStyle.None;
                return;
            }

            _unitPanel.style.display = DisplayStyle.Flex;
            _unitPanelIcon.RemoveFromClassList("icon--pawn");
            _unitPanelIcon.RemoveFromClassList("icon--missionary");
            _unitPanelIcon.RemoveFromClassList("icon--trader");
            _unitPanelIcon.AddToClassList(UnitIconClass(unitType));
            _unitPanelTitle.text = HudText.UnitPanelTitle(unitType);

            int movable = _interaction.MovableUnitCount;
            int unitsToMove = _interaction.UnitsToMove;
            _unitPanelSummary.text = HudText.UnitPanelSummary(units.Count, movable);

            _moveButton.SetEnabled(_session.ValidateMoveOrigin(selected) == ActionResult.Ok && movable > 0);
            _moveButton.text = HudText.MoveButton(unitsToMove);
            _splitRow.style.display = movable > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _moveCountLabel.text = HudText.UnitsToMove(unitsToMove, movable);
            _moveFewerButton.SetEnabled(unitsToMove > 1);
            _moveMoreButton.SetEnabled(unitsToMove < movable);

            RebuildUnitActions(selected, province, unitType, units.Count);
        }

        private void RebuildUnitActions(int selectedProvinceId, ProvinceState province, UnitType unitType, int unitCount)
        {
            _unitActionsContainer.Clear();

            var player = _session.CurrentPlayer;
            bool hasAp = !_session.IsGameOver && player.ActionPoints > 0;

            switch (unitType)
            {
                case UnitType.RegularMilitary:
                    var enemyIds = _session.GetCoexistingEnemyIds(selectedProvinceId);
                    for (int i = 0; i < enemyIds.Count; i++)
                    {
                        int enemyId = enemyIds[i];
                        var enemy = _session.GetPlayer(enemyId);
                        if (enemy == null) continue;

                        AddActionButton(
                            _unitActionsContainer,
                            HudText.AttackButton(enemy),
                            hasAp,
                            () => _interaction.Attack(enemyId));
                    }

                    var missionaryEnemyIds = _session.GetCoexistingMissionaryEnemyIds(selectedProvinceId);
                    for (int i = 0; i < missionaryEnemyIds.Count; i++)
                    {
                        int enemyId = missionaryEnemyIds[i];
                        var enemy = _session.GetPlayer(enemyId);
                        if (enemy == null) continue;

                        AddActionButton(
                            _unitActionsContainer,
                            HudText.AttackMissionariesButton(enemy),
                            hasAp,
                            () => _interaction.AttackMissionaries(enemyId));
                    }

                    if (player.Faction != FactionType.Guilds)
                    {
                        for (int i = 0; i < province.Units.Count; i++)
                        {
                            var u = province.Units[i];
                            if (u.Type != UnitType.Trader || u.OwnerPlayerId == player.PlayerId) continue;

                            int guildId = u.OwnerPlayerId;
                            var guildPlayer = _session.GetPlayer(guildId);
                            if (guildPlayer == null) continue;

                            bool isEmbargoed = _session.IsEmbargoedBy(player.PlayerId, guildId);
                            bool traderEscorted =
                                _session.GetUnitsForPlayer(selectedProvinceId, guildId, UnitType.RegularMilitary).Count > 0;
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.RaidCaravanButton(guildPlayer),
                                hasAp && isEmbargoed && !traderEscorted,
                                () => _interaction.RaidCaravan(guildId),
                                !isEmbargoed ? HudText.RaidNeedsEmbargo : traderEscorted ? HudText.TraderEscorted : null);
                            break;
                        }
                    }

                    if (player.Faction == FactionType.Militants)
                    {
                        bool hasOpenRebellion = false;
                        for (int i = 0; i < province.RebellionCells.Count; i++)
                        {
                            if (province.RebellionCells[i].IsOpenRebellion)
                            {
                                hasOpenRebellion = true;
                                break;
                            }
                        }

                        if (hasOpenRebellion)
                        {
                            AddActionButton(_unitActionsContainer, HudText.MartialLawButton(), hasAp, _interaction.MartialLaw);
                        }
                    }

                    break;

                case UnitType.Missionary:
                    if (player.Faction == FactionType.Zealots)
                    {
                        bool hasEnemyMilitary = _session.GetCoexistingEnemyIds(selectedProvinceId).Count > 0;
                        int selectedMissionaries = _interaction.MissionariesToConvert;

                        AddActionButton(
                            _unitActionsContainer,
                            HudText.ConsecrateButton(),
                            hasAp && province.PresenceToken == null,
                            _interaction.Consecrate,
                            province.PresenceToken != null ? HudText.AlreadyHasPresence : null);

                        if (unitCount > 1)
                        {
                            var row = new VisualElement();
                            row.style.flexDirection = FlexDirection.Row;
                            row.style.marginTop = 3;

                            var convertBtn = new Button(() => _interaction.DivineConversion(selectedMissionaries))
                            {
                                text = HudText.DivineConversionButton(selectedMissionaries, unitCount),
                                focusable = false
                            };
                            convertBtn.AddToClassList("action-button");
                            convertBtn.AddToClassList("action-button--compact");
                            convertBtn.style.flexGrow = 1;
                            convertBtn.SetEnabled(hasAp && hasEnemyMilitary);

                            var minusBtn = new Button(_interaction.DecreaseMissionariesToConvert)
                                { text = "-", focusable = false };
                            minusBtn.AddToClassList("step-button");
                            minusBtn.style.marginLeft = 4;
                            minusBtn.SetEnabled(hasAp && selectedMissionaries > 1);

                            var plusBtn = new Button(_interaction.IncreaseMissionariesToConvert)
                                { text = "+", focusable = false };
                            plusBtn.AddToClassList("step-button");
                            plusBtn.style.marginLeft = 2;
                            plusBtn.SetEnabled(hasAp && selectedMissionaries < unitCount);

                            row.Add(convertBtn);
                            row.Add(minusBtn);
                            row.Add(plusBtn);
                            _unitActionsContainer.Add(row);
                        }
                        else
                        {
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.DivineConversionButton(1, unitCount),
                                hasAp && hasEnemyMilitary,
                                () => _interaction.DivineConversion(1),
                                !hasEnemyMilitary ? HudText.NothingToConvert : null);
                        }
                    }

                    break;

                case UnitType.Trader:
                    if (player.Faction == FactionType.Guilds)
                    {
                        var traders = _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.Trader);
                        bool hasAssignedCaravan = _session.HasAssignedCaravan(selectedProvinceId, player.PlayerId);
                        bool hasReadyUnassignedTrader = false;
                        bool hasReadyAssignedTrader = false;
                        for (int i = 0; i < traders.Count; i++)
                        {
                            if (traders[i].HasActed) continue;
                            if (hasAssignedCaravan) hasReadyAssignedTrader = true;
                            else hasReadyUnassignedTrader = true;
                        }

                        if (hasAssignedCaravan)
                        {
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.AdvanceCaravanButton(),
                                hasAp && hasReadyAssignedTrader,
                                _interaction.AdvanceCaravan,
                                !hasReadyAssignedTrader ? HudText.CaravanAlreadyMoved : null);
                        }
                        else if (_interaction.IsTargetingCaravan)
                        {
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.ConfirmCaravanButton(_interaction.CaravanPath.Count),
                                hasAp && _interaction.CaravanPath.Count >= 2,
                                _interaction.ExecuteCaravan,
                                _interaction.CaravanPath.Count < 2 ? HudText.CaravanNeedsRoute : null);
                        }
                        else
                        {
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.CaravanNetworkButton(),
                                hasAp && hasReadyUnassignedTrader && province.HasTradingPost,
                                _interaction.BeginCaravan,
                                !province.HasTradingPost ? HudText.CaravanNeedsPost
                                : !hasReadyUnassignedTrader ? HudText.NoReadyTrader : null);
                        }

                        if (province.OwnerId != ProvinceState.NeutralOwner && province.OwnerId != player.PlayerId)
                        {
                            int buyoutCost = _session.GetHostileBuyoutCost(selectedProvinceId);
                            bool embargoed = _session.IsEmbargoedBy(province.OwnerId, player.PlayerId);
                            bool hasAdjacentPostForBuyout =
                                _session.HasAdjacentTradingPost(selectedProvinceId, player.PlayerId);
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.HostileBuyoutButton(buyoutCost),
                                hasAp && !province.HasFort && !embargoed && !hasAdjacentPostForBuyout &&
                                player.Gold >= buyoutCost,
                                _interaction.HostileBuyout,
                                province.HasFort ? HudText.BuyoutFortified
                                : embargoed ? HudText.EmbargoedByThem
                                : hasAdjacentPostForBuyout ? HudText.BuyoutNextToPost : null);
                        }
                    }

                    break;
            }
        }

        private void RefreshShiftDialog()
        {
            if (!_session.IsSetupComplete || !_interaction.IsShiftDialogOpen)
            {
                _shiftOverlay.style.display = DisplayStyle.None;
                _armedShiftKey = null;
                return;
            }

            _shiftOverlay.style.display = DisplayStyle.Flex;
            _shiftSubtitle.text = HudText.ShiftDialogSubtitle(_session.CurrentPlayer);
            _shiftActionsContainer.Clear();

            bool hasAp = !_session.IsGameOver && _session.CurrentPlayer.ActionPoints > 0;
            if (!hasAp && !_session.IsGameOver && !_session.CanAscend())
            {
                var note = new Label(HudText.ShiftNeedsApNote());
                note.AddToClassList("shift-option__text");
                note.AddToClassList("shift-note");
                _shiftActionsContainer.Add(note);
            }

            AddShiftButtonsIfEligible(hasAp);

            if (_shiftActionsContainer.childCount == 0)
            {
                var emptyLabel = new Label("No faction shifts are currently available.");
                emptyLabel.AddToClassList("card-text");
                _shiftActionsContainer.Add(emptyLabel);
            }
        }

        private void AddInquisitionButtonsIfApplicable(int provinceId, bool canExecute)
        {
            var targets = _session.GetInquisitionTargetIds(provinceId);
            if (!canExecute || targets.Count == 0) return;

            if (targets.Count == 1)
            {
                int targetId = targets[0];
                AddActionButton(
                    _provinceActionsContainer,
                    HudText.InquisitionButton(),
                    true,
                    () => _interaction.Inquisition(targetId));
                return;
            }

            for (int i = 0; i < targets.Count; i++)
            {
                int targetId = targets[i];
                var targetPlayer = _session.GetPlayer(targetId);
                if (targetPlayer == null) continue;
                AddActionButton(
                    _provinceActionsContainer,
                    HudText.InquisitionTargetButton(targetPlayer),
                    true,
                    () => _interaction.Inquisition(targetId));
            }
        }

        private void AddCleanseButtonsIfApplicable(int provinceId, bool canExecute)
        {
            var targets = _session.GetCleanseTargetIds(provinceId);
            if (!canExecute || targets.Count == 0) return;

            if (targets.Count == 1)
            {
                int targetId = targets[0];
                AddActionButton(
                    _provinceActionsContainer,
                    HudText.CleanseButton(),
                    true,
                    () => _interaction.CleanseProvince(targetId));
                return;
            }

            for (int i = 0; i < targets.Count; i++)
            {
                int targetId = targets[i];
                var targetPlayer = _session.GetPlayer(targetId);
                if (targetPlayer == null) continue;
                AddActionButton(
                    _provinceActionsContainer,
                    HudText.CleanseTargetButton(targetPlayer),
                    true,
                    () => _interaction.CleanseProvince(targetId));
            }
        }

        private void AddShiftButtonsIfEligible(bool hasAp)
        {
            FactionType[] targets =
            {
                FactionType.Militants,
                FactionType.Zealots,
                FactionType.Guilds
            };

            if (_session.CanAscend())
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    var target = targets[i];
                    AddShiftOption(
                        $"ascend-{target}",
                        HudText.ShiftButton(target, isAscension: true),
                        HudText.AscendDescription(target),
                        hasAp,
                        danger: false,
                        () => _interaction.Ascend(target));
                }

                return;
            }

            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                if (_session.CanVoluntaryShift(target))
                {
                    AddShiftOption(
                        $"shift-{target}",
                        HudText.ShiftButton(target, isAscension: false),
                        HudText.ShiftDescription(target),
                        hasAp,
                        danger: false,
                        () => _interaction.VoluntaryShift(target));
                }
            }

            if (_session.CanCapitulate())
            {
                AddShiftOption(
                    "capitulate",
                    HudText.CapitulateButton(),
                    HudText.CapitulateDescription(),
                    !_session.IsGameOver,
                    danger: true,
                    _interaction.Capitulate);
            }
        }

        /// <summary>
        /// A faction change can't be undone, so the first click only arms the option
        /// and the second click within the open dialog executes it.
        /// </summary>
        private void AddShiftOption(string key, string label, string description, bool enabled, bool danger, Action execute)
        {
            bool armed = _armedShiftKey == key;
            var option = new VisualElement();
            option.AddToClassList("shift-option");

            var button = new Button(() =>
            {
                if (_armedShiftKey == key)
                {
                    _armedShiftKey = null;
                    execute();
                    return;
                }

                _armedShiftKey = key;
                Refresh();
            })
            {
                text = armed ? $"Click again: {label}" : label,
                focusable = false
            };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            if (danger) button.AddToClassList("action-button--danger");
            if (armed) button.AddToClassList("action-button--armed");
            button.SetEnabled(enabled);
            option.Add(button);

            var text = new Label(description);
            text.AddToClassList("shift-option__text");
            option.Add(text);
            _shiftActionsContainer.Add(option);
        }

        /// <summary>
        /// Adds an action button. An unavailable action stays visible but greyed out; hovering or
        /// clicking it shows why in a bubble floating above the button. The bubble is absolutely
        /// positioned so it never changes the panel's height (which would move the button away
        /// from the pointer and make it flicker).
        /// </summary>
        private void AddActionButton(
            VisualElement container, string label, bool enabled, Action onClick, string reason = null)
        {
            var button = new Button { text = label, focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");

            if (enabled)
            {
                container.Add(button);
                button.clicked += onClick;
                return;
            }

            var slot = new VisualElement();
            slot.AddToClassList("unavailable-slot");
            container.Add(slot);
            slot.Add(button);

            button.AddToClassList(UnavailableClass);
            var why = new Label(UnavailableReason(label, reason)) { pickingMode = PickingMode.Ignore };
            why.AddToClassList("unavailable-reason");
            why.style.display = DisplayStyle.None;
            slot.Add(why);

            button.RegisterCallback<PointerEnterEvent>(_ => why.style.display = DisplayStyle.Flex);
            button.RegisterCallback<PointerLeaveEvent>(_ => why.style.display = DisplayStyle.None);
            button.clicked += () =>
            {
                why.style.display = DisplayStyle.Flex;
                SoundBoard.Play(Sfx.Error);
            };
        }

        public const string UnavailableClass = "action-button--unavailable";

        /// <summary>Most specific first: game over, no AP, the caller's reason, then missing gold.</summary>
        private string UnavailableReason(string label, string reason)
        {
            if (_session.IsGameOver) return HudText.Command(ActionResult.GameOver);
            var player = _session.CurrentPlayer;
            if (player.ActionPoints <= 0) return HudText.NoActionPointsReason;
            if (reason != null) return reason;

            var match = System.Text.RegularExpressions.Regex.Match(label, @"\((\d+)G\)");
            if (match.Success && int.TryParse(match.Groups[1].Value, out int cost) && player.Gold < cost)
            {
                return HudText.NotEnoughGoldReason(cost, player.Gold);
            }

            return HudText.NotAvailableHere;
        }

        private string CellPlacementReason(int provinceId, ProvinceState province, int playerId)
        {
            if (_session.CanPlaceRebellionCell(provinceId, playerId)) return null;
            if (province.OwnerId == ProvinceState.NeutralOwner) return HudText.CellNeedsOwner;
            if (province.GetRebellionCell(playerId) != null) return HudText.AlreadyHasCell;
            if (_session.CountRebelProvinces(playerId) >= _session.Config.AscensionProvinceThreshold)
            {
                return HudText.CellLimitReached;
            }

            return HudText.CellMustBeAdjacent;
        }

        private static string UnitIconClass(UnitType type) => type switch
        {
            UnitType.Missionary => "icon--missionary",
            UnitType.Trader => "icon--trader",
            _ => "icon--pawn"
        };

        private void RefreshStatus()
        {
            if (_endTurnArmedLeft > 0f)
            {
                _statusLabel.text = HudText.EndTurnConfirm(_session.CurrentPlayer.ActionPoints);
                return;
            }

            string failure = HudText.Command(_interaction.LastResult);
            if (failure.Length > 0)
            {
                _statusLabel.text = failure;
                return;
            }

            if (!_session.IsSetupComplete)
            {
                _statusLabel.text = HudText.SetupHint(_session.SetupPhase, _session.CurrentPlayer);
                return;
            }

            if (!_session.IsGameOver && _session.CurrentPlayer.ActionPoints <= 0)
            {
                _statusLabel.text = HudText.NoActionPointsHint();
                return;
            }

            _statusLabel.text = HudText.Hint(
                _interaction.SelectedProvinceId != HudInteraction.NoSelection,
                _interaction.IsTargetingMove,
                _interaction.IsSelectingGuildCapital,
                _session.PendingGuildTransitionPostsRemaining);
        }

        private void ShowRulesetShift(CrisisShiftResult shift)
        {
            _banner.text = HudText.RulesetShift(shift);
            _banner.style.display = DisplayStyle.Flex;
            _bannerLeft = BannerSeconds;
        }

        private void ShowVictory(PlayerProfile winner)
        {
            _victoryLabel.text = HudText.Victory(winner);
            _victoryStandings.Refresh(_session);
            _pauseMenu.Close();
            _victoryOverlay.style.display = DisplayStyle.Flex;
            _victoryOverlay.BringToFront();
            SoundBoard.Play(Sfx.Victory);
        }

        private void CheckTurnHandoff(PlayerProfile player)
        {
            if (player.PlayerId == _lastPlayerId) return;

            bool firstTurn = _lastPlayerId < 0;
            _lastPlayerId = player.PlayerId;
            DisarmEndTurn();
            if (_session.IsGameOver) return;

            _handoff.Show(player, _session.TurnNumber, !_session.IsSetupComplete, () =>
            {
                SoundBoard.Play(Sfx.TurnStart);
                if (firstTurn && !GameSettings.HasSeenHowToPlay)
                {
                    GameSettings.HasSeenHowToPlay = true;
                    _howToPlay.Open();
                }
            });
        }

        private void ReportFailure()
        {
            var result = _interaction.LastResult;
            if (result != ActionResult.Ok && result != _lastReportedResult) SoundBoard.Play(Sfx.Error);
            _lastReportedResult = result;
        }

        private System.Collections.Generic.List<(string Label, Color Color)> PlayerLegend()
        {
            var players = StandingsView.SortedPlayers(_session);
            players.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            var legend = new System.Collections.Generic.List<(string Label, Color Color)>(players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                legend.Add((HudText.Player(players[i]), PlayerPalette.ForPlayerId(players[i].PlayerId)));
            }

            return legend;
        }

        private void OnDestroy()
        {
            if (_session == null) return;

            _session.StateChanged -= Refresh;
            _session.BattleResolved -= _diceRoll.Play;
            _session.ConversionResolved -= _diceRoll.PlayConversion;
            _interaction.Changed -= Refresh;
            if (_crisisDirector != null)
            {
                _crisisDirector.OnRulesetShifted -= ShowRulesetShift;
                _crisisDirector.OnVictoryAchieved -= ShowVictory;
            }
        }
    }
}