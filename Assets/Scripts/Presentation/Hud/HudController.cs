using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core.AI;
using Core.Combat;
using Core.Crisis;
using Core.Board;
using Core.Simulation;
using Presentation.Config;
using Presentation.Map;
using UnityEngine;
using UnityEngine.SceneManagement;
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
        private HashSet<int> _aiPlayerIds = new();
        private AiTurnController _aiController;
        private float _aiStepTimer;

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

        // "Build Fort (5G)", "Hire Rome Unit (3G, 2t)", "Build Post (Free)": name, then the price in brackets.
        private static readonly Regex PriceSuffix =
            new(@"^(?<name>.*?)\s*\((?<price>(?<gold>\d+)G(?:,\s*(?<extra>[^)]*))?|Free)\)$");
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
        private Button _diplomacyButton;
        private VisualElement _diplomacyOverlay;
        private Label _diplomacySubtitle;
        private VisualElement _diplomacyActionsContainer;
        private VisualElement _diplomacyNationList;
        private Button _diplomacyCloseButton;
        private Button _endTurnButton;
        private Label _statusLabel;
        private Label _banner;
        private VisualElement _victoryOverlay;
        private Label _victoryLabel;
        private Button _victoryMenuButton;
        private VisualElement _tutorialOverlay;
        private Label _tutorialHeader;
        private Label _tutorialStepTitle;
        private Label _tutorialStepBody;
        private Label _tutorialProgress;
        private Button _tutorialPrevButton;
        private Button _tutorialSkipButton;
        private Button _tutorialNextButton;
        private readonly HashSet<int> _shownTutorialPlayerIds = new();
        private IReadOnlyList<TutorialStep> _activeTutorialSteps;
        private int _tutorialStepIndex;
        private float _bannerLeft;

        public bool IsCurrentPlayerAi =>
            _session != null && _aiPlayerIds.Contains(_session.CurrentPlayer.PlayerId);

        public void Initialize(
            GameSession session,
            HudInteraction interaction,
            ICrisisDirector crisisDirector,
            IEnumerable<int> aiPlayerIds = null)
        {
            _session = session;
            _interaction = interaction;
            _crisisDirector = crisisDirector;
            _aiPlayerIds = aiPlayerIds != null ? new HashSet<int>(aiPlayerIds) : new HashSet<int>();
            _aiController = new AiTurnController();
            _aiStepTimer = 0.2f;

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
            if (_tutorialOverlay != null && _tutorialOverlay.style.display == DisplayStyle.Flex)
            {
                AdvanceTutorialStep();
                return;
            }

            if (_diceRoll.IsVisible)
            {
                _diceRoll.Dismiss();
                return;
            }

            if (IsCurrentPlayerAi) return;
            _interaction.EndTurn();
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

            _diplomacyButton = root.Q<Button>("diplomacy-button");
            _diplomacyOverlay = root.Q<VisualElement>("diplomacy-overlay");
            _diplomacySubtitle = root.Q<Label>("diplomacy-subtitle");
            _diplomacyActionsContainer = root.Q<VisualElement>("diplomacy-actions-container");
            _diplomacyNationList = root.Q<VisualElement>("diplomacy-nation-list") ?? _diplomacyActionsContainer;
            _diplomacyCloseButton = root.Q<Button>("diplomacy-close-button");

            _endTurnButton = root.Q<Button>("end-turn-button");
            _statusLabel = root.Q<Label>("status-label");
            _banner = root.Q<Label>("ruleset-banner");
            _victoryOverlay = root.Q<VisualElement>("victory-overlay");
            _victoryLabel = root.Q<Label>("victory-label");
            _victoryMenuButton = root.Q<Button>("victory-menu-button");
            _tutorialOverlay = root.Q<VisualElement>("tutorial-overlay");
            _tutorialHeader = root.Q<Label>("tutorial-header");
            _tutorialStepTitle = root.Q<Label>("tutorial-step-title");
            _tutorialStepBody = root.Q<Label>("tutorial-step-body");
            _tutorialProgress = root.Q<Label>("tutorial-progress");
            _tutorialPrevButton = root.Q<Button>("tutorial-prev-button");
            _tutorialSkipButton = root.Q<Button>("tutorial-skip-button");
            _tutorialNextButton = root.Q<Button>("tutorial-next-button");
            _diceRoll = new DiceRollView(root);

            _factionShiftButton.clicked += _interaction.ToggleShiftDialog;
            _shiftCloseButton.clicked += _interaction.CloseShiftDialog;
            _diplomacyButton.clicked += _interaction.ToggleDiplomacyDialog;
            _diplomacyCloseButton.clicked += _interaction.CloseDiplomacyDialog;
            _unitCloseButton.clicked += _interaction.ClearUnitSelection;
            _moveButton.clicked += _interaction.BeginMove;
            _moveFewerButton.clicked += _interaction.DecreaseUnitsToMove;
            _moveMoreButton.clicked += _interaction.IncreaseUnitsToMove;
            _endTurnButton.clicked += _interaction.EndTurn;
            if (_victoryMenuButton != null) _victoryMenuButton.clicked += ReturnToMainMenu;
            if (_tutorialPrevButton != null) _tutorialPrevButton.clicked += PreviousTutorialStep;
            if (_tutorialSkipButton != null) _tutorialSkipButton.clicked += CloseTutorial;
            if (_tutorialNextButton != null) _tutorialNextButton.clicked += AdvanceTutorialStep;

            _banner.style.display = DisplayStyle.None;
            _victoryOverlay.style.display = DisplayStyle.None;
            if (_tutorialOverlay != null) _tutorialOverlay.style.display = DisplayStyle.None;
            _shiftOverlay.style.display = DisplayStyle.None;
            _diplomacyOverlay.style.display = DisplayStyle.None;
            _unitPanel.style.display = DisplayStyle.None;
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

            if (!_session.IsGameOver && IsCurrentPlayerAi && !_diceRoll.IsVisible)
            {
                _aiStepTimer -= Time.deltaTime;
                if (_aiStepTimer <= 0f)
                {
                    _aiStepTimer = _session.IsSetupComplete ? 0.25f : 0.15f;
                    _aiController.ExecuteNextStep(_session);
                }
            }
        }

        private void Refresh()
        {
            _interaction.SyncPendingTargeting();

            var player = _session.CurrentPlayer;
            bool isAi = IsCurrentPlayerAi;
            _playerLabel.text = isAi ? $"{HudText.Player(player)} [AI]" : HudText.Player(player);
            _playerFlag.style.unityBackgroundImageTintColor = PlayerPalette.ForPlayerId(player.PlayerId);
            _apLabel.text = HudText.ActionPoints(player.ActionPoints, _session.Config.BaseActionPoints);
            _goldLabel.text = HudText.Gold(player.Gold);
            _vpLabel.text = HudText.VictoryPoints(player.VictoryPoints, _session.Config);
            _turnLabel.text = HudText.Turn(_session.TurnNumber);
            _endTurnButton.SetEnabled(_session.IsSetupComplete && !_session.IsGameOver && !isAi);

            RefreshShiftButton();
            RefreshDiplomacyButton();
            RefreshProvincePanel();
            RefreshUnitPanel();
            RefreshShiftDialog();
            RefreshDiplomacyDialog();
            RefreshStatus();
            MaybeShowTutorialForCurrentPlayer();

            if (_session.IsGameOver && _victoryOverlay.style.display != DisplayStyle.Flex)
            {
                PlayerProfile winner = null;
                for (int i = 0; i < _session.Players.Count; i++)
                {
                    var p = _session.Players[i];
                    if (winner == null || p.VictoryPoints > winner.VictoryPoints) winner = p;
                }

                if (winner != null) ShowVictory(winner);
            }
        }

        private void RefreshDiplomacyButton()
        {
            bool visible = _session.IsSetupComplete;
            _diplomacyButton.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            bool isGuerrilla = _session.CurrentPlayer.Faction == FactionType.Guerrillas;
            int incomingOffers = _session.GetIncomingOpenBordersOfferProposerIds(_session.CurrentPlayer.PlayerId).Count;
            _diplomacyButton.text = incomingOffers > 0 ? $"Diplomacy ({incomingOffers})" : "Diplomacy";
            _diplomacyButton.EnableInClassList("action-button--primary", !_session.IsGameOver && !isGuerrilla && incomingOffers > 0);
            _diplomacyButton.SetEnabled(!_session.IsGameOver && !isGuerrilla && !IsCurrentPlayerAi);
        }

        private void RefreshShiftButton()
        {
            bool visible = _session.IsSetupComplete;
            _factionShiftButton.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            bool anyShiftAvailable = HasAnyShiftOption();
            _factionShiftButton.SetEnabled(!_session.IsGameOver && anyShiftAvailable && !IsCurrentPlayerAi);
            _factionShiftButton.EnableInClassList("action-button--primary", !_session.IsGameOver && anyShiftAvailable);
        }

        private bool HasAnyShiftOption()
        {
            if (_session.CanAscend()) return true;

            FactionType[] targets = { FactionType.Militants, FactionType.Zealots, FactionType.Guilds };
            for (int i = 0; i < targets.Length; i++)
            {
                if (_session.CanVoluntaryShift(targets[i])) return true;
            }

            return false;
        }

        private void RefreshProvincePanel()
        {
            if (IsCurrentPlayerAi && !_session.IsGameOver)
            {
                var p = _session.CurrentPlayer;
                _statusLabel.text = $"AI Turn — {HudText.NationName(p)}";
                return;
            }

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
                    string ownerName = owner != null ? HudText.NationName(owner) : $"P{ownerId}";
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
            var recruit = new VisualElement();
            var build = new VisualElement();
            var actions = new VisualElement();
            var trade = new VisualElement();
            var remove = new VisualElement();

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
                    bool canEmbargoNow = hasAp
                                         && player.Faction != FactionType.Guerrillas
                                         && _session.TurnNumber > _session.Config.DiplomacyDurationTurns
                                         && !_session.HasOpenBorders(player.PlayerId, guildId);
                    AddActionButton(
                        trade,
                        HudText.EmbargoButton(guildPlayer),
                        canEmbargoNow,
                        () => _interaction.DeclareEmbargo(guildId));
                }
            }

            switch (player.Faction)
            {
                case FactionType.Militants:
                    AddPricedButton(
                        build,
                        HudText.BuildFortButton(config),
                        hasAp && isOwnProvince && !province.HasFort && player.Gold >= config.FortCost,
                        _interaction.BuildFort);

                    AddPricedButton(
                        recruit,
                        HudText.BuyButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.UnitCost,
                        _interaction.BuyUnit);
                    break;

                case FactionType.Zealots:
                    bool hasOwnPresence = province.HasPresenceOwnedBy(player.PlayerId);
                    AddPricedButton(
                        recruit,
                        HudText.BuyZealotUnitButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.ZealotUnitCost,
                        _interaction.BuyUnit);

                    AddPricedButton(
                        recruit,
                        HudText.BuyMissionaryButton(config),
                        hasAp && isOwnProvince && player.Gold >= config.MissionaryCost,
                        _interaction.BuyMissionary);

                    AddPricedButton(
                        build,
                        HudText.BuildChurchButton(config),
                        hasAp
                        && province.OwnerId != ProvinceState.NeutralOwner
                        && (province.OwnerId == player.PlayerId || hasOwnPresence)
                        && !province.HasChurchOwnedBy(player.PlayerId)
                        && player.Gold >= config.ChurchCost,
                        _interaction.BuildChurch);
                    break;

                case FactionType.Guerrillas:
                    int cellCost = _session.GetRebellionCellCost(selectedProvinceId);
                    int martialCooldown = _session.GetMartialLawCooldownRemaining(selectedProvinceId);
                    bool isNeutralProvince = province.OwnerId == ProvinceState.NeutralOwner;
                    var ownCell = province.GetRebellionCell(player.PlayerId);
                    AddPricedButton(
                        build,
                        HudText.PlaceCellButton(cellCost, martialCooldown),
                        hasAp && _session.CanPlaceRebellionCell(selectedProvinceId, player.PlayerId) &&
                        player.Gold >= cellCost,
                        _interaction.PlaceRebellionCell);

                    if (ownCell != null)
                    {
                        AddPricedButton(
                            recruit,
                            HudText.BuyButton(config),
                            hasAp && player.Gold >= config.UnitCost,
                            _interaction.BuyUnit);

                        if (!ownCell.IsOpenRebellion)
                        {
                            AddActionButton(
                                actions,
                                HudText.InciteRebellionButton(),
                                hasAp && !isNeutralProvince,
                                _interaction.InciteRebellion);
                        }
                    }

                    break;

                case FactionType.Guilds:
                    bool hasTrader =
                        _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.Trader).Count > 0;

                    AddPricedButton(
                        recruit,
                        HudText.BuyTraderButton(config),
                        hasAp && (isOwnProvince || province.TradingPostOwnerId == player.PlayerId)
                              && player.Gold >= config.TraderCost
                              && _session.CountPlayerUnitsOfType(player.PlayerId, UnitType.Trader) <
                              _session.CountOwnedTradingPosts(player.PlayerId),
                        _interaction.BuyTrader);

                    int postCost = _session.GetTradingPostBuildCost(player.PlayerId);
                    bool hasAdjacentPost = _session.HasAdjacentTradingPost(selectedProvinceId, player.PlayerId);
                    AddPricedButton(
                        build,
                        HudText.BuildTradingPostButton(postCost),
                        hasAp
                        && province.OwnerId != ProvinceState.NeutralOwner
                        && !province.HasTradingPost
                        && !hasAdjacentPost
                        && player.Gold >= postCost,
                        _interaction.BuildTradingPost);

                    if (isOwnProvince)
                    {
                        AddPricedButton(
                            recruit,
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
                            bool bordersAllowLevy = province.OwnerId == ProvinceState.NeutralOwner
                                                    || province.OwnerId == player.PlayerId
                                                    || _session.HasOpenBorders(player.PlayerId, province.OwnerId);
                            AddPricedButton(
                                recruit,
                                HudText.LevyEscortButton(sourcePlayer, config),
                                hasAp && !sourceEmbargoed && bordersAllowLevy && player.Gold >= config.DefaultLevyPrice,
                                () => _interaction.LevyEscort(sourceId));
                        }
                    }

                    break;
            }

            bool hasMilitary =
                _session.GetUnitsForPlayer(selectedProvinceId, player.PlayerId, UnitType.RegularMilitary).Count > 0;
            AddInquisitionButtonsIfApplicable(remove, selectedProvinceId, hasAp && hasMilitary);
            AddCleanseButtonsIfApplicable(remove, selectedProvinceId, hasAp && hasMilitary);

            AddPanelSection("Recruit", recruit);
            AddPanelSection("Build", build);
            AddPanelSection("Actions", actions);
            AddPanelSection("Trade", trade);
            AddPanelSection("Remove", remove);
        }

        private void AddPanelSection(string title, VisualElement buttons)
        {
            if (buttons.childCount == 0) return;

            var label = new Label(title.ToUpperInvariant());
            label.AddToClassList("panel-section");
            _provinceActionsContainer.Add(label);
            _provinceActionsContainer.Add(buttons);
        }

        /// <summary>
        /// Shows "Name (3G)" style labels as the action name on the left and its price on the right; a price the
        /// treasury cannot cover is shown in red.
        /// </summary>
        private void AddPricedButton(VisualElement container, string label, bool enabled, Action onClick)
        {
            var match = PriceSuffix.Match(label);
            if (!match.Success)
            {
                AddActionButton(container, label, enabled, onClick);
                return;
            }

            var button = new Button(onClick) { focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            button.AddToClassList("action-button--priced");

            var name = new Label(match.Groups["name"].Value);
            name.AddToClassList("action-name");
            button.Add(name);

            var price = new VisualElement();
            price.AddToClassList("action-price");
            var gold = match.Groups["gold"];
            if (gold.Success)
            {
                var coin = new VisualElement();
                coin.AddToClassList("icon");
                coin.AddToClassList("action-price__coin");
                price.Add(coin);

                var extra = match.Groups["extra"];
                var amount = new Label(extra.Success ? $"{gold.Value} · {extra.Value}" : gold.Value);
                amount.AddToClassList("action-price__amount");
                price.Add(amount);
                price.EnableInClassList("action-price--short", _session.CurrentPlayer.Gold < int.Parse(gold.Value));
            }
            else
            {
                var free = new Label(match.Groups["price"].Value);
                free.AddToClassList("action-price__amount");
                price.Add(free);
            }

            button.Add(price);
            button.SetEnabled(enabled);
            container.Add(button);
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

                        bool canAttack = hasAp && (player.Faction == FactionType.Guerrillas
                                                   || enemy.Faction == FactionType.Guerrillas
                                                   || _session.AreAtWar(player.PlayerId, enemyId));
                        AddActionButton(
                            _unitActionsContainer,
                            HudText.AttackButton(enemy),
                            canAttack,
                            () => _interaction.Attack(enemyId));
                    }

                    var missionaryEnemyIds = _session.GetCoexistingMissionaryEnemyIds(selectedProvinceId);
                    for (int i = 0; i < missionaryEnemyIds.Count; i++)
                    {
                        int enemyId = missionaryEnemyIds[i];
                        var enemy = _session.GetPlayer(enemyId);
                        if (enemy == null) continue;

                        bool canAttackMissionary = hasAp && (player.Faction == FactionType.Guerrillas
                                                             || enemy.Faction == FactionType.Guerrillas
                                                             || !_session.HasOpenBorders(player.PlayerId, enemyId));
                        AddActionButton(
                            _unitActionsContainer,
                            HudText.AttackMissionariesButton(enemy),
                            canAttackMissionary,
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

                            bool canRaidRelation = player.Faction == FactionType.Guerrillas
                                                   || _session.AreAtWar(player.PlayerId, guildId);
                            bool traderEscorted =
                                _session.GetUnitsForPlayer(selectedProvinceId, guildId, UnitType.RegularMilitary).Count > 0;
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.RaidCaravanButton(guildPlayer),
                                hasAp && canRaidRelation && !traderEscorted,
                                () => _interaction.RaidCaravan(guildId));
                            break;
                        }
                    }

                    if (player.Faction != FactionType.Guerrillas)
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
                            hasAp && province.OwnerId != ProvinceState.NeutralOwner && province.PresenceToken == null,
                            _interaction.Consecrate);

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
                                () => _interaction.DivineConversion(1));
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
                                _interaction.AdvanceCaravan);
                        }
                        else if (_interaction.IsTargetingCaravan)
                        {
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.ConfirmCaravanButton(_interaction.CaravanPath.Count),
                                hasAp && _interaction.CaravanPath.Count >= 2,
                                _interaction.ExecuteCaravan);
                        }
                        else
                        {
                            bool canStartCaravan = province.HasTradingPost
                                                   || _session.HasCaravanNeedingReassignment(selectedProvinceId, player.PlayerId);
                            AddActionButton(
                                _unitActionsContainer,
                                HudText.CaravanNetworkButton(),
                                hasAp && hasReadyUnassignedTrader && canStartCaravan,
                                _interaction.BeginCaravan);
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
                                _interaction.HostileBuyout);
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
                return;
            }

            _shiftOverlay.style.display = DisplayStyle.Flex;
            _shiftSubtitle.text = HudText.ShiftDialogSubtitle(_session.CurrentPlayer);
            _shiftActionsContainer.Clear();

            bool hasAp = !_session.IsGameOver && _session.CurrentPlayer.ActionPoints > 0;
            AddShiftButtonsIfEligible(hasAp);

            if (_shiftActionsContainer.childCount == 0)
            {
                var emptyLabel = new Label("No faction shifts are currently available.");
                emptyLabel.AddToClassList("card-text");
                _shiftActionsContainer.Add(emptyLabel);
            }
        }

        private void RefreshDiplomacyDialog()
        {
            if (!_session.IsSetupComplete || !_interaction.IsDiplomacyDialogOpen)
            {
                _diplomacyOverlay.style.display = DisplayStyle.None;
                return;
            }

            _diplomacyOverlay.style.display = DisplayStyle.Flex;
            var actor = _session.CurrentPlayer;
            _diplomacySubtitle.text = $"Diplomacy — {HudText.NationName(actor)} | Turn {_session.TurnNumber}";
            _diplomacyActionsContainer.Clear();
            if (_diplomacyNationList != _diplomacyActionsContainer) _diplomacyNationList.Clear();

            if (actor.Faction == FactionType.Guerrillas)
            {
                AddDiplomacyHint("Guerrilla factions are unaffected by diplomacy.");
                return;
            }

            int selectedTargetId = _interaction.SelectedDiplomacyTargetId;
            if (selectedTargetId != HudInteraction.NoDiplomacyTarget)
            {
                var target = _session.GetPlayer(selectedTargetId);
                if (target == null || target.PlayerId == actor.PlayerId || target.Faction == FactionType.Guerrillas)
                {
                    _interaction.ClearDiplomacyTarget();
                    return;
                }
            }

            BuildDiplomacyPlayerList(actor, selectedTargetId);
            if (selectedTargetId == HudInteraction.NoDiplomacyTarget)
            {
                AddDiplomacyHint("Select a nation on the left to see your relations and options.");
                return;
            }

            BuildDiplomacyPlayerActions(actor, _session.GetPlayer(selectedTargetId));
        }

        private void AddDiplomacyHint(string text)
        {
            var hint = new Label(text);
            hint.AddToClassList("modal-hint");
            _diplomacyActionsContainer.Add(hint);
        }

        private void BuildDiplomacyPlayerList(PlayerProfile actor, int selectedTargetId)
        {
            int count = 0;
            for (int i = 0; i < _session.Players.Count; i++)
            {
                var other = _session.Players[i];
                if (other.PlayerId == actor.PlayerId || other.Faction == FactionType.Guerrillas) continue;

                count++;
                int targetId = other.PlayerId;
                var (statusText, statusClass) = GetDiplomaticStatusDisplay(actor.PlayerId, targetId);

                var row = new Button(() => _interaction.SelectDiplomacyTarget(targetId))
                {
                    focusable = false
                };
                row.AddToClassList("diplomacy-player-row");
                row.EnableInClassList("diplomacy-player-row--selected", targetId == selectedTargetId);
                row.style.borderLeftColor = PlayerPalette.ForPlayerId(targetId);

                var dot = new VisualElement();
                dot.AddToClassList("diplomacy-player-dot");
                dot.style.backgroundColor = PlayerPalette.ForPlayerId(targetId);

                var nameLabel = new Label(HudText.NationName(other));
                nameLabel.AddToClassList("diplomacy-player-name");

                var statusLabel = new Label(statusText);
                statusLabel.AddToClassList("diplomacy-player-status");
                statusLabel.AddToClassList(statusClass);

                row.Add(dot);
                row.Add(nameLabel);
                row.Add(statusLabel);
                _diplomacyNationList.Add(row);
            }

            if (count == 0)
            {
                var emptyLabel = new Label("No other landed factions available for diplomacy.");
                emptyLabel.AddToClassList("modal-hint");
                _diplomacyNationList.Add(emptyLabel);
            }
        }

        private void BuildDiplomacyPlayerActions(PlayerProfile actor, PlayerProfile target)
        {
            int targetId = target.PlayerId;
            var (statusText, statusClass) = GetDiplomaticStatusDisplay(actor.PlayerId, targetId);
            string targetName = HudText.NationName(target);
            _diplomacyActionsContainer.Add(BuildDiplomacyHeader(target, statusText, statusClass));

            var treaties = new VisualElement();
            var trade = new VisualElement();
            var warSection = new VisualElement();
            var surrender = new VisualElement();

            bool hasAp = !_session.IsGameOver && actor.ActionPoints > 0;
            int minTurns = _session.Config.DiplomacyDurationTurns;
            bool pastInitialCooldown = _session.TurnNumber > minTurns;

            var war = _session.GetWarRelation(actor.PlayerId, targetId);
            var ob = _session.GetOpenBordersAgreement(actor.PlayerId, targetId);
            var emb = _session.GetEmbargoAgreement(actor.PlayerId, targetId);
            bool hasEmbargoBetween = _session.HasEmbargoBetween(actor.PlayerId, targetId);

            if (war.IsAtWar)
            {
                bool canTruce = hasAp && (_session.TurnNumber - war.StartedTurn >= minTurns);
                AddActionButton(
                    treaties,
                    $"Make Truce with {targetName}",
                    canTruce,
                    () => _interaction.MakeTruce(targetId));

                if (_session.CanCapitulateTo(targetId))
                {
                    AddActionButton(
                        surrender,
                        $"Capitulate to {targetName}",
                        !_session.IsGameOver,
                        () => _interaction.Capitulate(targetId),
                        "action-button--danger");
                }
            }
            else
            {
                bool canWar = hasAp
                              && pastInitialCooldown
                              && !ob.IsActive
                              && (_session.TurnNumber - war.LastTruceTurn >= minTurns);
                AddActionButton(
                    warSection,
                    $"Declare War on {targetName}",
                    canWar,
                    () => _interaction.DeclareWar(targetId),
                    "action-button--danger");
            }

            if (ob.IsActive)
            {
                bool canRepealOb = hasAp && (_session.TurnNumber - ob.SignedTurn >= minTurns);
                AddActionButton(
                    treaties,
                    $"Repeal Open Borders ({targetName})",
                    canRepealOb,
                    () => _interaction.RepealOpenBorders(targetId));
            }
            else if (_session.HasPendingOpenBordersOffer(targetId, actor.PlayerId))
            {
                bool canRespond = !_session.IsGameOver
                                  && !war.IsAtWar
                                  && !hasEmbargoBetween
                                  && (_session.TurnNumber - ob.LastRepealedTurn >= minTurns);
                AddActionButton(
                    treaties,
                    $"Accept Open Borders ({targetName})",
                    canRespond,
                    () => _interaction.AcceptOpenBorders(targetId));
                AddActionButton(
                    treaties,
                    $"Reject Open Borders ({targetName})",
                    !_session.IsGameOver,
                    () => _interaction.RejectOpenBorders(targetId));
            }
            else if (_session.HasPendingOpenBordersOffer(actor.PlayerId, targetId))
            {
                AddActionButton(
                    treaties,
                    $"Open Borders Offered ({targetName})",
                    false,
                    () => { });
            }
            else
            {
                bool canSignOb = hasAp
                                 && _session.TurnNumber >= System.Math.Min(3, minTurns)
                                 && !war.IsAtWar
                                 && !hasEmbargoBetween
                                 && (_session.TurnNumber - ob.LastRepealedTurn >= minTurns);
                AddActionButton(
                    treaties,
                    $"Offer Open Borders ({targetName})",
                    canSignOb,
                    () => _interaction.SignOpenBorders(targetId));
            }

            if (emb.IsActive)
            {
                bool canLiftEmbargo = hasAp && (_session.TurnNumber - emb.StartedTurn >= minTurns);
                AddActionButton(
                    trade,
                    $"Lift Embargo ({targetName})",
                    canLiftEmbargo,
                    () => _interaction.RepealEmbargo(targetId));
            }
            else
            {
                bool canEmbargo = hasAp
                                  && pastInitialCooldown
                                  && !ob.IsActive
                                  && (_session.TurnNumber - emb.LastRepealedTurn >= minTurns);
                AddActionButton(
                    trade,
                    $"Embargo {targetName}",
                    canEmbargo,
                    () => _interaction.DeclareEmbargo(targetId));
            }

            AddDiplomacySection("TREATIES", treaties);
            AddDiplomacySection("TRADE", trade);
            AddDiplomacySection("WAR", warSection);
            AddDiplomacySection("SURRENDER", surrender);
        }

        private VisualElement BuildDiplomacyHeader(PlayerProfile target, string statusText, string statusClass)
        {
            var color = PlayerPalette.ForPlayerId(target.PlayerId);
            var header = new VisualElement();
            header.AddToClassList("diplomacy-header");
            header.style.borderLeftColor = color;

            var emblem = new VisualElement();
            emblem.AddToClassList("diplomacy-header-emblem");
            emblem.style.backgroundColor = color;

            var text = new VisualElement();
            text.AddToClassList("diplomacy-header-text");
            var name = new Label(HudText.NationName(target));
            name.AddToClassList("diplomacy-header-name");
            var faction = new Label(HudText.Faction(target.Faction));
            faction.AddToClassList("diplomacy-header-faction");
            text.Add(name);
            text.Add(faction);

            var badge = new Label(statusText);
            badge.AddToClassList("diplomacy-status-badge");
            badge.AddToClassList(statusClass);

            header.Add(emblem);
            header.Add(text);
            header.Add(badge);
            return header;
        }

        private void AddDiplomacySection(string title, VisualElement buttons)
        {
            if (buttons.childCount == 0) return;

            var label = new Label(title);
            label.AddToClassList("modal-section");
            _diplomacyActionsContainer.Add(label);
            _diplomacyActionsContainer.Add(buttons);
        }

        private (string Text, string CssClass) GetDiplomaticStatusDisplay(int actorId, int targetId)
        {
            var war = _session.GetWarRelation(actorId, targetId);
            var ob = _session.GetOpenBordersAgreement(actorId, targetId);
            bool hasEmbargoBetween = _session.HasEmbargoBetween(actorId, targetId);

            if (war.IsAtWar)
            {
                return (hasEmbargoBetween ? "At War | Embargoed" : "At War", "diplomacy-status--war");
            }

            if (ob.IsActive)
            {
                return ("Open Borders", "diplomacy-status--open-borders");
            }

            if (_session.HasPendingOpenBordersOffer(targetId, actorId))
            {
                return ("Offer Received", "diplomacy-status--open-borders");
            }

            if (_session.HasPendingOpenBordersOffer(actorId, targetId))
            {
                return ("Offer Sent", "diplomacy-status--neutral");
            }

            if (hasEmbargoBetween)
            {
                return ("Embargoed", "diplomacy-status--embargo");
            }

            return ("Neutral", "diplomacy-status--neutral");
        }

        private void AddInquisitionButtonsIfApplicable(VisualElement container, int provinceId, bool canExecute)
        {
            var targets = _session.GetInquisitionTargetIds(provinceId);
            if (!canExecute || targets.Count == 0) return;

            if (targets.Count == 1)
            {
                int targetId = targets[0];
                AddActionButton(
                    container,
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
                    container,
                    HudText.InquisitionTargetButton(targetPlayer),
                    true,
                    () => _interaction.Inquisition(targetId));
            }
        }

        private void AddCleanseButtonsIfApplicable(VisualElement container, int provinceId, bool canExecute)
        {
            var targets = _session.GetCleanseTargetIds(provinceId);
            if (!canExecute || targets.Count == 0) return;

            if (targets.Count == 1)
            {
                int targetId = targets[0];
                AddActionButton(
                    container,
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
                    container,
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
                    AddActionButton(
                        _shiftActionsContainer,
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
                        _shiftActionsContainer,
                        HudText.ShiftButton(target, isAscension: false),
                        hasAp,
                        () => _interaction.VoluntaryShift(target));
                }
            }
        }

        private static void AddActionButton(VisualElement container, string label, bool enabled, Action onClick,
            string extraClass = null)
        {
            var button = new Button(onClick) { text = label, focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            if (extraClass != null) button.AddToClassList(extraClass);
            button.SetEnabled(enabled);
            container.Add(button);
        }

        private static string UnitIconClass(UnitType type) => type switch
        {
            UnitType.Missionary => "icon--missionary",
            UnitType.Trader => "icon--trader",
            _ => "icon--pawn"
        };

        private void RefreshStatus()
        {
            string failure = HudText.Command(_interaction.LastResult);
            if (failure.Length > 0)
            {
                _statusLabel.text = failure;
                return;
            }

            if (IsCurrentPlayerAi && !_session.IsGameOver)
            {
                var p = _session.CurrentPlayer;
                _statusLabel.text = $"AI Turn — {HudText.NationName(p)}";
                return;
            }

            if (!_session.IsSetupComplete)
            {
                _statusLabel.text = HudText.SetupHint(_session.SetupPhase, _session.CurrentPlayer);
                return;
            }

            _statusLabel.text = HudText.Hint(
                _interaction.SelectedProvinceId != HudInteraction.NoSelection,
                _interaction.IsTargetingMove,
                _interaction.IsSelectingGuildCapital,
                _session.PendingGuildTransitionPostsRemaining,
                _session.PendingGuildRecoveryMode,
                _session.PendingGuildDescentRemaining);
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

        private static void ReturnToMainMenu()
        {
            GameLaunchSettings.PendingPreset = null;
            SceneManager.LoadScene("MainMenu");
        }

        private void MaybeShowTutorialForCurrentPlayer()
        {
            if (_tutorialOverlay == null || _session == null || _session.IsGameOver) return;
            if (!GameLaunchSettings.ShowTutorial || IsCurrentPlayerAi) return;

            var player = _session.CurrentPlayer;
            if (_shownTutorialPlayerIds.Contains(player.PlayerId)) return;

            _shownTutorialPlayerIds.Add(player.PlayerId);
            _activeTutorialSteps = FactionTutorialCatalog.GetSteps(player.Faction);
            _tutorialStepIndex = 0;

            if (_tutorialHeader != null)
            {
                _tutorialHeader.text = $"{HudText.NationName(player)} ({HudText.Faction(player.Faction)}) Guide";
            }

            _tutorialOverlay.style.display = DisplayStyle.Flex;
            RefreshTutorialUi();
        }

        private void RefreshTutorialUi()
        {
            if (_activeTutorialSteps == null || _activeTutorialSteps.Count == 0)
            {
                CloseTutorial();
                return;
            }

            var step = _activeTutorialSteps[_tutorialStepIndex];
            if (_tutorialStepTitle != null) _tutorialStepTitle.text = step.Title;
            if (_tutorialStepBody != null) _tutorialStepBody.text = step.Body;
            if (_tutorialProgress != null) _tutorialProgress.text = $"Step {_tutorialStepIndex + 1} / {_activeTutorialSteps.Count}";

            if (_tutorialPrevButton != null)
            {
                _tutorialPrevButton.SetEnabled(_tutorialStepIndex > 0);
            }

            if (_tutorialNextButton != null)
            {
                bool isLast = _tutorialStepIndex >= _activeTutorialSteps.Count - 1;
                _tutorialNextButton.text = isLast ? "Done" : "Next";
            }
        }

        private void PreviousTutorialStep()
        {
            if (_tutorialStepIndex <= 0) return;
            _tutorialStepIndex--;
            RefreshTutorialUi();
        }

        private void AdvanceTutorialStep()
        {
            if (_activeTutorialSteps == null || _tutorialStepIndex >= _activeTutorialSteps.Count - 1)
            {
                CloseTutorial();
                return;
            }

            _tutorialStepIndex++;
            RefreshTutorialUi();
        }

        private void CloseTutorial()
        {
            if (_tutorialOverlay != null)
            {
                _tutorialOverlay.style.display = DisplayStyle.None;
            }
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