using System;
using System.Collections;
using System.Collections.Generic;
using Core.Combat;
using Core.Setup;
using Presentation.Config;
using Presentation.Map;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class MainMenuController : MonoBehaviour
    {
        private const string MainMenuSceneName = "MainMenu";
        private const string GameSceneName = "Prototype_CombatTest";

        private readonly List<NationId> _playerNations = new()
        {
            NationId.Rome,
            NationId.Spain,
            NationId.Celts,
            NationId.Venice
        };

        private readonly List<bool> _playerIsAi = new()
        {
            false,
            true,
            true,
            true
        };

        private GameSpeed _selectedSpeed = GameSpeed.Normal;
        private int _mapSeed;

        private VisualElement _presetOverlay;
        private VisualElement _optionsOverlay;
        private VisualElement _loadingOverlay;
        private Label _loadingSpinner;
        private Label _loadingStatusLabel;
        private VisualElement _loadingBarFill;
        private bool _isStartingGame;
        private Button _tutorialToggleButton;
        private Label _factionCapsLabel;
        private ScrollView _playersList;
        private Button _addPlayerButton;
        private Button _fastButton;
        private Button _normalButton;
        private Button _epicButton;
        private TextField _seedInput;

        private static bool _sceneHookRegistered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureAttachedInMainMenu()
        {
            if (!_sceneHookRegistered)
            {
                _sceneHookRegistered = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }

            AttachIfMainMenu(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachIfMainMenu(scene);

        private static void AttachIfMainMenu(Scene scene)
        {
            if (scene.name != MainMenuSceneName) return;

            var existing = FindFirstObjectByType<MainMenuController>();
            if (existing != null) return;

            var doc = FindFirstObjectByType<UIDocument>();
            if (doc == null)
            {
                var go = new GameObject("MainMenuUI");
                doc = go.AddComponent<UIDocument>();
            }

            if (doc.visualTreeAsset == null)
            {
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/MainMenu");
            }

            doc.gameObject.AddComponent<MainMenuController>();
        }

        private void OnEnable()
        {
            NationCatalogLoader.EnsureLoaded();
            var doc = GetComponent<UIDocument>();
            if (doc.visualTreeAsset == null)
            {
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/MainMenu");
            }

            var root = doc.rootVisualElement;
            if (root == null) return;

            _mapSeed = new System.Random().Next(1, 9999999);

            var newGameBtn = root.Q<Button>("new-game-button");
            var optionsBtn = root.Q<Button>("options-button");
            var quitBtn = root.Q<Button>("quit-button");
            _presetOverlay = root.Q<VisualElement>("preset-overlay");
            _optionsOverlay = root.Q<VisualElement>("options-overlay");
            _loadingOverlay = root.Q<VisualElement>("loading-overlay");
            _loadingSpinner = root.Q<Label>("loading-spinner");
            _loadingStatusLabel = root.Q<Label>("loading-status");
            _loadingBarFill = root.Q<VisualElement>("loading-bar-fill");
            _isStartingGame = false;
            _tutorialToggleButton = root.Q<Button>("tutorial-toggle-button");
            var optionsBackBtn = root.Q<Button>("options-back-button");
            _factionCapsLabel = root.Q<Label>("faction-caps-label");
            _playersList = root.Q<ScrollView>("players-list");
            _addPlayerButton = root.Q<Button>("add-player-button");
            _fastButton = root.Q<Button>("speed-fast-button");
            _normalButton = root.Q<Button>("speed-normal-button");
            _epicButton = root.Q<Button>("speed-epic-button");
            _epicButton?.AddToClassList("speed-button--last");
            _seedInput = root.Q<TextField>("seed-input");
            var randomSeedBtn = root.Q<Button>("seed-random-button");
            var backBtn = root.Q<Button>("preset-back-button");
            var startBtn = root.Q<Button>("start-game-button");

            if (newGameBtn != null) newGameBtn.clicked += OpenPresetDialog;
            if (optionsBtn != null) optionsBtn.clicked += OpenOptionsDialog;
            if (_tutorialToggleButton != null) _tutorialToggleButton.clicked += ToggleTutorial;
            if (optionsBackBtn != null) optionsBackBtn.clicked += CloseOptionsDialog;
            if (quitBtn != null) quitBtn.clicked += QuitGame;
            if (_addPlayerButton != null) _addPlayerButton.clicked += AddPlayer;
            if (_fastButton != null) _fastButton.clicked += () => SelectSpeed(GameSpeed.Fast);
            if (_normalButton != null) _normalButton.clicked += () => SelectSpeed(GameSpeed.Normal);
            if (_epicButton != null) _epicButton.clicked += () => SelectSpeed(GameSpeed.Epic);
            if (randomSeedBtn != null) randomSeedBtn.clicked += RandomizeSeed;
            if (backBtn != null) backBtn.clicked += ClosePresetDialog;
            if (startBtn != null) startBtn.clicked += StartGame;

            if (_seedInput != null)
            {
                _seedInput.value = _mapSeed.ToString();
            }

            if (_presetOverlay != null)
            {
                _presetOverlay.style.display = DisplayStyle.None;
            }

            if (_loadingOverlay != null)
            {
                _loadingOverlay.style.display = DisplayStyle.None;
            }

            if (_optionsOverlay != null)
            {
                _optionsOverlay.style.display = DisplayStyle.None;
            }

            RefreshTutorialToggleUi();
            RefreshPresetUi();
        }

        private void OpenOptionsDialog()
        {
            RefreshTutorialToggleUi();
            if (_optionsOverlay != null)
            {
                _optionsOverlay.style.display = DisplayStyle.Flex;
            }
        }

        private void CloseOptionsDialog()
        {
            if (_optionsOverlay != null)
            {
                _optionsOverlay.style.display = DisplayStyle.None;
            }
        }

        private void ToggleTutorial()
        {
            GameLaunchSettings.ShowTutorial = !GameLaunchSettings.ShowTutorial;
            RefreshTutorialToggleUi();
        }

        private void RefreshTutorialToggleUi()
        {
            if (_tutorialToggleButton == null) return;
            bool enabled = GameLaunchSettings.ShowTutorial;
            _tutorialToggleButton.text = enabled ? "Faction Tutorial: ON" : "Faction Tutorial: OFF";
            _tutorialToggleButton.EnableInClassList("action-button--primary", enabled);
        }

        private void OpenPresetDialog()
        {
            if (_presetOverlay != null)
            {
                _presetOverlay.style.display = DisplayStyle.Flex;
            }

            RefreshPresetUi();
        }

        private void ClosePresetDialog()
        {
            if (_presetOverlay != null)
            {
                _presetOverlay.style.display = DisplayStyle.None;
            }

            if (_loadingOverlay != null)
            {
                _loadingOverlay.style.display = DisplayStyle.None;
            }
        }

        private void AddPlayer()
        {
            if (_playerNations.Count >= GameLaunchSettings.MaxPlayers) return;

            var allNations = NationCatalog.All;
            for (int i = 0; i < allNations.Count; i++)
            {
                var candidate = allNations[i].Id;
                if (GameLaunchSettings.CanAddNation(_playerNations, candidate))
                {
                    _playerNations.Add(candidate);
                    _playerIsAi.Add(true);
                    RefreshPresetUi();
                    return;
                }
            }
        }

        private void RemovePlayer(int index)
        {
            if (_playerNations.Count <= GameLaunchSettings.MinPlayers) return;
            if (index < 0 || index >= _playerNations.Count) return;

            _playerNations.RemoveAt(index);
            _playerIsAi.RemoveAt(index);
            RefreshPresetUi();
        }

        private void TogglePlayerAi(int index)
        {
            if (index < 0 || index >= _playerIsAi.Count) return;

            _playerIsAi[index] = !_playerIsAi[index];
            RefreshPresetUi();
        }

        private void CyclePlayerNation(int index)
        {
            if (index < 0 || index >= _playerNations.Count) return;

            var allNations = NationCatalog.All;
            var current = _playerNations[index];
            int startIdx = 0;
            for (int i = 0; i < allNations.Count; i++)
            {
                if (allNations[i].Id == current)
                {
                    startIdx = i;
                    break;
                }
            }

            for (int offset = 1; offset <= allNations.Count; offset++)
            {
                var candidate = allNations[(startIdx + offset) % allNations.Count].Id;
                if (candidate == current) continue;

                if (!GameLaunchSettings.ContainsNation(_playerNations, candidate))
                {
                    _playerNations[index] = candidate;
                    RefreshPresetUi();
                    return;
                }
            }
        }

        private void SelectSpeed(GameSpeed speed)
        {
            _selectedSpeed = speed;
            RefreshSpeedButtons();
        }

        private void RandomizeSeed()
        {
            _mapSeed = new System.Random().Next(1, 9999999);
            if (_seedInput != null)
            {
                _seedInput.value = _mapSeed.ToString();
            }
        }

        private void RefreshPresetUi()
        {
            if (_playersList == null) return;

            _playersList.Clear();
            for (int i = 0; i < _playerNations.Count; i++)
            {
                int playerIndex = i;
                var nationId = _playerNations[i];
                var nation = NationCatalog.Get(nationId);

                var row = new VisualElement();
                row.AddToClassList("player-row");

                var dot = new VisualElement();
                dot.AddToClassList("player-dot");
                dot.style.backgroundColor = PlayerPalette.ForNation(nationId);
                dot.style.borderTopColor = PlayerPalette.ComplementaryForNation(nationId);
                dot.style.borderBottomColor = PlayerPalette.ComplementaryForNation(nationId);
                dot.style.borderLeftColor = PlayerPalette.ComplementaryForNation(nationId);
                dot.style.borderRightColor = PlayerPalette.ComplementaryForNation(nationId);

                var label = new Label($"Player {i + 1}");
                label.AddToClassList("player-name");

                bool isAi = i < _playerIsAi.Count && _playerIsAi[i];
                var controlBtn = new Button(() => TogglePlayerAi(playerIndex))
                {
                    text = isAi ? "AI" : "Human",
                    focusable = false
                };
                controlBtn.AddToClassList("action-button");
                controlBtn.AddToClassList("action-button--compact");
                controlBtn.AddToClassList("player-control-btn");
                controlBtn.EnableInClassList("action-button--primary", !isAi);

                var nationBtn = new Button(() => CyclePlayerNation(playerIndex))
                {
                    text = $"{nation.DisplayName} ({HudText.Faction(nation.Faction)})",
                    focusable = false
                };
                nationBtn.AddToClassList("action-button");
                nationBtn.AddToClassList("action-button--compact");
                nationBtn.AddToClassList("player-faction-btn");

                var removeBtn = new Button(() => RemovePlayer(playerIndex))
                {
                    text = "×",
                    focusable = false
                };
                removeBtn.AddToClassList("player-remove-btn");
                removeBtn.SetEnabled(_playerNations.Count > GameLaunchSettings.MinPlayers);

                row.Add(dot);
                row.Add(label);
                row.Add(controlBtn);
                row.Add(nationBtn);
                row.Add(removeBtn);
                _playersList.Add(row);
            }

            if (_factionCapsLabel != null)
            {
                int mil = GameLaunchSettings.CountFaction(_playerNations, FactionType.Militants);
                int zea = GameLaunchSettings.CountFaction(_playerNations, FactionType.Zealots);
                int gue = GameLaunchSettings.CountFaction(_playerNations, FactionType.Guerrillas);
                int gui = GameLaunchSettings.CountFaction(_playerNations, FactionType.Guilds);
                _factionCapsLabel.text =
                    $"Militants: {mil}/3  |  Zealots: {zea}/3  |  Guerrillas: {gue}/3  |  Guilds: {gui}/3";
            }

            if (_addPlayerButton != null)
            {
                _addPlayerButton.SetEnabled(_playerNations.Count < GameLaunchSettings.MaxPlayers);
            }

            RefreshSpeedButtons();
        }

        private void RefreshSpeedButtons()
        {
            var fast = GameLaunchSettings.GetSpeedValues(GameSpeed.Fast);
            var normal = GameLaunchSettings.GetSpeedValues(GameSpeed.Normal);
            var epic = GameLaunchSettings.GetSpeedValues(GameSpeed.Epic);
            if (_fastButton != null) _fastButton.text = $"Fast ({fast.ActionPoints} AP / {fast.VictoryPoints} VP)";
            if (_normalButton != null) _normalButton.text = $"Normal ({normal.ActionPoints} AP / {normal.VictoryPoints} VP)";
            if (_epicButton != null) _epicButton.text = $"Epic ({epic.ActionPoints} AP / {epic.VictoryPoints} VP)";

            _fastButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Fast);
            _normalButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Normal);
            _epicButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Epic);
        }

        private void StartGame()
        {
            if (_isStartingGame) return;
            _isStartingGame = true;

            int seed = ParseSeed(_seedInput?.value, _mapSeed);
            GameLaunchSettings.PendingPreset = new GamePreset(
                new List<NationId>(_playerNations),
                _selectedSpeed,
                seed,
                new List<bool>(_playerIsAi));

            if (_presetOverlay != null) _presetOverlay.style.display = DisplayStyle.None;
            if (_loadingOverlay != null) _loadingOverlay.style.display = DisplayStyle.Flex;

            StartCoroutine(LoadGameRoutine());
        }

        private IEnumerator LoadGameRoutine()
        {
            const float minLoadingSeconds = 0.85f;
            float elapsed = 0f;
            var op = SceneManager.LoadSceneAsync(GameSceneName);
            if (op == null)
            {
                SceneManager.LoadScene(GameSceneName);
                yield break;
            }

            op.allowSceneActivation = false;
            while (op.progress < 0.9f || elapsed < minLoadingSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float sceneProgress = Mathf.Clamp01(op.progress / 0.9f);
                float timeProgress = Mathf.Clamp01(elapsed / minLoadingSeconds);
                float visualProgress = Mathf.Min(sceneProgress, timeProgress);

                if (_loadingBarFill != null)
                {
                    _loadingBarFill.style.width = Length.Percent(visualProgress * 100f);
                }

                if (_loadingSpinner != null)
                {
                    _loadingSpinner.style.rotate = new Rotate(new Angle(elapsed * 240f, AngleUnit.Degree));
                }

                if (_loadingStatusLabel != null)
                {
                    int dots = ((int)(elapsed * 3f) % 3) + 1;
                    _loadingStatusLabel.text = "Charting provinces and placing starting forces" + new string('.', dots);
                }

                yield return null;
            }

            if (_loadingBarFill != null)
            {
                _loadingBarFill.style.width = Length.Percent(100f);
            }

            op.allowSceneActivation = true;
        }

        private static int ParseSeed(string raw, int fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (int.TryParse(raw.Trim(), out int numeric)) return numeric;
            return raw.Trim().GetHashCode();
        }

        private static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
