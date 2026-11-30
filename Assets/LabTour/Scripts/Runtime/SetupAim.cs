using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LabTour
{
    /// <summary>
    /// What the dot in the middle of the screen is pointing at. Tapping shakes the phone, so the recorded point is
    /// the average over the moment just BEFORE the tap.
    /// </summary>
    public class SetupAim
    {
        public enum Kind { Floor, TableTop, Detect }

        public const float MaxDistance = 3f;
        const float Window = 0.35f, IgnoreLast = 0.08f;

        public bool Valid { get; private set; }
        public Vector3 Point { get; private set; }     // lab space, steadied
        public string Problem { get; private set; }    // why it isn't valid
        public bool Estimated { get; private set; }    // height is a guess, not measured

        readonly Camera cam;
        readonly LabAnchoring anchor;
        readonly ARRaycastManager raycasts;
        readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();
        readonly List<(float t, Vector3 p)> recent = new List<(float, Vector3)>();
        Kind lastKind;
        float lastHeight;

        public SetupAim(Camera c, LabAnchoring a)
        {
            cam = c;
            anchor = a;
            raycasts = c != null ? c.transform.root.GetComponentInChildren<ARRaycastManager>(true) : null;
        }

        public Ray CenterRay => new Ray(cam.transform.position, cam.transform.forward);

        /// <param name="height">Table-top height to aim at; null = measure it.</param>
        public void Update(Kind kind, float? height)
        {
            float h = height ?? float.NaN;
            if (kind != lastKind || !h.Equals(lastHeight)) { recent.Clear(); lastKind = kind; lastHeight = h; }
            Valid = false;
            Estimated = false;
            Problem = null;
            if (cam == null || !anchor.IsAnchored) { Problem = "Scan START first"; return; }
            if (!LabSetup.Tracking) { recent.Clear(); Problem = "Camera lost its place. Move slowly and point it at the room."; return; }

            Vector3 p;
            if (kind == Kind.Floor) { if (!OnPlane(0f, out p)) { Problem = "Point the dot at the floor"; recent.Clear(); return; } }
            else if (kind == Kind.TableTop && height.HasValue) { if (!OnPlane(height.Value, out p)) { Problem = "Point the dot at the table top"; recent.Clear(); return; } }
            else if (!Detect(kind, out p)) { recent.Clear(); return; }

            float dist = Vector3.Distance(anchor.CameraPoint, p);
            if (dist > MaxDistance) { Problem = "Too far away. Step closer."; recent.Clear(); return; }

            recent.Add((Time.unscaledTime, p));
            while (recent.Count > 0 && Time.unscaledTime - recent[0].t > Window) recent.RemoveAt(0);

            // Average the steady part, leaving out the last moment (the tap itself).
            Vector3 sum = Vector3.zero;
            int n = 0;
            float spread = 0f;
            foreach (var r in recent)
                if (Time.unscaledTime - r.t >= IgnoreLast) { sum += r.p; n++; }
            if (n >= 2)
            {
                Point = sum / n;
                foreach (var r in recent) if (Time.unscaledTime - r.t >= IgnoreLast) spread = Mathf.Max(spread, Vector3.Distance(r.p, Point));
            }
            else { Point = p; spread = 1f; }
            if (spread > 0.04f) { Point = p; Problem = "Hold still…"; return; }
            Valid = true;
        }

        bool OnPlane(float labY, out Vector3 lab)
        {
            lab = default;
            var o = anchor.CameraPoint;
            var d = anchor.CameraForwardLab;
            if (d.y > -0.17f || o.y - labY < 0.1f) return false;   // flatter than ~10° isn't precise
            lab = o + d * ((labY - o.y) / d.y);
            return true;
        }

        /// <summary>Measures the surface under the dot (the phone's depth sensing finds its height).</summary>
        bool Detect(Kind kind, out Vector3 lab)
        {
            lab = default;
            bool floor = kind == Kind.Detect;
            if (raycasts != null && raycasts.enabled && raycasts.subsystem != null && raycasts.subsystem.running &&
                raycasts.Raycast(CenterRayScreen(), hits, TrackableType.PlaneWithinPolygon | TrackableType.PlaneEstimated))
            {
                foreach (var hit in hits)
                {
                    if (Vector3.Dot(hit.pose.up, Vector3.up) < 0.9f) continue;
                    var p = anchor.WorldToLab(hit.pose.position);
                    float below = anchor.CameraPoint.y - p.y;
                    if (floor ? below > 0.6f && below < 2.3f : p.y > 0.25f && p.y < 1.3f) { lab = p; return true; }
                }
            }
            if (Application.isEditor && OnPlane(floor ? 0f : 0.74f, out lab)) return true;
            if (!floor && OnPlane(0.74f, out lab)) { Estimated = true; return true; }
            Problem = floor ? "Point the dot at a clear patch of floor" : "Point the dot at the table top";
            return false;
        }

        Vector2 CenterRayScreen() => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
    }
}
