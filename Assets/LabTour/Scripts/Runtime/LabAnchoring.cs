using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LabTour
{
    /// <summary>
    /// Lines the virtual lab up with the real one using printed signs (image markers).
    ///  • START sign  → sets the whole lab frame.
    ///  • Station sign (already measured) → re-snaps the lab frame locally, killing drift and heading error.
    ///  • Station sign (not measured yet, or in setup mode) → records where that sign really is.
    /// Everything lab-relative lives under <see cref="LabRoot"/>.
    /// </summary>
    public class LabAnchoring : MonoBehaviour
    {
        public Transform LabRoot { get; private set; }
        public bool IsAnchored { get; private set; }
        public string LastAnchorMarker { get; private set; }

        public event Action<string> Anchored;          // marker name
        public event Action<Station> StationSurveyed;

        /// <summary>Signs farther than this are too inaccurate to re-anchor from.</summary>
        public float maxReanchorDistance = 3.5f;

        ARTrackedImageManager imageManager;
        Camera cam;
        TourData data;
        Func<bool> isSetupMode;

        Vector3 targetPos;
        Quaternion targetRot = Quaternion.identity;
        bool snapNext = true;
        float lastAnchoredEvent = -999f;
        string closestName;   // null = no restriction (e.g. simulated scans)
        readonly Dictionary<string, float> lastSurveyEvent = new Dictionary<string, float>();

        public void Init(TourData tourData, ARTrackedImageManager manager, Camera camera, Func<bool> setupMode)
        {
            data = tourData;
            imageManager = manager;
            cam = camera;
            isSetupMode = setupMode;
            LabRoot = new GameObject("Lab Root (lab space)").transform;
        }

        public void ResetAnchor()
        {
            IsAnchored = false;
            snapNext = true;
        }

        /// <summary>Next detection jumps straight to the new alignment instead of easing.</summary>
        public void ForceSnapNext() => snapNext = true;

        void Update()
        {
            if (imageManager != null && imageManager.enabled)
            {
                // Only the closest visible sign may re-anchor (two signs in view would otherwise fight).
                closestName = null;
                float best = float.MaxValue;
                foreach (var img in imageManager.trackables)
                {
                    if (img.trackingState != TrackingState.Tracking || cam == null) continue;
                    float d = Vector3.Distance(cam.transform.position, img.transform.position);
                    if (d < best) { best = d; closestName = img.referenceImage.name; }
                }
                foreach (var img in imageManager.trackables)
                {
                    if (img.trackingState != TrackingState.Tracking) continue;
                    var t = img.transform;
                    Process(img.referenceImage.name, t.position, t.up, t.forward);
                }
            }

            if (!IsAnchored) return;
            if (snapNext)
            {
                LabRoot.SetPositionAndRotation(targetPos, targetRot);
                snapNext = false;
            }
            else
            {
                float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
                LabRoot.SetPositionAndRotation(
                    Vector3.Lerp(LabRoot.position, targetPos, k),
                    Quaternion.Slerp(LabRoot.rotation, targetRot, k));
            }
        }

        /// <summary>
        /// Yaw (degrees) of the direction a detected sign faces.
        /// AR Foundation puts a tracked image in its local XZ plane: +Y is the image normal, +Z the image's top edge.
        /// Wall sign → use the normal. Sign lying flat (floor/table) → use the image's top edge.
        /// </summary>
        public static float FacingYaw(Vector3 normal, Vector3 imageTop)
        {
            Vector3 f = Mathf.Abs(normal.y) > 0.7f ? imageTop : normal;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            f.Normalize();
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        public void Process(string markerName, Vector3 worldPos, Vector3 normal, Vector3 imageTop)
        {
            if (data == null || string.IsNullOrEmpty(markerName)) return;
            float worldYaw = FacingYaw(normal, imageTop);

            if (markerName == data.startMarkerName)
            {
                AnchorTo(data.startMarker, worldPos, worldYaw, markerName);
                return;
            }

            var st = data.FindByMarker(markerName);
            if (st == null) return;
            bool close = cam == null || Vector3.Distance(cam.transform.position, worldPos) < maxReanchorDistance;

            if (!IsAnchored)
            {
                // You can start the tour from any station whose sign has been measured.
                if (st.marker.surveyed && close) AnchorTo(st.marker, worldPos, worldYaw, markerName);
                return;
            }

            if (isSetupMode() || !st.marker.surveyed)
            {
                if (close) Survey(st, worldPos, worldYaw);
                return;
            }

            if (close) AnchorTo(st.marker, worldPos, worldYaw, markerName);
        }

        void AnchorTo(MarkerPose pose, Vector3 worldPos, float worldYaw, string markerName)
        {
            if (IsAnchored && closestName != null && closestName != markerName) return;
            var rot = Quaternion.Euler(0f, worldYaw - pose.yaw, 0f);
            targetRot = rot;
            targetPos = worldPos - rot * pose.Position;
            bool first = !IsAnchored;
            IsAnchored = true;
            LastAnchorMarker = markerName;
            if (first) snapNext = true;
            if (first || Time.time - lastAnchoredEvent > 4f)
            {
                lastAnchoredEvent = Time.time;
                Anchored?.Invoke(markerName);
            }
        }

        void Survey(Station st, Vector3 worldPos, float worldYaw)
        {
            var inv = Quaternion.Inverse(targetRot);
            st.marker.Position = inv * (worldPos - targetPos);
            st.marker.yaw = Mathf.DeltaAngle(0f, worldYaw - targetRot.eulerAngles.y);
            st.marker.surveyed = true;
            if (!lastSurveyEvent.TryGetValue(st.id, out var t) || Time.time - t > 4f)
            {
                lastSurveyEvent[st.id] = Time.time;
                StationSurveyed?.Invoke(st);
            }
        }

        public Vector3 LabToWorld(Vector3 lab) => LabRoot.TransformPoint(lab);
        public Vector3 WorldToLab(Vector3 world) => LabRoot.InverseTransformPoint(world);
        public Vector3 CameraLab => cam != null ? WorldToLab(cam.transform.position) : Vector3.zero;

        /// <summary>Editor/testing: pretend the START sign is 1.5 m in front of the camera, facing it.</summary>
        public void SimulateStartScan()
        {
            if (cam == null) return;
            var fwd = cam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            var pos = cam.transform.position + fwd * 1.5f;
            snapNext = true;
            closestName = null;
            Process(data.startMarkerName, pos, -fwd, Vector3.up);
        }
    }
}
