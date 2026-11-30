using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace LabTour
{
    /// <summary>
    /// Mapping the lab by hand, with a dot in the middle of the screen: scan START → set the floor → signs → tables →
    /// path → check. Only what the user places is recorded. Saves as it goes.
    /// </summary>
    public class LabSetup
    {
        public enum Step { Scan, Floor, Signs, Cabinet, Tables, Path, Check, More }

        public Step Current { get; private set; }
        public readonly LabMapper Mapper;
        public readonly SetupAim Aim;
        public TourData Data => data;
        public LabAnchoring Anchor => anchor;
        public NavGraph Graph => graph;

        // Table being marked.
        public Geo.Shape? Shape { get; private set; }
        public readonly List<Vector2> Corners = new List<Vector2>();
        float tableHeight;

        // What the 3D view and map draw on top of the saved map.
        public readonly List<Vector2> Preview = new List<Vector2>();
        public float PreviewHeight => Corners.Count > 0 ? tableHeight : Aim.Point.y;
        public bool PreviewClosed { get; private set; }

        readonly TourData data;
        readonly LabAnchoring anchor;
        readonly NavGraph graph;
        readonly ARPlaneManager planes;
        readonly System.Action<string, float, Color?> toast;
        readonly System.Action tick;

        string original;        // layout when setup was opened, for "discard"
        float originalStartY;
        bool hadSaved, dirty;
        float saveTimer;
        Step before = Step.Signs;   // where "Back" / realigning returns to

        public LabSetup(TourData d, LabAnchoring a, NavGraph g, Camera cam, System.Action<string, float, Color?> toast, System.Action tick)
        {
            data = d;
            anchor = a;
            graph = g;
            this.toast = toast;
            this.tick = tick;
            planes = cam != null ? cam.transform.root.GetComponentInChildren<ARPlaneManager>(true) : null;
            Mapper = new LabMapper(d);
            Mapper.Changed += MapChanged;
            Aim = new SetupAim(cam, a);
        }

        void MapChanged()
        {
            dirty = true;
            graph.Rebuild(data);
        }

        void Say(string msg, float s = 2.2f, Color? c = null) => toast(msg, s, c);

        public static bool Tracking => Application.isEditor || ARSession.state == ARSessionState.SessionTracking;

        public bool UsesDot => Current == Step.Floor || Current == Step.Cabinet || Current == Step.Path ||
                               (Current == Step.Tables && Shape.HasValue) || (Current == Step.Tables && data.tables.Count > 0);

        // ───────────── open / close ─────────────

        public void Begin()
        {
            original = TourDataStore.LayoutJson(data);
            originalStartY = data.startMarker.y;
            hadSaved = File.Exists(TourDataStore.SavedLayoutPath);
            dirty = false;
            Shape = null;
            Corners.Clear();
            Mapper.Reset();
            anchor.KeepHeading = anchor.IsAnchored;
            before = Step.Signs;
            // Map from a fresh look at START, so nothing is measured against a stale or rough alignment.
            anchor.KeepHeading = false;
            anchor.ResetAnchor();
            Current = Step.Scan;
            if (planes != null)
            {
                planes.planePrefab = null;   // sense surfaces, but don't draw them
                planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;
                planes.enabled = true;
            }
        }

        public void End()
        {
            Shape = null;
            Corners.Clear();
            Preview.Clear();
            anchor.CancelRerecord();
            anchor.KeepHeading = false;
            if (planes != null) planes.enabled = false;
            SaveIfDirty();
        }

        public void SaveIfDirty()
        {
            if (!dirty) return;
            if (TourDataStore.Save(data)) dirty = false;
            else Say("Couldn't save the map on this device", 3f, UIKit.Danger);
        }

        public void Update(float dt)
        {
            if (Current == Step.Scan && anchor.IsAnchored)
            {
                anchor.KeepHeading = true;
                Current = data.floorSet ? before : Step.Floor;
            }

            switch (Current)
            {
                case Step.Floor: Aim.Update(SetupAim.Kind.Detect, null); break;
                case Step.Tables: Aim.Update(SetupAim.Kind.TableTop, Shape.HasValue && Corners.Count > 0 ? tableHeight : AimedTableHeight()); break;
                default: Aim.Update(SetupAim.Kind.Floor, null); break;
            }
            UpdatePreview();

            saveTimer -= dt;
            if (saveTimer <= 0f) { saveTimer = 8f; SaveIfDirty(); }
        }

        /// <summary>When picking a table to remove, aim at its own height.</summary>
        float? AimedTableHeight()
        {
            if (Shape.HasValue) return null;
            return data.tables.Count > 0 ? data.tables[data.tables.Count - 1].height : 0.74f;
        }

        void UpdatePreview()
        {
            Preview.Clear();
            PreviewClosed = false;
            if (Current != Step.Tables || !Shape.HasValue) return;
            var m = new List<Vector2>(Corners);
            if (Aim.Valid) m.Add(Geo.XZ(Aim.Point));
            Preview.AddRange(Geo.Outline(Shape.Value, m));
            int need = Geo.CornersNeeded(Shape.Value);
            PreviewClosed = need == 0 ? m.Count >= 3 : m.Count >= need;
        }

        public void Go(Step s)
        {
            tick();
            Shape = null;
            Corners.Clear();
            Current = s;
            if (s == Step.Signs || s == Step.Tables || s == Step.Path || s == Step.Check) before = s;
            if (s == Step.Path && Mapper.Selected == null && data.waypoints.Count == 0) Mapper.Select("start");
        }

        public void Back() => Go(before);

        // ───────────── floor ─────────────

        public void SetFloor()
        {
            if (!Aim.Valid) { Say(Aim.Problem ?? "Hold still…", 2f, UIKit.Danger); return; }
            tick();
            anchor.SetFloor(Aim.Point.y);
            MapChanged();
            Current = before;
            Say($"Floor set. START is {data.startMarker.y:0.00} m up.");
        }

        // ───────────── signs ─────────────

        public int RecordedCount
        {
            get { int n = 0; foreach (var s in data.stations) if (s.marker.surveyed) n++; return n; }
        }

        public void OnSurveyed(Station st)
        {
            MapChanged();
            int done = RecordedCount;
            if (st.hasCabinet)
            {
                Say("Cabinet sign recorded. Now set the cabinet's angle.", 3f);
                Shape = null;
                Corners.Clear();
                Current = Step.Cabinet;
                return;
            }
            Say(done == data.stations.Count ? "That was the last sign. All signs recorded!" : $"Recorded {st.title}  ·  {done} of {data.stations.Count}");
        }

        public void Rerecord(Station st)
        {
            tick();
            anchor.Rerecord(st.id);
            if (st.marker.surveyed) Say($"Scan the {st.title} sign to record it again", 3f, UIKit.Card3);
            else Say($"Scan the {st.title} sign to record it", 3f, UIKit.Card3);
        }

        /// <summary>
        /// The sign is tiny and at one end of a 3 m cabinet, so a small tilt would put the far lockers way off.
        /// Aiming at the cabinet's top-left corner pins the other end: its distance from the sign is known.
        /// </summary>
        public bool CabinetAngle(out float yaw)
        {
            yaw = 0f;
            var st = data.stations.Find(s => s.hasCabinet);
            if (st == null || !anchor.IsAnchored) return false;
            Vector2 o = Geo.XZ(anchor.CameraPoint), d = Geo.XZ(anchor.CameraForwardLab);
            if (d.sqrMagnitude < 1e-4f) return false;
            d.Normalize();
            Vector2 c = new Vector2(st.marker.x, st.marker.z);
            float r = data.cabinet.SignToLeftEdge;
            float b = Vector2.Dot(o - c, d), k = (o - c).sqrMagnitude - r * r, disc = b * b - k;
            if (disc < 0f) return false;
            float best = float.MaxValue;
            foreach (float t in new[] { -b - Mathf.Sqrt(disc), -b + Mathf.Sqrt(disc) })
            {
                if (t < 0.2f) continue;
                // The left edge is in the direction (-right) of someone facing the sign, i.e. lab +X of the sign's frame.
                var e = (o + d * t - c) / r;
                if (Mathf.Abs(Vector2.Dot(e, d)) < 0.4f) continue;   // seen almost straight on, the angle can't be read
                float y = Mathf.Atan2(-e.y, e.x) * Mathf.Rad2Deg;
                float off = Mathf.Abs(Mathf.DeltaAngle(y, st.marker.yaw));
                if (off < best) { best = off; yaw = y; }
            }
            return best < 25f;
        }

        public void SetCabinetAngle()
        {
            if (!CabinetAngle(out float yaw)) { Say("Stand in front of the cabinet's sign and put the dot on its top-left corner", 3f, UIKit.Danger); return; }
            tick();
            var st = data.stations.Find(s => s.hasCabinet);
            st.marker.yaw = Mathf.DeltaAngle(0f, yaw);
            MapChanged();
            Current = Step.Signs;
            before = Step.Signs;
            Say("Cabinet lined up");
        }

        // ───────────── tables ─────────────

        public void StartTable(Geo.Shape s)
        {
            tick();
            Shape = s;
            Corners.Clear();
        }

        public void AddCorner()
        {
            if (!Shape.HasValue) return;
            if (!Aim.Valid) { Say(Aim.Problem ?? "Hold still…", 1.8f, UIKit.Danger); return; }
            var c = Geo.XZ(Aim.Point);
            if (Corners.Count > 0 && Vector2.Distance(c, Corners[Corners.Count - 1]) < 0.08f)
            {
                Say("That's the same corner. Move the dot to the next one.", 2f, UIKit.Card3);
                return;
            }
            tick();
            if (Corners.Count == 0) tableHeight = Aim.Point.y;
            Corners.Add(c);
            int need = Geo.CornersNeeded(Shape.Value);
            if (need > 0 && Corners.Count >= need) FinishTable();
        }

        public void UndoCorner()
        {
            tick();
            if (Corners.Count > 0) Corners.RemoveAt(Corners.Count - 1);
            else Shape = null;
        }

        public void FinishTable()
        {
            if (!Shape.HasValue) return;
            var o = Geo.Outline(Shape.Value, Corners);
            if (!Geo.Valid(o))
            {
                if (Corners.Count > 0) Corners.RemoveAt(Corners.Count - 1);
                Say("Those corners don't make a table. Mark them in order around the edge.", 3f, UIKit.Danger);
                return;
            }
            tick();
            Mapper.AddTable(o, tableHeight);
            Corners.Clear();
            Shape = null;
            Say($"Table saved  ·  {data.tables.Count} so far");
        }

        public void CancelTable()
        {
            tick();
            Corners.Clear();
            Shape = null;
        }

        public TableShape AimedTable => Current == Step.Tables && !Shape.HasValue && anchor.IsAnchored && Aim.Problem != "Scan START first" ? Mapper.TableAt(Aim.Point) : null;

        public void DeleteTable()
        {
            var t = AimedTable;
            if (t == null) { Say("Put the dot on the table you want to remove", 2f, UIKit.Card3); return; }
            tick();
            Mapper.DeleteTable(t);
            Say("Table removed. Undo brings it back.", 2f, UIKit.Card3);
        }

        // ───────────── path ─────────────

        public string AimedMarker => Current == Step.Path && Aim.Valid ? Mapper.MarkerAt(Aim.Point) : null;
        public Vector3 AimSnapped => Current == Step.Path ? Mapper.SnapPoint(Aim.Point) : Aim.Point;

        /// <summary>The line a tap would draw, if any.</summary>
        public bool PendingLine(out Vector3 a, out Vector3 b)
        {
            a = b = default;
            if (Current != Step.Path || Mapper.Selected == null || !Mapper.Exists(Mapper.Selected)) return false;
            a = Mapper.Pos(Mapper.Selected);
            b = AimSnapped;
            return Aim.Problem == null || Aim.Problem == "Hold still…";
        }

        public void PlaceMarker()
        {
            if (!Aim.Valid) { Say(Aim.Problem ?? "Hold still…", 1.8f, UIKit.Danger); return; }
            if (AimedMarker != null && AimedMarker == Mapper.Selected) { Say("That's the marker you're on. Aim at the next spot.", 2f, UIKit.Card3); return; }
            if (PendingLine(out var a, out var b) && Geo.Blocked(a, b, data.tables))
            {
                Say("That line goes through a table. Add a marker at the corner first.", 3f, UIKit.Danger);
                return;
            }
            tick();
            Mapper.Place(Aim.Point);
        }

        public void ContinueFromAimed()
        {
            if (AimedMarker == null) { Say("Put the dot on a marker first", 2f, UIKit.Card3); return; }
            tick();
            Mapper.Select(AimedMarker);
        }

        public void DeleteAimed()
        {
            if (AimedMarker == null || AimedMarker == "start") { Say("Put the dot on the marker you want to delete", 2f, UIKit.Card3); return; }
            tick();
            Mapper.Delete(AimedMarker);
        }

        public void ConnectStation(Station st)
        {
            if (st == null) return;
            tick();
            Mapper.ConnectStation(st.id);
            Say($"This marker is now the stop for {st.title}");
        }

        public void Undo()
        {
            tick();
            if (!Mapper.Undo()) Say("Nothing to undo", 1.5f, UIKit.Card3);
        }

        // ───────────── check / more ─────────────

        public List<string> Problems()
        {
            var r = new List<string>();
            List<string> missing = new List<string>(), cutOff = new List<string>(), guessed = new List<string>();
            foreach (var s in data.stations)
            {
                if (!s.marker.surveyed) missing.Add(s.title);
                else if (!graph.Reachable(s.id)) cutOff.Add(s.title);
                else if (graph.IsGuess(s.id)) guessed.Add(s.title);
            }
            if (missing.Count > 0) r.Add("<b>Signs to scan:</b> " + string.Join(", ", missing));
            if (data.links.Count == 0) r.Add("<b>No path yet.</b> Place markers in the Path tab.");
            else if (cutOff.Count > 0) r.Add("<b>No route to:</b> " + string.Join(", ", cutOff));
            if (data.links.Count > 0 && guessed.Count > 0) r.Add("<b>No stop placed for:</b> " + string.Join(", ", guessed) + ". The app will guess.");
            if (graph.BlockedLinks > 0) r.Add($"<b>{graph.BlockedLinks} line{(graph.BlockedLinks > 1 ? "s go" : " goes")} through a table</b> (red) and won't be used.");
            return r;
        }

        public void SetFloorAgain()
        {
            tick();
            Current = Step.Floor;
        }

        public void RescanStart()
        {
            tick();
            anchor.KeepHeading = false;
            anchor.ResetAnchor();
            Current = Step.Scan;
        }

        public void ClearPath() { tick(); Mapper.ClearPath(); Back(); Say("Path cleared. Undo brings it back.", 3f, UIKit.Card3); }
        public void ClearTables() { tick(); Mapper.ClearTables(); Back(); Say("Tables cleared. Undo brings them back.", 3f, UIKit.Card3); }

        public void RerecordAll()
        {
            tick();
            foreach (var s in data.stations) anchor.Rerecord(s.id);
            Go(Step.Signs);
            Say("Scan every sign again", 3f, UIKit.Card3);
        }

        public void Discard()
        {
            tick();
            float y = data.startMarker.y;
            data.ApplyLayout(JsonUtility.FromJson<LayoutFile>(original));
            data.startMarker.y = originalStartY;
            anchor.ShiftFloor(y - originalStartY);
            Mapper.Reset();
            anchor.CancelRerecord();
            graph.Rebuild(data);
            dirty = false;
            if (hadSaved) TourDataStore.Save(data);
            else TourDataStore.DeleteSaved();
            Back();
            Say("Back to how the map was when you opened setup", 3f, UIKit.Card3);
        }

        public void Copy()
        {
            tick();
            SaveIfDirty();
            GUIUtility.systemCopyBuffer = TourDataStore.LayoutJson(data);
            Say("Map copied. Paste it into lab_layout.json in the project.", 4f);
        }
    }
}
