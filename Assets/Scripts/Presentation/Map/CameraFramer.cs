using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Presentation.Map
{
    public sealed class CameraFramer : MonoBehaviour
    {
        private const float DragThresholdPixels = 6f;

        [SerializeField] private float _padding = 1.08f;
        [SerializeField] private float _zoomSpeed = 3.5f;
        [SerializeField] private float _keyZoomSpeed = 25f;
        [SerializeField] private float _panSpeed = 1.2f;
        [SerializeField] private float _minOrthoSize = 6f;
        [SerializeField] private float _maxOrthoSize = 60f;

        [Tooltip("Share of the screen width on the left kept free for the province panel.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _leftPanelShare = 0.12f;

        private Camera _camera;
        private Func<Vector2, bool> _isPointerOverUi;
        private Func<bool> _isInputBlocked;
        private Vector2 _minCenter;
        private Vector2 _maxCenter;
        private bool _hasBounds;

        private bool _isPointerDown;
        private bool _isDragging;
        private Vector2 _pressScreenPos;
        private Vector2 _lastDragScreenPos;

        public bool WasDragThisPress => _isDragging;

        public void SetPointerOverUiCheck(Func<Vector2, bool> isPointerOverUi)
        {
            _isPointerOverUi = isPointerOverUi;
        }

        /// <summary>While this returns true (a menu covers the map) the camera ignores all input.</summary>
        public void SetInputBlockedCheck(Func<bool> isInputBlocked)
        {
            _isInputBlocked = isInputBlocked;
        }

        public void Frame(Camera targetCamera, IReadOnlyList<ProvinceView> views)
        {
            _camera = targetCamera;
            if (_camera == null || views == null || views.Count == 0) return;

            var spriteBounds = new Bounds(views[0].transform.position, Vector3.zero);
            Vector2 minPos = views[0].transform.position;
            Vector2 maxPos = minPos;

            for (int i = 0; i < views.Count; i++)
            {
                Vector3 pos = views[i].transform.position;
                minPos = Vector2.Min(minPos, pos);
                maxPos = Vector2.Max(maxPos, pos);

                if (views[i].TryGetComponent<SpriteRenderer>(out var sr) && sr.enabled)
                {
                    spriteBounds.Encapsulate(sr.bounds);
                }
                else if (views[i].TryGetComponent<Collider2D>(out var col))
                {
                    spriteBounds.Encapsulate(col.bounds);
                }
                else
                {
                    spriteBounds.Encapsulate(pos);
                }
            }

            _minCenter = minPos;
            _maxCenter = maxPos;
            _hasBounds = true;

            float freeShare = 1f - _leftPanelShare;
            float halfHeight = spriteBounds.extents.y * _padding;
            float halfWidth = (spriteBounds.extents.x * _padding) / Mathf.Max(0.01f, _camera.aspect * freeShare);
            _camera.orthographicSize = Mathf.Clamp(Mathf.Max(halfHeight, halfWidth), _minOrthoSize, _maxOrthoSize);

            Vector2 mapCenter = (minPos + maxPos) * 0.5f;
            float centerX = mapCenter.x - GetLeftPanelWorldOffset();
            Vector3 camPos = _camera.transform.position;
            _camera.transform.position = new Vector3(centerX, mapCenter.y, camPos.z);

            ClampCameraPosition();
        }

        private void Update()
        {
            if (_camera == null) return;
            if (_isInputBlocked != null && _isInputBlocked()) return;

            HandleKeyboardAndGamepadPan();
            HandleMouseDragPan();
            HandleZoom();
        }

        private void HandleKeyboardAndGamepadPan()
        {
            Vector2 dir = Vector2.zero;

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) dir.x -= 1f;
                if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) dir.x += 1f;
                if (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed) dir.y -= 1f;
                if (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed) dir.y += 1f;
            }

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.0225f) dir += stick;

                Vector2 dpad = gamepad.dpad.ReadValue();
                if (dpad.sqrMagnitude > 0.01f) dir += dpad;
            }

            if (dir.sqrMagnitude <= 0.001f) return;

            float step = _panSpeed * _camera.orthographicSize * Time.deltaTime;
            Vector3 pos = _camera.transform.position;
            pos.x += dir.normalized.x * step;
            pos.y += dir.normalized.y * step;
            _camera.transform.position = pos;

            ClampCameraPosition();
        }

        private void HandleMouseDragPan()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 screenPos = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame)
            {
                bool overUi = _isPointerOverUi != null && _isPointerOverUi(screenPos);
                _isPointerDown = !overUi;
                _isDragging = false;
                _pressScreenPos = screenPos;
                _lastDragScreenPos = screenPos;
            }

            if (_isPointerDown && mouse.leftButton.isPressed)
            {
                if (!_isDragging && Vector2.Distance(screenPos, _pressScreenPos) >= DragThresholdPixels)
                {
                    _isDragging = true;
                    _lastDragScreenPos = screenPos;
                }

                if (_isDragging)
                {
                    Vector3 worldPrev = _camera.ScreenToWorldPoint(_lastDragScreenPos);
                    Vector3 worldCurr = _camera.ScreenToWorldPoint(screenPos);
                    Vector3 delta = worldPrev - worldCurr;
                    delta.z = 0f;

                    _camera.transform.position += delta;
                    _lastDragScreenPos = screenPos;
                    ClampCameraPosition();
                }
            }

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                _isPointerDown = false;
            }
        }

        private void HandleZoom()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                bool overUi = _isPointerOverUi != null && _isPointerOverUi(mouse.position.ReadValue());
                if (Mathf.Abs(scroll) > 0.01f && !overUi)
                {
                    float delta = -Mathf.Sign(scroll) * _zoomSpeed;
                    ApplyZoom(delta, mouse.position.ReadValue());
                }
            }

            float keyAxis = 0f;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.equalsKey.isPressed || keyboard.numpadPlusKey.isPressed || keyboard.pageUpKey.isPressed)
                {
                    keyAxis -= 1f; // Zoom in (smaller ortho size)
                }

                if (keyboard.minusKey.isPressed || keyboard.numpadMinusKey.isPressed || keyboard.pageDownKey.isPressed)
                {
                    keyAxis += 1f; // Zoom out (larger ortho size)
                }
            }

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.rightTrigger.ReadValue() > 0.2f || gamepad.rightShoulder.isPressed) keyAxis -= 1f;
                if (gamepad.leftTrigger.ReadValue() > 0.2f || gamepad.leftShoulder.isPressed) keyAxis += 1f;
            }

            if (Mathf.Abs(keyAxis) > 0.01f)
            {
                float visibleCenterScreenX = Screen.width * (_leftPanelShare + (1f - _leftPanelShare) * 0.5f);
                var anchorScreenPos = new Vector2(visibleCenterScreenX, Screen.height * 0.5f);
                ApplyZoom(keyAxis * _keyZoomSpeed * Time.deltaTime, anchorScreenPos);
            }
        }

        private void ApplyZoom(float delta, Vector2 anchorScreenPos)
        {
            float prevSize = _camera.orthographicSize;
            float nextSize = Mathf.Clamp(prevSize + delta, _minOrthoSize, _maxOrthoSize);
            if (Mathf.Approximately(prevSize, nextSize)) return;

            Vector3 worldBefore = _camera.ScreenToWorldPoint(anchorScreenPos);
            _camera.orthographicSize = nextSize;
            Vector3 worldAfter = _camera.ScreenToWorldPoint(anchorScreenPos);

            Vector3 offset = worldBefore - worldAfter;
            offset.z = 0f;

            _camera.transform.position += offset;
            ClampCameraPosition();
        }

        private float GetLeftPanelWorldOffset()
        {
            float viewWidth = 2f * _camera.orthographicSize * _camera.aspect;
            return viewWidth * _leftPanelShare * 0.5f;
        }

        private void ClampCameraPosition()
        {
            if (!_hasBounds) return;

            float panelOffset = GetLeftPanelWorldOffset();
            Vector3 pos = _camera.transform.position;
            pos.x = Mathf.Clamp(pos.x, _minCenter.x - panelOffset, _maxCenter.x - panelOffset);
            pos.y = Mathf.Clamp(pos.y, _minCenter.y, _maxCenter.y);
            _camera.transform.position = pos;
        }
    }
}
