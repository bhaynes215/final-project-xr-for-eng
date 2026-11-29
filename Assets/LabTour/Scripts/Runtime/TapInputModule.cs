using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LabTour
{
    /// <summary>
    /// A small, single-finger UI input module that reads the touchscreen (or mouse in the editor) directly
    /// from the Input System and sends uGUI the usual events: press, release, click, and drag (for scrolling).
    ///
    /// Why not InputSystemUIInputModule? On device it saw no button presses even though the Input System
    /// reported touches at the right place, so the tour drives uGUI itself. One finger is all the tour needs.
    /// </summary>
    public class TapInputModule : BaseInputModule
    {
        /// <summary>How far (in inches) a finger must move before a press becomes a scroll instead of a tap.</summary>
        public float dragThresholdInches = 0.08f;

        PointerEventData ped;
        bool down;
        readonly List<RaycastResult> hits = new List<RaycastResult>();

        // BaseInputModule's default `input` uses the legacy Input Manager, which is turned off in this project.
        // Nothing here touches it.

        public override bool IsModuleSupported() => true;
        public override bool ShouldActivateModule() => isActiveAndEnabled;

        static bool ReadPointer(out bool pressed, out Vector2 pos)
        {
            var ts = Touchscreen.current;
            if (ts != null && (ts.primaryTouch.press.isPressed || ts.primaryTouch.press.wasReleasedThisFrame))
            {
                pressed = ts.primaryTouch.press.isPressed;
                pos = ts.primaryTouch.position.ReadValue();
                return true;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                pressed = mouse.leftButton.isPressed;
                pos = mouse.position.ReadValue();
                return true;
            }
            pressed = false;
            pos = default;
            return false;
        }

        GameObject Raycast(Vector2 pos)
        {
            ped.position = pos;
            hits.Clear();
            eventSystem.RaycastAll(ped, hits);
            var rr = FindFirstRaycast(hits);
            ped.pointerCurrentRaycast = rr;
            return rr.gameObject;
        }

        float DragThresholdPx()
        {
            float dpi = Screen.dpi > 0 ? Screen.dpi : 160f;
            return Mathf.Max(eventSystem.pixelDragThreshold, dpi * dragThresholdInches);
        }

        public override void Process()
        {
            if (!ReadPointer(out bool pressed, out Vector2 pos))
            {
                if (down) Release(ped != null ? ped.position : Vector2.zero);
                return;
            }

            if (pressed && !down) Press(pos);
            else if (pressed && down) Move(pos);
            else if (!pressed && down) Release(pos);
        }

        void Press(Vector2 pos)
        {
            down = true;
            ped = new PointerEventData(eventSystem)
            {
                pointerId = 0,
                button = PointerEventData.InputButton.Left,
                pressPosition = pos,
                position = pos,
                delta = Vector2.zero,
                eligibleForClick = true,
                useDragThreshold = true,
                clickCount = 1,
                clickTime = Time.unscaledTime,
            };
            var go = Raycast(pos);
            ped.pointerPressRaycast = ped.pointerCurrentRaycast;
            HandlePointerExitAndEnter(ped, go);

            var pressHandler = ExecuteEvents.ExecuteHierarchy(go, ped, ExecuteEvents.pointerDownHandler);
            if (pressHandler == null) pressHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            ped.pointerPress = pressHandler;
            ped.rawPointerPress = go;

            ped.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(go);
            if (ped.pointerDrag != null) ExecuteEvents.Execute(ped.pointerDrag, ped, ExecuteEvents.initializePotentialDrag);
        }

        void Move(Vector2 pos)
        {
            ped.delta = pos - ped.position;
            var go = Raycast(pos);
            HandlePointerExitAndEnter(ped, go);

            if (ped.pointerDrag == null) return;
            if (!ped.dragging && (pos - ped.pressPosition).sqrMagnitude >= DragThresholdPx() * DragThresholdPx())
            {
                ExecuteEvents.Execute(ped.pointerDrag, ped, ExecuteEvents.beginDragHandler);
                ped.dragging = true;
                // A scroll is not a tap: release the button under the finger without clicking it.
                if (ped.pointerPress != null && ped.pointerPress != ped.pointerDrag)
                {
                    ExecuteEvents.Execute(ped.pointerPress, ped, ExecuteEvents.pointerUpHandler);
                    ped.eligibleForClick = false;
                    ped.pointerPress = null;
                    ped.rawPointerPress = null;
                }
            }
            if (ped.dragging && ped.delta.sqrMagnitude > 0f)
                ExecuteEvents.Execute(ped.pointerDrag, ped, ExecuteEvents.dragHandler);
        }

        void Release(Vector2 pos)
        {
            down = false;
            var go = Raycast(pos);

            if (ped.pointerPress != null)
                ExecuteEvents.Execute(ped.pointerPress, ped, ExecuteEvents.pointerUpHandler);

            var clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            if (ped.pointerPress != null && ped.pointerPress == clickHandler && ped.eligibleForClick)
                ExecuteEvents.Execute(ped.pointerPress, ped, ExecuteEvents.pointerClickHandler);
            else if (ped.dragging)
                ExecuteEvents.ExecuteHierarchy(go, ped, ExecuteEvents.dropHandler);

            if (ped.pointerDrag != null && ped.dragging)
                ExecuteEvents.Execute(ped.pointerDrag, ped, ExecuteEvents.endDragHandler);

            ped.dragging = false;
            ped.pointerPress = null;
            ped.rawPointerPress = null;
            ped.pointerDrag = null;
            // Touch has no hover: leave whatever the finger was over so buttons don't stay highlighted.
            HandlePointerExitAndEnter(ped, null);
        }

        public override void DeactivateModule()
        {
            base.DeactivateModule();
            if (down && ped != null) Release(ped.position);
        }
    }
}
