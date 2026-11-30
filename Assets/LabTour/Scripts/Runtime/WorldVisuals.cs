using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// Everything drawn in the room: a light column + floor ring at each station, floating name labels,
    /// the tappable locker overlay on the headset cabinet, and (setup mode) waypoint/route gizmos.
    /// </summary>
    public class WorldVisuals : MonoBehaviour
    {
        public string HighlightId;
        public bool LabelsVisible = true;
        public bool ShowLockers;
        public bool ShowGizmos;
        public bool HideStations;        // while mapping: keep the view clear
        public LabSetup Setup;           // while mapping: draw the map being made
        public string SelectedLocker;

        class StationVis
        {
            public Station st;
            public Transform root, beacon, ring, label;
            public Material beaconMat, ringMat;
        }

        class LockerVis
        {
            public int row, col;
            public string name;
            public Transform root;
            public Material mat;
            public Collider col_;
            public TextMeshPro text;
        }

        LabAnchoring anchor;
        TourData data;
        LabMaterials mats;
        Camera cam;
        readonly List<StationVis> stations = new List<StationVis>();
        readonly List<LockerVis> lockers = new List<LockerVis>();
        Transform cabinetRoot;
        Station cabinetStation;
        Transform gizmoRoot;

        public void Init(LabAnchoring labAnchor, TourData tourData, LabMaterials materials, Camera camera)
        {
            anchor = labAnchor;
            data = tourData;
            mats = materials;
            cam = camera;

            foreach (var st in data.stations) stations.Add(BuildStation(st));
            cabinetStation = data.stations.Find(s => s.hasCabinet);
            if (cabinetStation != null) BuildCabinet();

            gizmoRoot = new GameObject("Setup Gizmos").transform;
            gizmoRoot.SetParent(anchor.LabRoot, false);
        }

        StationVis BuildStation(Station st)
        {
            var v = new StationVis { st = st };
            v.root = new GameObject("Station " + st.id).transform;
            v.root.SetParent(anchor.LabRoot, false);

            v.beaconMat = mats.UniqueTransparent(new Color(1f, 0.77f, 0.15f, 0.3f));
            v.beacon = MeshUtil.Prim(PrimitiveType.Cylinder, v.root, new Vector3(0f, 1.1f, 0f), new Vector3(0.07f, 1.1f, 0.07f), v.beaconMat, default, "Light Column");

            v.ringMat = mats.UniqueTransparent(new Color(1f, 0.77f, 0.15f, 0.12f));
            v.ring = MeshUtil.Prim(PrimitiveType.Cylinder, v.root, new Vector3(0f, 0.01f, 0f), Vector3.one, v.ringMat, default, "Arrival Zone");

            v.label = new GameObject("Label").transform;
            v.label.SetParent(v.root, false);
            v.label.localPosition = new Vector3(0f, 2.35f, 0f);
            var bg = MeshUtil.Prim(PrimitiveType.Quad, v.label, new Vector3(0f, 0f, 0.01f), new Vector3(1.5f, 0.3f, 1f),
                mats.UniqueTransparent(new Color(0.07f, 0.08f, 0.1f, 0.78f)), default, "Label Background");
            bg.localRotation = Quaternion.identity;
            var tmp = new GameObject("Text").AddComponent<TextMeshPro>();
            tmp.transform.SetParent(v.label, false);
            tmp.rectTransform.sizeDelta = new Vector2(1.4f, 0.26f);
            tmp.text = st.title;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.6f;
            tmp.fontSizeMax = 1.5f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            return v;
        }

        void BuildCabinet()
        {
            var cab = data.cabinet;
            cabinetRoot = new GameObject("Headset Cabinet Overlay").transform;
            cabinetRoot.SetParent(anchor.LabRoot, false);
            float w = cab.lockerWidthIn * Cabinet.Inch, h = cab.lockerHeightIn * Cabinet.Inch;
            for (int r = 0; r < cab.rows; r++)
                for (int c = 0; c < cab.cols; c++)
                {
                    var lv = new LockerVis { row = r, col = c, name = Cabinet.Name(r, c) };
                    lv.root = new GameObject("Locker " + lv.name).transform;
                    lv.root.SetParent(cabinetRoot, false);
                    lv.mat = mats.UniqueTransparent(new Color(1f, 0.77f, 0.15f, 0.16f));
                    var quad = MeshUtil.Prim(PrimitiveType.Quad, lv.root, Vector3.zero, new Vector3(w * 0.97f, h * 0.94f, 1f), lv.mat, default, "Door", keepCollider: true);
                    lv.col_ = quad.GetComponent<Collider>();

                    var locker = cab.Find(r, c);
                    var hs = locker != null ? cab.FindHeadset(locker.headsetId) : null;
                    lv.text = new GameObject("Text").AddComponent<TextMeshPro>();
                    lv.text.transform.SetParent(lv.root, false);
                    lv.text.transform.localPosition = new Vector3(0f, 0f, -0.004f);
                    lv.text.rectTransform.sizeDelta = new Vector2(w * 0.9f, h * 0.85f);
                    lv.text.fontSize = 0.55f;
                    lv.text.alignment = TextAlignmentOptions.Center;
                    lv.text.textWrappingMode = TextWrappingModes.Normal;
                    lv.text.color = Color.white;
                    lv.text.text = $"<b>{lv.name}</b>\n<size=80%>{(hs != null ? (string.IsNullOrEmpty(hs.shortName) ? hs.name : hs.shortName) : "—")}</size>";
                    lockers.Add(lv);
                }
            cabinetRoot.gameObject.SetActive(false);
        }

        public bool TryGetLocker(Collider c, out int row, out int col)
        {
            foreach (var l in lockers)
                if (l.col_ == c) { row = l.row; col = l.col; return true; }
            row = col = -1;
            return false;
        }

        void LateUpdate()
        {
            bool anchored = anchor != null && anchor.IsAnchored;
            if (anchor.LabRoot.gameObject.activeSelf != anchored) anchor.LabRoot.gameObject.SetActive(anchored);
            if (!anchored) return;

            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);

            foreach (var v in stations)
            {
                bool visible = !HideStations;
                if (v.root.gameObject.activeSelf != visible) v.root.gameObject.SetActive(visible);
                if (!visible) continue;
                bool hi = HighlightId == v.st.id;
                bool none = string.IsNullOrEmpty(HighlightId);
                v.root.localPosition = v.st.Center;
                float d = v.st.arriveRadius * 2f;
                v.ring.localScale = new Vector3(d, 0.002f, d);
                v.beacon.gameObject.SetActive(hi || none);
                LabMaterials.SetColor(v.beaconMat, new Color(1f, 0.77f, 0.15f, hi ? 0.25f + 0.25f * pulse : 0.18f));
                LabMaterials.SetColor(v.ringMat, new Color(1f, 0.77f, 0.15f, hi ? 0.16f + 0.08f * pulse : 0.07f));

                float dist = Vector3.Distance(camPos, v.label.position);
                bool showLabel = LabelsVisible && (hi || none || dist < 6f);
                if (v.label.gameObject.activeSelf != showLabel) v.label.gameObject.SetActive(showLabel);
                if (showLabel && cam != null)
                {
                    var look = v.label.position - camPos;
                    look.y = 0f;
                    if (look.sqrMagnitude > 1e-4f) v.label.rotation = Quaternion.LookRotation(look, Vector3.up);
                    float s = Mathf.Clamp(dist / 4f, 0.6f, 2.2f);   // stays readable from far away
                    v.label.localScale = Vector3.one * s;
                }
            }

            if (cabinetRoot != null)
            {
                bool show = ShowLockers || (Setup != null && Setup.Current == LabSetup.Step.Cabinet);
                if (cabinetRoot.gameObject.activeSelf != show) cabinetRoot.gameObject.SetActive(show);
                if (show)
                {
                    var pose = cabinetStation.marker;
                    if (Setup != null && Setup.Current == LabSetup.Step.Cabinet && Setup.CabinetAngle(out float aimed))
                    {
                        pose = pose.Clone();   // live preview of the angle being set
                        pose.yaw = aimed;
                    }
                    var outward = pose.Facing;
                    var rot = Quaternion.LookRotation(-outward, Vector3.up); // quads/text face out of the cabinet
                    foreach (var l in lockers)
                    {
                        l.root.localPosition = pose.LocalToLab(data.cabinet.LockerCenterFromMarker(l.row, l.col) + new Vector3(0f, 0f, 0.012f));
                        l.root.localRotation = rot;
                        bool sel = l.name == SelectedLocker;
                        LabMaterials.SetColor(l.mat, sel ? new Color(1f, 0.77f, 0.15f, 0.55f + 0.2f * pulse) : new Color(1f, 0.77f, 0.15f, 0.16f));
                    }
                }
            }

            UpdateGizmos();
        }

        // ───────────── setup: the map drawn in the room ─────────────

        readonly List<Transform> discs = new List<Transform>();
        readonly List<Material> discMats = new List<Material>();
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        readonly List<Material> lineMats = new List<Material>();
        int usedDiscs, usedLines;

        static readonly Color PathColor = new Color(1f, 0.77f, 0.15f, 0.95f);
        static readonly Color TableColor = new Color(0.35f, 0.75f, 1f, 0.95f);
        static readonly Color BadColor = new Color(1f, 0.25f, 0.2f, 0.95f);

        void Disc(Vector3 lab, float radius, Color c)
        {
            if (usedDiscs == discs.Count)
            {
                var m = mats.UniqueTransparent(c);
                discMats.Add(m);
                discs.Add(MeshUtil.Prim(PrimitiveType.Cylinder, gizmoRoot, Vector3.zero, Vector3.one, m, default, "Marker"));
            }
            var d = discs[usedDiscs];
            d.gameObject.SetActive(true);
            d.localPosition = lab;
            d.localScale = new Vector3(radius * 2f, 0.002f, radius * 2f);
            LabMaterials.SetColor(discMats[usedDiscs++], c);
        }

        void Line(Vector3 a, Vector3 b, float width, Color c)
        {
            if (usedLines == lines.Count)
            {
                var lr = new GameObject("Line").AddComponent<LineRenderer>();
                lr.transform.SetParent(gizmoRoot, false);
                lr.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // lie flat
                lr.alignment = LineAlignment.TransformZ;
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var m = mats.UniqueTransparent(c);
                lr.sharedMaterial = m;
                lineMats.Add(m);
                lines.Add(lr);
            }
            var l = lines[usedLines];
            l.gameObject.SetActive(true);
            l.widthMultiplier = width;
            var inv = Quaternion.Inverse(l.transform.localRotation);
            l.SetPosition(0, inv * a);
            l.SetPosition(1, inv * b);
            LabMaterials.SetColor(lineMats[usedLines++], c);
        }

        void Loop(List<Vector2> o, float y, bool close, Color c)
        {
            for (int i = 0; i < (close ? o.Count : o.Count - 1); i++)
                Line(Geo.Floor(o[i], y), Geo.Floor(o[(i + 1) % o.Count], y), 0.012f, c);
        }

        void UpdateGizmos()
        {
            bool on = ShowGizmos && Setup != null;
            gizmoRoot.gameObject.SetActive(on);
            if (!on) return;
            usedDiscs = usedLines = 0;

            var map = Setup.Mapper;
            foreach (var l in data.links)
            {
                if (!map.Exists(l.a) || !map.Exists(l.b)) continue;
                Vector3 a = map.Pos(l.a), b = map.Pos(l.b);
                bool place = l.b == "start" || l.a == "start" || data.Find(l.a) != null || data.Find(l.b) != null;
                Line(a + Vector3.up * 0.01f, b + Vector3.up * 0.01f, 0.03f, Geo.Blocked(a, b, data.tables, place) ? BadColor : PathColor);
            }
            foreach (var w in data.waypoints)
                Disc(w.Position + Vector3.up * 0.012f, w.id == map.Selected ? 0.07f : 0.045f, w.id == map.Selected ? Color.white : PathColor);

            foreach (var t in data.tables)
            {
                Loop(t.corners, t.height + 0.005f, true, t == Setup.AimedTable ? BadColor : TableColor);
                foreach (var c in t.corners) Disc(Geo.Floor(c, t.height + 0.005f), 0.015f, TableColor);
            }

            // Being placed right now.
            float py = Setup.PreviewHeight + 0.006f;
            if (Setup.Preview.Count > 1) Loop(Setup.Preview, py, Setup.PreviewClosed, Color.white);
            foreach (var c in Setup.Corners) Disc(Geo.Floor(c, py), 0.02f, Color.white);

            if (Setup.PendingLine(out var pa, out var pb))
                Line(pa + Vector3.up * 0.014f, pb + Vector3.up * 0.014f, 0.02f, Geo.Blocked(pa, pb, data.tables) ? BadColor : new Color(1f, 1f, 1f, 0.8f));

            // Where a tap would land.
            // (Nothing on tables: it would hide the corner. The dot itself turns green.)
            if (Setup.Aim.Valid && Setup.Current == LabSetup.Step.Path)
                Disc(Setup.AimSnapped + Vector3.up * 0.002f, 0.035f, new Color(0.35f, 0.92f, 0.55f, 0.55f));

            for (int i = usedDiscs; i < discs.Count; i++) if (discs[i].gameObject.activeSelf) discs[i].gameObject.SetActive(false);
            for (int i = usedLines; i < lines.Count; i++) if (lines[i].gameObject.activeSelf) lines[i].gameObject.SetActive(false);
        }
    }
}
