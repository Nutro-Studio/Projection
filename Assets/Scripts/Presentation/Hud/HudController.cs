using System;
using Core.Combat;
using Core.Crisis;
using Core.Board;
using Core.Simulation;
using Presentation.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    [RequireComponent(typeof(UIDocument))]
    public class HudController : MonoBehaviour
    {
        private const float BannerSeconds = 4f;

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
        private VisualElement _provincePanel;
        private Label _provinceName;
        private Label _provinceOwner;
        private Label _provinceUnits;
        private Label _provinceFort;
        private Button _buyButton;
        private Button _moveButton;
        private VisualElement _splitRow;
        private Button _filterTypeButton;
        private Label _moveCountLabel;
        private Button _moveFewerButton;
        private Button _moveMoreButton;
        private VisualElement _dynamicActionsContainer;
        private Button _endTurnButton;
        private Label _statusLabel;
        private Label _banner;
        private VisualElement _victoryOverlay;
        private Label _victoryLabel;
        private float _bannerLeft;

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
            var panel = _root.panel;
            var flipped = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            return panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, flipped)) != null;
        }

        /// <summary>
        /// Space first finishes the dice presentation, so an open battle can't end the turn by accident.
        /// </summary>
        public void ConfirmOrEndTurn()
        {
            if (_diceRoll.IsVisible)
            {
                _diceRoll.Dismiss();
                return;
            }

            _interaction.EndTurn();
        }

        private void BindElements(VisualElement root)
        {
            _root = root;
            _root.pickingMode = PickingMode.Ignore;
            _playerFlag = root.Q<VisualElement>("player-flag");
            _playerLabel = root.Q<Label>("player-label");
            _goldLabel = root.Q<Label>("gold-label");
            _vpLabel = root.Q<Label>("vp-label");
            _turnLabel = root.Q<Label>("turn-label");

            _apLabel = root.Q<Label>("ap-label");
            if (_apLabel == null)
            {
                _apLabel = new Label { name = "ap-label" };
                _apLabel.style.marginLeft = 12;
                _apLabel.style.marginRight = 12;
                _apLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                _goldLabel.parent?.Insert(_goldLabel.parent.IndexOf(_goldLabel), _apLabel);
            }

            _provincePanel = root.Q<VisualElement>("province-panel");
            _provinceName = root.Q<Label>("province-name");
            _provinceOwner = root.Q<Label>("province-owner");
            _provinceUnits = root.Q<Label>("province-units");
            _provinceFort = root.Q<Label>("province-fort");
            _buyButton = root.Q<Button>("buy-button");
            _moveButton = root.Q<Button>("move-button");
            _splitRow = root.Q<VisualElement>("split-row");
            _moveCountLabel = root.Q<Label>("move-count-label");
            _moveFewerButton = root.Q<Button>("move-fewer-button");
            _moveMoreButton = root.Q<Button>("move-more-button");
            _endTurnButton = root.Q<Button>("end-turn-button");
            _statusLabel = root.Q<Label>("status-label");
            _banner = root.Q<Label>("ruleset-banner");
            _victoryOverlay = root.Q<VisualElement>("victory-overlay");
            _victoryLabel = root.Q<Label>("victory-label");
            _diceRoll = new DiceRollView(root);

            _filterTypeButton = root.Q<Button>("filter-type-button");
            if (_filterTypeButton == null)
            {
                _filterTypeButton = new Button { name = "filter-type-button", focusable = false };
                _filterTypeButton.AddToClassList("action-button");
                _filterTypeButton.AddToClassList("action-button--compact");
                _splitRow.parent.Insert(_splitRow.parent.IndexOf(_splitRow), _filterTypeButton);
            }

            _dynamicActionsContainer = root.Q<VisualElement>("dynamic-actions-container");
            if (_dynamicActionsContainer == null)
            {
                _dynamicActionsContainer = new VisualElement { name = "dynamic-actions-container" };
                _dynamicActionsContainer.style.marginTop = 6;
                _provincePanel.Add(_dynamicActionsContainer);
            }

            // Static buy-button is replaced by faction-aware buttons in _dynamicActionsContainer
            _buyButton.style.display = DisplayStyle.None;

            _filterTypeButton.clicked += _interaction.CycleMoveUnitType;
            _moveButton.clicked += _interaction.BeginMove;
            _moveFewerButton.clicked += _interaction.DecreaseUnitsToMove;
            _moveMoreButton.clicked += _interaction.IncreaseUnitsToMove;
            _endTurnButton.clicked += _interaction.EndTurn;

            _banner.style.display = DisplayStyle.None;
            _victoryOverlay.style.display = DisplayStyle.None;
        }

        private void Update()
        {
            if (_session == null) return;

            _diceRoll.Tick(Time.deltaTime);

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
            _apLabel.text = HudText.ActionPoints(player.ActionPoints, PlayerProfile.BaseActionPoints);
            _goldLabel.text = HudText.Gold(player.Gold);
            _vpLabel.text = HudText.VictoryPoints(player.VictoryPoints, _session.Config);
            _turnLabel.text = HudText.Turn(_session.TurnNumber);
            _endTurnButton.SetEnabled(_session.IsSetupComplete && !_session.IsGameOver);

            RefreshProvincePanel();
            RefreshStatus();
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
            _provinceName.text = province.Name;
            _provinceOwner.text = HudText.Owner(_session.GetPlayer(province.OwnerId));
            _provinceName.text = HudText.ProvinceTitle(province);

            string summary = HudText.Units(HudText.VisibleUnitCount(province, viewerId),
                _session.CountMovableUnits(selected));
            string breakdown = HudText.GarrisonBreakdown(province, _session.GetPlayer, viewerId);
            string markers = HudText.ProvinceMarkers(province, _session.GetPlayer, viewerId);

            _provinceUnits.text = breakdown.Length > 0 ? $"{summary}\n{breakdown}" : summary;
            _provinceFort.text = markers.Length > 0
                ? $"{HudText.Fort(province.HasFort)} | {markers}"
                : HudText.Fort(province.HasFort);

            int totalMovable = _session.CountMovableUnits(selected);
            int filteredMovable = _interaction.MovableUnitCount;
            int unitsToMove = _interaction.UnitsToMove;

            _moveButton.SetEnabled(_session.ValidateMoveOrigin(selected) == ActionResult.Ok && filteredMovable > 0);
            _moveButton.text = HudText.MoveButton(unitsToMove);
            _splitRow.style.display = totalMovable > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _filterTypeButton.text = HudText.UnitFilter(_interaction.MoveUnitTypeFilter);
            _moveCountLabel.text = HudText.UnitsToMove(unitsToMove, filteredMovable);
            _moveFewerButton.SetEnabled(unitsToMove > 1);
            _moveMoreButton.SetEnabled(unitsToMove < filteredMovable);

            RebuildDynamicActions(selected, province);
        }

        private void RebuildDynamicActions(int selectedProvinceId, ProvinceState province)
        {
            _dynamicActionsContainer.Clear();

            var player = _session.CurrentPlayer;
            var config = _session.Config;
            bool hasAp = !_session.IsGameOver && player.ActionPoints > 0;
            bool isOwnProvince = province.OwnerId == player.PlayerId;
            bool hasOwnMilitary =
                _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.RegularMilitary).Count > 0;

            // 1. Dedicated Battle Triggers (for each co-existing enemy force with military units)
            if (hasOwnMilitary)
            {
                var enemyIds = _session.GetCoexistingEnemyIds(selectedProvinceId);
                for (int i = 0; i < enemyIds.Count; i++)
                {
                    int enemyId = enemyIds[i];
                    var enemy = _session.GetPlayer(enemyId);
                    if (enemy == null) continue;

                    AddActionButton(
                        HudText.AttackButton(enemy),
                        hasAp,
                        () => _interaction.Attack(enemyId));
                }
            }

            // 1b. Embargo & Caravan Raiding against co-existing Guild Traders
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
                    if (!isEmbargoed)
                    {
                        AddActionButton(
                            HudText.EmbargoButton(guildPlayer),
                            hasAp,
                            () => _interaction.DeclareEmbargo(guildId));
                    }

                    if (hasOwnMilitary)
                    {
                        bool traderEscorted =
                            _session.GetUnitsForPlayer(selectedProvinceId, guildId, UnitType.RegularMilitary).Count > 0;
                        AddActionButton(
                            HudText.RaidCaravanButton(guildPlayer),
                            hasAp && isEmbargoed && !traderEscorted,
                            () => _interaction.RaidCaravan(guildId));
                    }

                    break;
                }
            }

            // 2. Faction-Specific & Counter-Action Buttons
            switch (player.Faction)
            {
                case FactionType.Militants:
                    AddActionButton(
                        HudText.BuildFortButton(config),
                        hasAp && isOwnProvince && !province.HasFort && player.Gold >= config.FortCost,
                        _interaction.BuildFort);

                    AddActionButton(
                        HudText.BuyButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.UnitCost,
                        _interaction.BuyUnit);

                    if (hasOwnMilitary && province.RebellionCell != null && province.RebellionCell.IsOpenRebellion)
                    {
                        AddActionButton(HudText.MartialLawButton(), hasAp, _interaction.MartialLaw);
                    }

                    bool hasEnemyMissionary = false;
                    for (int i = 0; i < province.Units.Count; i++)
                    {
                        var u = province.Units[i];
                        if (u.OwnerPlayerId != player.PlayerId && u.Type == UnitType.Missionary)
                        {
                            hasEnemyMissionary = true;
                            break;
                        }
                    }

                    if (hasOwnMilitary && (province.PresenceToken != null || hasEnemyMissionary))
                    {
                        AddActionButton(HudText.InquisitionButton(), hasAp, _interaction.Inquisition);
                    }

                    AddCleanseButtonIfApplicable(province, player.PlayerId, hasAp && hasOwnMilitary);
                    break;

                case FactionType.Zealots:
                    int missionaryCount =
                        _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.Missionary).Count;
                    bool hasMissionary = missionaryCount > 0;
                    bool hasEnemyMilitary = _session.GetCoexistingEnemyIds(selectedProvinceId).Count > 0;
                    int selectedMissionaries = _interaction.MissionariesToConvert;

                    AddActionButton(
                        HudText.BuyMissionaryButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.MissionaryCost,
                        _interaction.BuyMissionary);

                    AddActionButton(
                        HudText.BuildChurchButton(config),
                        hasAp && isOwnProvince && !province.HasChurch && player.Gold >= config.ChurchCost,
                        _interaction.BuildChurch);

                    AddActionButton(
                        HudText.ConsecrateButton(),
                        hasAp && hasMissionary && province.PresenceToken == null,
                        _interaction.Consecrate);

                    if (missionaryCount > 1)
                    {
                        var row = new VisualElement();
                        row.style.flexDirection = FlexDirection.Row;
                        row.style.marginTop = 3;

                        var convertBtn = new Button(() => _interaction.DivineConversion(selectedMissionaries))
                        {
                            text = HudText.DivineConversionButton(selectedMissionaries, missionaryCount),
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
                        plusBtn.SetEnabled(hasAp && selectedMissionaries < missionaryCount);

                        row.Add(convertBtn);
                        row.Add(minusBtn);
                        row.Add(plusBtn);
                        _dynamicActionsContainer.Add(row);
                    }
                    else
                    {
                        AddActionButton(
                            HudText.DivineConversionButton(1, missionaryCount),
                            hasAp && hasMissionary && hasEnemyMilitary,
                            () => _interaction.DivineConversion(1));
                    }

                    AddCleanseButtonIfApplicable(province, player.PlayerId, hasAp && hasOwnMilitary);
                    break;

                case FactionType.Guerrillas:
                    int cellCost = _session.GetRebellionCellCost(selectedProvinceId);
                    AddActionButton(
                        HudText.PlaceCellButton(cellCost),
                        hasAp && province.RebellionCell == null && player.Gold >= cellCost,
                        _interaction.PlaceRebellionCell);

                    if (province.RebellionCell != null && province.RebellionCell.OwnerId == player.PlayerId)
                    {
                        AddActionButton(
                            HudText.BuyButton(config),
                            hasAp && player.Gold >= config.UnitCost,
                            _interaction.BuyUnit);

                        if (!province.RebellionCell.IsOpenRebellion)
                        {
                            AddActionButton(HudText.InciteRebellionButton(), hasAp, _interaction.InciteRebellion);
                        }
                    }

                    break;

                case FactionType.Guilds:
                    var traders = _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.Trader);
                    bool hasTrader = traders.Count > 0;
                    bool hasAssignedCaravan = _session.HasAssignedCaravan(selectedProvinceId, player.PlayerId);
                    bool hasReadyUnassignedTrader = false;
                    for (int i = 0; i < traders.Count; i++)
                    {
                        if (!traders[i].HasActed && !hasAssignedCaravan) hasReadyUnassignedTrader = true;
                    }

                    bool hasReadyAssignedTrader = false;
                    for (int i = 0; i < traders.Count; i++)
                    {
                        if (!traders[i].HasActed && hasAssignedCaravan) hasReadyAssignedTrader = true;
                    }

                    AddActionButton(
                        HudText.BuyTraderButton(config),
                        hasAp && (isOwnProvince || province.TradingPostOwnerId == player.PlayerId)
                              && player.Gold >= config.TraderCost
                              && _session.CountPlayerUnitsOfType(player.PlayerId, UnitType.Trader) <
                              _session.CountOwnedTradingPosts(player.PlayerId),
                        _interaction.BuyTrader);

                    int postCost = _session.GetTradingPostBuildCost(player.PlayerId);
                    AddActionButton(
                        HudText.BuildTradingPostButton(postCost),
                        hasAp && !province.HasTradingPost && player.Gold >= postCost,
                        _interaction.BuildTradingPost);

                    if (hasAssignedCaravan)
                    {
                        AddActionButton(
                            HudText.AdvanceCaravanButton(),
                            hasAp && hasReadyAssignedTrader,
                            _interaction.AdvanceCaravan);
                    }
                    else if (_interaction.IsTargetingCaravan)
                    {
                        AddActionButton(
                            HudText.ConfirmCaravanButton(_interaction.CaravanPath.Count),
                            hasAp && _interaction.CaravanPath.Count >= 2,
                            _interaction.ExecuteCaravan);
                    }
                    else
                    {
                        AddActionButton(
                            HudText.CaravanNetworkButton(),
                            hasAp && hasReadyUnassignedTrader && province.HasTradingPost,
                            _interaction.BeginCaravan);
                    }

                    if (isOwnProvince)
                    {
                        AddActionButton(
                            HudText.BuyGuildUnitButton(config),
                            hasAp && player.Gold >= config.GuildUnitCost,
                            _interaction.BuyUnit);
                    }

                    if (province.OwnerId != ProvinceState.NeutralOwner && province.OwnerId != player.PlayerId)
                    {
                        int buyoutCost = _session.GetHostileBuyoutCost(selectedProvinceId);
                        bool embargoed = _session.IsEmbargoedBy(province.OwnerId, player.PlayerId);
                        AddActionButton(
                            HudText.HostileBuyoutButton(buyoutCost),
                            hasAp && hasTrader && !province.HasFort && !embargoed && player.Gold >= buyoutCost,
                            _interaction.HostileBuyout);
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
                                HudText.LevyEscortButton(sourcePlayer, config),
                                hasAp && !sourceEmbargoed && player.Gold >= config.DefaultLevyPrice,
                                () => _interaction.LevyEscort(sourceId));
                        }
                    }

                    break;
            }

            // 3. Ruleset Shifts & Ascension (from CrisisDirector eligibility)
            AddShiftButtonsIfEligible(hasAp);
        }

        private void AddCleanseButtonIfApplicable(ProvinceState province, int playerId, bool canExecute)
        {
            bool hasEnemyChurch = province.HasChurch && province.ChurchOwnerId != playerId && !province.HasFort;
            bool hasEnemyToken = province.PresenceToken != null && province.PresenceToken.OwnerId != playerId;
            if (canExecute && (hasEnemyChurch || hasEnemyToken))
            {
                AddActionButton(HudText.CleanseButton(), true, _interaction.CleanseProvince);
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
                    AddActionButton(
                        HudText.ShiftButton(target, isAscension: true),
                        hasAp,
                        () => _interaction.Ascend(target));
                }

                return;
            }

            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                if (_session.CanVoluntaryShift(target))
                {
                    AddActionButton(
                        HudText.ShiftButton(target, isAscension: false),
                        hasAp,
                        () => _interaction.VoluntaryShift(target));
                }
            }

            if (_session.CanCapitulate())
            {
                AddActionButton(
                    HudText.CapitulateButton(),
                    !_session.IsGameOver,
                    _interaction.Capitulate);
            }
        }

        private void AddActionButton(string label, bool enabled, Action onClick)
        {
            var button = new Button(onClick) { text = label, focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            button.SetEnabled(enabled);
            _dynamicActionsContainer.Add(button);
        }

        private void RefreshStatus()
        {
            string failure = HudText.Command(_interaction.LastResult);
            if (failure.Length > 0)
            {
                _statusLabel.text = failure;
                return;
            }

            if (!_session.IsSetupComplete)
            {
                _statusLabel.text = HudText.SetupHint(_session.SetupPhase);
                return;
            }

            _statusLabel.text = HudText.Hint(
                _interaction.SelectedProvinceId != HudInteraction.NoSelection,
                _interaction.IsTargetingMove,
                _interaction.IsSelectingGuildCapital);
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
            _victoryOverlay.style.display = DisplayStyle.Flex;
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