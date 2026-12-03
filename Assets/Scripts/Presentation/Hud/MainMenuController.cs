using System;
using System.Collections.Generic;
using Core.Combat;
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

        private static readonly FactionType[] AllFactions =
        {
            FactionType.Militants,
            FactionType.Zealots,
            FactionType.Guerrillas,
            FactionType.Guilds
        };

        private readonly List<FactionType> _playerFactions = new()
        {
            FactionType.Militants,
            FactionType.Zealots,
            FactionType.Guerrillas,
            FactionType.Guilds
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
            var doc = GetComponent<UIDocument>();
            if (doc.visualTreeAsset == null)
            {
                doc.visualTreeAsset = Resources.Load<VisualTreeAsset>("UI/MainMenu");
            }

            var root = doc.rootVisualElement;
            if (root == null) return;

            _mapSeed = new System.Random().Next(1, 9999999);

            var newGameBtn = root.Q<Button>("new-game-button");
            var quitBtn = root.Q<Button>("quit-button");
            _presetOverlay = root.Q<VisualElement>("preset-overlay");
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

            RefreshPresetUi();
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
        }

        private void AddPlayer()
        {
            if (_playerFactions.Count >= GameLaunchSettings.MaxPlayers) return;

            for (int i = 0; i < AllFactions.Length; i++)
            {
                var candidate = AllFactions[i];
                if (GameLaunchSettings.CanAddFaction(_playerFactions, candidate))
                {
                    _playerFactions.Add(candidate);
                    _playerIsAi.Add(true);
                    RefreshPresetUi();
                    return;
                }
            }
        }

        private void RemovePlayer(int index)
        {
            if (_playerFactions.Count <= GameLaunchSettings.MinPlayers) return;
            if (index < 0 || index >= _playerFactions.Count) return;

            _playerFactions.RemoveAt(index);
            _playerIsAi.RemoveAt(index);
            RefreshPresetUi();
        }

        private void TogglePlayerAi(int index)
        {
            if (index < 0 || index >= _playerIsAi.Count) return;

            _playerIsAi[index] = !_playerIsAi[index];
            RefreshPresetUi();
        }

        private void CyclePlayerFaction(int index)
        {
            if (index < 0 || index >= _playerFactions.Count) return;

            var current = _playerFactions[index];
            int startIdx = Array.IndexOf(AllFactions, current);

            for (int offset = 1; offset <= AllFactions.Length; offset++)
            {
                var candidate = AllFactions[(startIdx + offset) % AllFactions.Length];
                if (candidate == current) continue;

                int currentCount = GameLaunchSettings.CountFaction(_playerFactions, candidate);
                if (currentCount < GameLaunchSettings.GetMaxCountForFaction(candidate))
                {
                    _playerFactions[index] = candidate;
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
            for (int i = 0; i < _playerFactions.Count; i++)
            {
                int playerIndex = i;
                var faction = _playerFactions[i];

                var row = new VisualElement();
                row.AddToClassList("player-row");

                var dot = new VisualElement();
                dot.AddToClassList("player-dot");
                dot.style.backgroundColor = PlayerPalette.ForPlayerId(i + 1);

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

                var factionBtn = new Button(() => CyclePlayerFaction(playerIndex))
                {
                    text = HudText.Faction(faction),
                    focusable = false
                };
                factionBtn.AddToClassList("action-button");
                factionBtn.AddToClassList("action-button--compact");
                factionBtn.AddToClassList("player-faction-btn");

                var removeBtn = new Button(() => RemovePlayer(playerIndex))
                {
                    text = "×",
                    focusable = false
                };
                removeBtn.AddToClassList("player-remove-btn");
                removeBtn.SetEnabled(_playerFactions.Count > GameLaunchSettings.MinPlayers);

                row.Add(dot);
                row.Add(label);
                row.Add(controlBtn);
                row.Add(factionBtn);
                row.Add(removeBtn);
                _playersList.Add(row);
            }

            if (_factionCapsLabel != null)
            {
                int mil = GameLaunchSettings.CountFaction(_playerFactions, FactionType.Militants);
                int zea = GameLaunchSettings.CountFaction(_playerFactions, FactionType.Zealots);
                int gue = GameLaunchSettings.CountFaction(_playerFactions, FactionType.Guerrillas);
                int gui = GameLaunchSettings.CountFaction(_playerFactions, FactionType.Guilds);
                _factionCapsLabel.text =
                    $"Militants: {mil}/2  |  Zealots: {zea}/2  |  Guerrillas: {gue}/3  |  Guilds: {gui}/2";
            }

            if (_addPlayerButton != null)
            {
                _addPlayerButton.SetEnabled(_playerFactions.Count < GameLaunchSettings.MaxPlayers);
            }

            RefreshSpeedButtons();
        }

        private void RefreshSpeedButtons()
        {
            _fastButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Fast);
            _normalButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Normal);
            _epicButton?.EnableInClassList("action-button--primary", _selectedSpeed == GameSpeed.Epic);
        }

        private void StartGame()
        {
            int seed = ParseSeed(_seedInput?.value, _mapSeed);
            GameLaunchSettings.PendingPreset = new GamePreset(
                new List<FactionType>(_playerFactions),
                _selectedSpeed,
                seed,
                new List<bool>(_playerIsAi));

            SceneManager.LoadScene(GameSceneName);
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
