using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Management;

namespace LabTour
{
    /// <summary>
    /// Editor-only helper so you can test the tour without an iPad.
    /// If XR Simulation is running, it already moves the camera and this script does nothing.
    /// Otherwise: WASD / arrow keys to walk, Q/E down/up, hold right mouse to look around.
    /// Then press "Simulate START scan" on the first screen.
    /// </summary>
    public class EditorFlyCamera : MonoBehaviour
    {
        public float speed = 1.6f;
        public float lookSpeed = 0.15f;
        float yaw, pitch;
        bool active;

        void Start()
        {
            if (!Application.isEditor) { enabled = false; return; }
            var settings = XRGeneralSettings.Instance;
            bool xrRunning = settings != null && settings.Manager != null && settings.Manager.activeLoader != null;
            active = !xrRunning;
            if (!active) { enabled = false; return; }

            var tpd = GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            if (tpd != null) tpd.enabled = false;
            if (transform.position.y < 0.5f) transform.position = new Vector3(transform.position.x, 1.4f, transform.position.z);
            var e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x;
        }

        void Update()
        {
            if (!active) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                yaw += d.x * lookSpeed;
                pitch = Mathf.Clamp(pitch - d.y * lookSpeed, -80f, 80f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            if (kb == null) return;
            var move = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += Vector3.forward;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move += Vector3.back;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move += Vector3.left;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += Vector3.right;
            var flat = Quaternion.Euler(0f, yaw, 0f);
            var delta = flat * move * speed * Time.deltaTime;
            if (kb.eKey.isPressed) delta.y += speed * Time.deltaTime;
            if (kb.qKey.isPressed) delta.y -= speed * Time.deltaTime;
            transform.position += delta;
        }
    }
}
