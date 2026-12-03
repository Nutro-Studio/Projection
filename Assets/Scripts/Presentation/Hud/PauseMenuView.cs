using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// In-game menu (Esc or the ☰ button): resume, rules, settings, back to the Main Menu, quit.
    /// Leaving asks for a second click because the match is not saved.
    /// </summary>
    public sealed class PauseMenuView
    {
        public const string MainMenuSceneName = "MainMenu";

        private readonly VisualElement _layer;
        private readonly HowToPlayPanel _howToPlay;
        private readonly SettingsPanel _settings;
        private readonly Button _mainMenuButton;
        private readonly Button _quitButton;
        private readonly Label _warning;
        private bool _leaveArmed;
        private bool _quitArmed;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public PauseMenuView(VisualElement root, HowToPlayPanel howToPlay, SettingsPanel settings)
        {
            _howToPlay = howToPlay;
            _settings = settings;

            _layer = ModalUi.Layer();
            var card = ModalUi.Card("modal-card--narrow");
            _layer.Add(card);

            card.Add(ModalUi.Text("Paused", "modal-title"));
            card.Add(ModalUi.Button("Resume", Close, primary: true));
            card.Add(ModalUi.Button("How to Play", () => OpenChild(() => _howToPlay.Open(Reopen))));
            card.Add(ModalUi.Button("Settings", () => OpenChild(() => _settings.Open(Reopen))));
            _mainMenuButton = ModalUi.Button("Main Menu", LeaveToMainMenu);
            card.Add(_mainMenuButton);
            _quitButton = ModalUi.Button("Quit Game", QuitGame);
            card.Add(_quitButton);
            _warning = ModalUi.Text("The current match is not saved.", "modal-text");
            _warning.style.marginTop = 10;
            _warning.style.unityTextAlign = TextAnchor.MiddleCenter;
            card.Add(_warning);

            root.Add(_layer);
        }

        public void Open()
        {
            ResetConfirmations();
            _layer.BringToFront();
            ModalUi.Show(_layer, true);
        }

        public void Close()
        {
            ResetConfirmations();
            ModalUi.Show(_layer, false);
        }

        /// <summary>Esc: closes the topmost panel first, then toggles the menu.</summary>
        public void HandleEscape()
        {
            if (_settings.IsOpen)
            {
                _settings.Close();
                return;
            }

            if (_howToPlay.IsOpen)
            {
                _howToPlay.Close();
                return;
            }

            if (IsOpen) Close();
            else Open();
        }

        public bool IsAnyOpen => IsOpen || _settings.IsOpen || _howToPlay.IsOpen;

        private void OpenChild(System.Action open)
        {
            ModalUi.Show(_layer, false);
            open();
        }

        private void Reopen() => Open();

        private void LeaveToMainMenu()
        {
            if (!_leaveArmed)
            {
                ResetConfirmations();
                _leaveArmed = true;
                _mainMenuButton.text = "Click again to leave";
                return;
            }

            SceneManager.LoadScene(MainMenuSceneName);
        }

        private void QuitGame()
        {
            if (!_quitArmed)
            {
                ResetConfirmations();
                _quitArmed = true;
                _quitButton.text = "Click again to quit";
                return;
            }

            Quit();
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ResetConfirmations()
        {
            _leaveArmed = false;
            _quitArmed = false;
            _mainMenuButton.text = "Main Menu";
            _quitButton.text = "Quit Game";
        }
    }
}
