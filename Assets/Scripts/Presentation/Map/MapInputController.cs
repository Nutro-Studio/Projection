using Core.Combat;
using Presentation.Hud;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Presentation.Map
{
    /// <summary>
    /// Forwards mouse and keyboard input to the HUD interaction state.
    /// </summary>
    public class MapInputController : MonoBehaviour
    {
        private HudInteraction _interaction;
        private HudController _hud;
        private Camera _camera;
        private CameraFramer _cameraFramer;
        private bool _pressStartedOverUi;

        public void Initialize(
            HudInteraction interaction,
            HudController hud,
            Camera mapCamera,
            CameraFramer cameraFramer = null)
        {
            _interaction = interaction;
            _hud = hud;
            _camera = mapCamera;
            _cameraFramer = cameraFramer;
        }

        private void Update()
        {
            if (_interaction == null) return;

            var mouse = Mouse.current;
            if (mouse != null && !_hud.IsInputBlocked)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _pressStartedOverUi = _hud.IsPointerOverUi(screenPos);
                }

                if (mouse.leftButton.wasReleasedThisFrame && !_pressStartedOverUi)
                {
                    bool wasDrag = _cameraFramer != null && _cameraFramer.WasDragThisPress;
                    if (!wasDrag)
                    {
                        HandleClick(screenPos);
                    }
                }
            }

            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                _hud.ConfirmOrEndTurn();
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                _hud.ConfirmHandoff();
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                _hud.HandleEscape();
            }
        }

        private void HandleClick(Vector2 screenPosition)
        {
            if (_hud.IsPointerOverUi(screenPosition)) return;

            Vector2 worldPosition = _camera.ScreenToWorldPoint(screenPosition);
            var hit = Physics2D.OverlapPoint(worldPosition);
            if (hit != null && hit.TryGetComponent(out ProvinceView province))
            {
                if (_interaction.Targeting == TargetingMode.None
                    && province.TryGetUnitChipAt(worldPosition, out int ownerId, out UnitType unitType))
                {
                    _interaction.ClickUnitOnMap(province.ProvinceId, ownerId, unitType);
                    return;
                }

                _interaction.ClickProvince(province.ProvinceId);
                return;
            }

            _interaction.ClickEmptySpace();
        }
    }
}
