using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Full-screen loading overlay that survives the scene change: a spinner and progress bar while
    /// the game scene loads, kept up until <see cref="Hide"/> is called once the map is built.
    /// </summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        private const int SortingOrder = 1000;
        private const float SpinDegreesPerSecond = 300f;

        private static LoadingScreen _instance;

        private VisualElement _spinner;
        private VisualElement _barFill;
        private Label _status;
        private float _angle;

        public static void LoadScene(string sceneName, PanelSettings panelSettings)
        {
            if (_instance != null) return;

            var go = new GameObject("LoadingScreen");
            DontDestroyOnLoad(go);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.sortingOrder = SortingOrder;
            _instance = go.AddComponent<LoadingScreen>();
            _instance.Build(doc.rootVisualElement);
            _instance.StartCoroutine(_instance.Load(sceneName));
        }

        /// <summary>Called by the game scene when the board is ready.</summary>
        public static void Hide()
        {
            if (_instance == null) return;
            Destroy(_instance.gameObject);
            _instance = null;
        }

        private IEnumerator Load(string sceneName)
        {
            // Let the overlay render once before the heavy load starts.
            yield return null;

            var operation = SceneManager.LoadSceneAsync(sceneName);
            while (!operation.isDone)
            {
                SetProgress(Mathf.Clamp01(operation.progress / 0.9f) * 0.7f, "Loading the continent...");
                yield return null;
            }

            SetProgress(0.85f, "Building the map...");
        }

        private void Update()
        {
            if (_spinner == null) return;
            _angle = (_angle + SpinDegreesPerSecond * Time.unscaledDeltaTime) % 360f;
            _spinner.style.rotate = new Rotate(_angle);
        }

        private void SetProgress(float value, string status)
        {
            _barFill.style.width = Length.Percent(value * 100f);
            _status.text = status;
        }

        private void Build(VisualElement root)
        {
            var cream = new Color(0.98f, 0.94f, 0.85f);
            var gold = new Color(1f, 0.84f, 0.36f);

            var layer = new VisualElement();
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            layer.style.alignItems = Align.Center;
            layer.style.justifyContent = Justify.Center;
            layer.style.backgroundColor = new Color(0.063f, 0.086f, 0.118f);
            root.Add(layer);

            _spinner = new VisualElement();
            _spinner.style.width = 56;
            _spinner.style.height = 56;
            _spinner.style.marginBottom = 22;
            SetBorder(_spinner, 6, new Color(1f, 1f, 1f, 0.12f), 28);
            _spinner.style.borderTopColor = gold;
            layer.Add(_spinner);

            var title = new Label("PROJECTION");
            title.style.fontSize = 30;
            title.style.color = gold;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 14;
            layer.Add(title);

            var bar = new VisualElement();
            bar.style.width = 320;
            bar.style.height = 10;
            bar.style.backgroundColor = new Color(1f, 1f, 1f, 0.12f);
            SetBorder(bar, 0, Color.clear, 5);
            bar.style.overflow = Overflow.Hidden;
            _barFill = new VisualElement();
            _barFill.style.height = Length.Percent(100);
            _barFill.style.width = 0;
            _barFill.style.backgroundColor = gold;
            bar.Add(_barFill);
            layer.Add(bar);

            _status = new Label("Preparing...");
            _status.style.marginTop = 10;
            _status.style.fontSize = 15;
            _status.style.color = cream;
            layer.Add(_status);
        }

        private static void SetBorder(VisualElement element, float width, Color color, float radius)
        {
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}
