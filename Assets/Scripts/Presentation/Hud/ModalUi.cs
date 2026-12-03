using System;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Small element factories for the code-built modal overlays (styled by Overlays.uss).
    /// </summary>
    public static class ModalUi
    {
        public static VisualElement Layer(string className = "modal-layer")
        {
            var layer = new VisualElement();
            layer.AddToClassList(className);
            layer.style.display = DisplayStyle.None;
            return layer;
        }

        public static VisualElement Card(params string[] classNames)
        {
            var card = new VisualElement();
            card.AddToClassList("modal-card");
            for (int i = 0; i < classNames.Length; i++) card.AddToClassList(classNames[i]);
            return card;
        }

        public static Label Text(string text, string className = "modal-text")
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        public static Button Button(string text, Action onClick, bool primary = false)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList("action-button");
            if (primary) button.AddToClassList("action-button--primary");
            return button;
        }

        public static void Show(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
