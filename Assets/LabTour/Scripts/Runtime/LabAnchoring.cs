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
    ///  • Station sign (not measured yet, or marked for re-recording) → records where that sign really is.
    /// Everything lab-relative lives under <see cref="LabRoot"/>.
    /// </summary>
    public class LabAnchoring : MonoBehaviour
    {
        public Transform LabRoot { get; private set; }
        public bool IsAnchored { get; private set; }
        public string LastAnchorMarker { get; private set; }

        public event Action<string> Anchored;          // marker name
        public event Action<Station> StationSurveyed;

        // Distances scale with the printed size: a small sign can only be measured well from close up.
        float maxReanchorDistance = 3.5f;
        float maxSurveyDistance = 2.2f;
        const float SurveySeconds = 1.5f;
        const int SurveySamples = 12;
        const int ReadySamples = 6;

        /// <summary>Setup measures the room, so it must not be re-rotated half way: later scans only correct position.</summary>
        public bool KeepHeading;

        /// <summary>A sign seen this session: its averaged pose in the phone's world.</summary>
        class Sighting
        {
            public Vector3 pos, lab;
            public Vector2 dir;
            public int n;
            public float last;
            public bool Ready => n >= ReadySamples;
            public float Yaw => Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        }
        readonly Dictionary<string, Sighting> sightings = new Dictionary<string, Sighting>();

        /// <summary>The sign being recorded right now (null = none) and how far along it is, 0–1.</summary>
        public Station Surveying { get; private set; }
        public float SurveyProgress { get; private set; }
        public bool SurveyTooFar { get; private set; }
        readonly HashSet<string> rerecord = new HashSet<string>();
        Vector3 sumPos, firstPos;
        Vector2 sumDir;
        int sampleCount;
        float surveyStart, lastSample = -999f;

        ARTrackedImageManager imageManager;
        Camera cam;
        TourData data;

        Vector3 targetPos;
        Quaternion targetRot = Quaternion.identity;
        bool snapNext = true;
        float lastAnchoredEvent = -999f;
        string closestName;   // null = no restriction (e.g. simulated scans)

        public void Init(TourData tourData, ARTrackedImageManager manager, Camera camera)
        {
            data = tourData;
            imageManager = manager;
            cam = camera;
            maxReanchorDistance = Mathf.Clamp(tourData.markerSizeMeters * 28f, 0.8f, 3.5f);
            maxSurveyDistance = Mathf.Clamp(tourData.markerSizeMeters * 20f, 0.6f, 2.2f);
            LabRoot = new GameObject("Lab Root (lab space)").transform;
        }

        public void ResetAnchor()
        {
            IsAnchored = false;
            snapNext = true;
            sightings.Clear();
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

            if (Surveying != null && Time.time - lastSample > 1.2f) { Surveying = null; SurveyProgress = 0f; }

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

        /// <summary>Last sign read by the camera, for on-screen feedback.</summary>
        public string LastSeen { get; private set; }
        public float LastSeenTime { get; private set; } = -999f;
        public bool LastSeenTooFar { get; private set; }

        public float DistanceTo(Vector3 world) => cam != null ? Vector3.Distance(cam.transform.position, world) : 0f;

        /// <summary>A QR code was read.</summary>
        public void Seen(string markerName, Vector3 worldPos, Vector3 normal, Vector3 top)
        {
            closestName = null;   // the scanner already picked the closest
            LastSeen = markerName;
            LastSeenTime = Time.time;
            LastSeenTooFar = DistanceTo(worldPos) > maxReanchorDistance;
            Process(markerName, worldPos, normal, top);
        }

        public bool SeenRecently => Time.time - LastSeenTime < 1.2f;

        /// <summary>What to tell someone who's trying to scan.</summary>
        public string ScanHint()
        {
            if (!SeenRecently) return "Hold the phone about a foot from the code.";
            var st = data.FindByMarker(LastSeen);
            string n = LastSeen == data.startMarkerName ? "START" : st != null ? st.title : LastSeen;
            if (LastSeenTooFar) return $"Found {n}. Move closer.";
            if (!IsAnchored && st != null && !st.marker.surveyed) return $"That's {n}. Scan START first.";
            return $"Found {n}. Hold steady…";
        }

        public void Process(string markerName, Vector3 worldPos, Vector3 normal, Vector3 imageTop, bool certain = false)
        {
            if (data == null || string.IsNullOrEmpty(markerName)) return;
            float worldYaw = FacingYaw(normal, imageTop);
            bool close = cam == null || Vector3.Distance(cam.transform.position, worldPos) < maxReanchorDistance;

            if (markerName == data.startMarkerName)
            {
                if (close) AnchorTo(data.startMarker, worldPos, worldYaw, markerName, certain);
                return;
            }

            var st = data.FindByMarker(markerName);
            if (st == null) return;

            if (!IsAnchored)
            {
                // You can start the tour from any station whose sign has been measured.
                if (st.marker.surveyed && close) AnchorTo(st.marker, worldPos, worldYaw, markerName, certain);
                return;
            }

            if (NeedsRecording(st))
            {
                if (closestName == null || closestName == markerName) Survey(st, worldPos, worldYaw);
                return;
            }

            if (close) AnchorTo(st.marker, worldPos, worldYaw, markerName, certain);
        }

        /// <summary>Averages what the camera sees, so one jittery frame can't move the lab.</summary>
        Sighting Observe(string name, Vector3 pos, float yaw, bool certain)
        {
            if (!sightings.TryGetValue(name, out var s)) sightings[name] = s = new Sighting();
            if (Time.time - s.last > 1.2f || Vector3.Distance(s.pos, pos) > 0.12f) s.n = 0;
            s.last = Time.time;
            s.n = certain ? ReadySamples : s.n + 1;
            float k = certain ? 1f : 1f / Mathf.Min(s.n, 40);
            var d = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
            s.pos = Vector3.Lerp(s.pos, pos, k);
            s.dir = Vector2.Lerp(s.dir, d, k);
            return s;
        }

        void AnchorTo(MarkerPose pose, Vector3 worldPos, float worldYaw, string markerName, bool certain)
        {
            if (IsAnchored && closestName != null && closestName != markerName) return;
            var seen = Observe(markerName, worldPos, worldYaw, certain);
            if (!seen.Ready) return;
            seen.lab = pose.Position;

            if (!(IsAnchored && KeepHeading))
                targetRot = Quaternion.Euler(0f, TwoSignYaw(seen) ?? seen.Yaw - pose.yaw, 0f);
            targetPos = seen.pos - targetRot * pose.Position;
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

        /// <summary>
        /// Heading from two different signs. The line between two signs meters apart is far more accurate than
        /// the tilt of one small sign, so it's used as soon as a second sign has been scanned.
        /// </summary>
        float? TwoSignYaw(Sighting now)
        {
            Sighting best = null;
            float far = 1.5f;
            foreach (var s in sightings.Values)
            {
                if (s == now || !s.Ready || s.lab == Vector3.zero || Time.time - s.last > 240f) continue;
                float d = NavGraph.FlatDist(s.lab, now.lab);
                float w = NavGraph.FlatDist(s.pos, now.pos);
                if (d > far && Mathf.Abs(d - w) < 0.15f + 0.04f * d) { far = d; best = s; }
            }
            if (best == null) return null;
            Vector3 dw = now.pos - best.pos, dl = now.lab - best.lab;
            return Mathf.DeltaAngle(Mathf.Atan2(dl.x, dl.z) * Mathf.Rad2Deg, Mathf.Atan2(dw.x, dw.z) * Mathf.Rad2Deg);
        }

        public Vector3 CameraPoint => CameraLab;

        /// <summary>Raise the lab frame by this much.</summary>
        public void ShiftFloor(float dy)
        {
            targetPos.y += dy;
            snapNext = true;
            sightings.Clear();
        }

        /// <summary>The real floor is at this lab height: make it lab zero (nothing else moves in the room).</summary>
        public void SetFloor(float labY)
        {
            data.startMarker.y -= labY;
            foreach (var s in data.stations) if (s.marker.surveyed) s.marker.y -= labY;
            foreach (var t in data.tables) t.height -= labY;
            data.floorSet = true;
            ShiftFloor(labY);
        }

        public bool NeedsRecording(Station st) => !st.marker.surveyed || rerecord.Contains(st.id);

        /// <summary>The next good look at this station's sign replaces its recorded position.</summary>
        public void Rerecord(string stationId) => rerecord.Add(stationId);
        public void CancelRerecord() => rerecord.Clear();

        void Survey(Station st, Vector3 worldPos, float worldYaw)
        {
            SurveyTooFar = cam != null && Vector3.Distance(cam.transform.position, worldPos) > maxSurveyDistance;
            var inv = Quaternion.Inverse(targetRot);
            var pos = inv * (worldPos - targetPos);
            float yaw = (worldYaw - targetRot.eulerAngles.y) * Mathf.Deg2Rad;

            // Start over if we looked away, switched signs, got too far, or the estimate moved.
            if (Surveying != st || Time.time - lastSample > 1.2f || SurveyTooFar || Vector3.Distance(pos, firstPos) > 0.05f)
            {
                Surveying = st;
                sampleCount = 0;
                sumPos = Vector3.zero;
                sumDir = Vector2.zero;
                firstPos = pos;
                surveyStart = Time.time;
            }
            lastSample = Time.time;
            sampleCount++;
            sumPos += pos;
            sumDir += new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            SurveyProgress = SurveyTooFar ? 0f : Mathf.Min((Time.time - surveyStart) / SurveySeconds, sampleCount / (float)SurveySamples);
            if (SurveyProgress < 1f) return;

            st.marker.Position = sumPos / sampleCount;
            st.marker.yaw = Mathf.Atan2(sumDir.x, sumDir.y) * Mathf.Rad2Deg;
            st.marker.surveyed = true;
            rerecord.Remove(st.id);
            sightings.Remove(st.markerName);
            Surveying = null;
            SurveyProgress = 0f;
            StationSurveyed?.Invoke(st);
        }

        public Vector3 LabToWorld(Vector3 lab) => LabRoot.TransformPoint(lab);
        public Vector3 WorldToLab(Vector3 world) => LabRoot.InverseTransformPoint(world);
        public Vector3 CameraForwardLab => cam != null ? LabRoot.InverseTransformDirection(cam.transform.forward) : Vector3.forward;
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
            Process(data.startMarkerName, pos, -fwd, Vector3.up, true);
        }
    }
}
