using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;

namespace LabTour
{
    /// <summary>
    /// The tour's brain. Scene setup is done by the menu item  Lab Tour ▸ Build Lab Tour Scene.
    ///
    /// Flow:  Scan START sign → choose Guided / Build-my-own → walk with arrow + floor trail →
    ///        arrive (chime + haptic) → opaque info card with animation → next stop → done.
    /// Setup mode: walk the lab once to record real sign positions and aisle waypoints.
    /// </summary>
    public class LabTourApp : MonoBehaviour
    {
        [Header("Filled in by Lab Tour ▸ Build Lab Tour Scene")]
        public ARTrackedImageManager imageManager;
        public Camera arCamera;
        public Material litMaterial;
        public Material transparentMaterial;

        [Header("Behaviour")]
        [Tooltip("Seconds between the arrival chime and the info card opening.")]
        public float cardDelay = 0.8f;
        [Tooltip("How far (m) you must walk back out of a station's zone before it can trigger again.")]
        public float leaveHysteresis = 1.0f;

        public enum Mode { Scan, Choose, Pick, Tour, Roam, Complete }

        public TourData Data { get; private set; }
        public Mode State { get; private set; }
        public bool SetupMode { get; private set; }
        public IReadOnlyList<string> TourIds => tour;
        public int PickedCount => picked.Count;

        LabAnchoring anchor;
        readonly NavGraph graph = new NavGraph();
        Wayfinder way;
        WorldVisuals world;
        AudioFx fx;
        DemoStage demo;
        TourUI ui;
        Camera cam;

        readonly List<string> tour = new List<string>();
        readonly HashSet<string> visited = new HashSet<string>();
        readonly HashSet<string> picked = new HashSet<string>();
        int stopIndex;
        bool arrived;
        string arrivedAt;            // station id whose zone we're inside
        float cardTimer = -1f;
        float replanTimer;
        Station cardStation;

        // Setup mode bookkeeping.
        string lastNode;
        readonly List<string> droppedWaypoints = new List<string>();
        float setupStatusTimer;

        // ───────────────────────────────── lifecycle ─────────────────────────────────

        void Start()
        {
            Application.targetFrameRate = 60;

            // Landscape first, but let the phone rotate into portrait too (never upside-down portrait:
            // iPhones with a notch / Dynamic Island don't support it).
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.orientation = ScreenOrientation.AutoRotation;

            cam = arCamera != null ? arCamera : Camera.main;
            DisableUnusedXRInteraction();
            if (cam != null) cam.cullingMask &= ~(1 << DemoStage.Layer);

            Data = TourDataStore.Load();
            var mats = new LabMaterials(litMaterial, transparentMaterial);

            anchor = gameObject.AddComponent<LabAnchoring>();
            anchor.Init(Data, imageManager, cam, () => SetupMode);
            anchor.Anchored += OnAnchored;
            anchor.StationSurveyed += OnSurveyed;
            graph.Rebuild(Data);

            world = gameObject.AddComponent<WorldVisuals>();
            world.Init(anchor, Data, mats, cam);
            way = gameObject.AddComponent<Wayfinder>();
            way.Init(anchor, cam, mats);
            fx = gameObject.AddComponent<AudioFx>();
            fx.Init(cam);
            demo = new GameObject("Demo Stage").AddComponent<DemoStage>();
            demo.Init(mats);
            ui = gameObject.AddComponent<TourUI>();
            ui.Init(this);

            if (Application.isEditor && cam != null && cam.GetComponent<EditorFlyCamera>() == null)
                cam.gameObject.AddComponent<EditorFlyCamera>();

            GoScan();

            if (imageManager == null)
                ui.Toast("No image tracking found. In Unity, run Lab Tour > Build Lab Tour Scene.", 8f, UIKit.Danger);
            else if (imageManager.referenceLibrary == null)
                ui.Toast("Marker library missing. In Unity, run Lab Tour > Build Lab Tour Scene again.", 8f, UIKit.Danger);
        }

        /// <summary>
        /// The AR rig prefab from the XR Interaction Toolkit sample ships a touch-driven "Screen Space Ray Interactor"
        /// (plus plane visuals) for placing objects. The tour doesn't use it, and it competes with the UI for
        /// every finger on the screen, so switch it off.
        /// </summary>
        void DisableUnusedXRInteraction()
        {
            if (cam == null) return;
            var rig = cam.transform.root;
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Screen Space Ray Interactor"))
                    t.gameObject.SetActive(false);
            foreach (var pm in rig.GetComponentsInChildren<ARPlaneManager>(true))
                pm.enabled = false;
        }

        void Update()
        {
            if (anchor == null) return;
            UpdateTourOrRoam();
            HandleTaps();
            if (SetupMode)
            {
                setupStatusTimer -= Time.deltaTime;
                if (setupStatusTimer <= 0f) { setupStatusTimer = 0.4f; ui.SetSetupStatus(BuildSetupStatus()); }
            }
            world.ShowGizmos = SetupMode && anchor.IsAnchored;
        }

        // ─────────────────────────────── anchoring events ───────────────────────────────

        void OnAnchored(string markerName)
        {
            fx.Click();
            if (SetupMode)
            {
                if (lastNode == null) lastNode = "start";
                ui.ShowNone();
                ui.ShowSetup(true);
                ui.Toast(markerName == Data.startMarkerName ? "Found the START sign. Now scan each station's sign." : "Realigned", 2.6f);
                return;
            }
            if (State == Mode.Scan)
            {
                fx.Success();
                GoChoose();
                return;
            }
            // Only mention re-alignment while walking; on the menus it would just repeat every few seconds
            // while the sign is in view and cover the menu text.
            if (State != Mode.Tour && State != Mode.Roam) return;
            var st = Data.FindByMarker(markerName);
            ui.Toast(st != null ? $"Fine-tuned alignment at {st.title}" : "Realigned with the START sign", 2f, UIKit.Card3);
        }

        void OnSurveyed(Station st)
        {
            graph.Rebuild(Data);
            if (SetupMode)
            {
                if (lastNode != null && lastNode != st.id) AddLink(lastNode, st.id);
                lastNode = st.id;
                ui.Toast($"Recorded {st.title}", 2.2f);
                fx.Click();
            }
            else
            {
                TourDataStore.Save(Data);   // remember it for next time
                ui.Toast($"Learned where {st.title} is", 2.2f, UIKit.Card3);
            }
        }

        // ───────────────────────────────── navigation ─────────────────────────────────

        public void GoScan()
        {
            State = Mode.Scan;
            way.Active = false;
            world.HighlightId = null;
            fx.SetBeacon(null);
            ui.ShowScan(SetupMode);
        }

        public void RescanStart()
        {
            anchor.ResetAnchor();
            GoScan();
        }

        public void SimulateStart() => anchor.SimulateStartScan();

        public void GoChoose()
        {
            CloseCardInternal();
            State = Mode.Choose;
            way.Active = false;
            world.HighlightId = null;
            fx.SetBeacon(null);
            ui.ShowChoose();
        }

        public void GoPick()
        {
            State = Mode.Pick;
            ui.ShowPicker();
        }

        public bool IsPicked(string id) => picked.Contains(id);

        public void TogglePick(string id)
        {
            fx.Click();
            if (!picked.Remove(id)) picked.Add(id);
            ui.RefreshPicker();
        }

        public void SelectAll()
        {
            fx.Click();
            if (picked.Count == Data.stations.Count) picked.Clear();
            else foreach (var s in Data.stations) picked.Add(s.id);
            ui.RefreshPicker();
        }

        public void StartGuided()
        {
            var ids = new List<string>();
            foreach (var id in Data.guidedOrder) if (Data.Find(id) != null) ids.Add(id);
            StartTour(ids);
        }

        public void StartCustom()
        {
            if (picked.Count == 0) return;
            StartTour(graph.OrderShortest(anchor.CameraLab, picked));
        }

        void StartTour(List<string> ids)
        {
            fx.Click();
            tour.Clear();
            tour.AddRange(ids);
            visited.Clear();
            stopIndex = 0;
            State = Mode.Tour;
            ui.ShowHud();
            BeginStop();
        }

        void BeginStop()
        {
            CloseCardInternal();
            arrived = false;
            arrivedAt = null;
            cardTimer = -1f;
            replanTimer = 0f;
            var st = Current;
            if (st != null) ui.Toast($"Next: {st.title}", 2.2f, UIKit.Card3);
        }

        Station Current => State == Mode.Tour && stopIndex >= 0 && stopIndex < tour.Count ? Data.Find(tour[stopIndex]) : null;

        public void NextStop()
        {
            fx.Click();
            if (State == Mode.Roam) { GoChoose(); return; }
            if (State != Mode.Tour) { CloseCard(); return; }
            if (stopIndex < tour.Count - 1)
            {
                stopIndex++;
                BeginStop();
            }
            else CompleteTour();
        }

        public void JumpTo(int index)
        {
            if (State != Mode.Tour || index < 0 || index >= tour.Count) return;
            stopIndex = index;
            BeginStop();
        }

        public void ShowStops()
        {
            fx.Click();
            if (State == Mode.Tour) ui.ShowStops(tour, stopIndex, id => visited.Contains(id));
        }

        void CompleteTour()
        {
            CloseCardInternal();
            State = Mode.Complete;
            way.Active = false;
            fx.SetBeacon(null);
            world.HighlightId = null;
            fx.Success();
            ui.ShowComplete(visited.Count, tour.Count);
        }

        public void EndTour()
        {
            fx.Click();
            GoChoose();
        }

        /// <summary>No set route: walk around, and any station you approach chimes and offers its card.</summary>
        public void FreeRoam()
        {
            fx.Click();
            State = Mode.Roam;
            arrived = false;
            arrivedAt = null;
            way.Active = false;
            world.HighlightId = null;
            fx.SetBeacon(null);
            ui.ShowHud();
        }

        public void Realign()
        {
            fx.Click();
            anchor.ForceSnapNext();
            ui.Toast("Point the camera at the nearest station sign (or the START sign).", 3.5f, UIKit.Card3);
        }

        public void ToggleBeacon()
        {
            fx.BeaconEnabled = !fx.BeaconEnabled;
            ui.SetBeaconLabel(fx.BeaconEnabled);
            fx.Click();
        }

        void UpdateTourOrRoam()
        {
            bool touring = State == Mode.Tour;
            bool roaming = State == Mode.Roam;
            bool cardOpen = ui.CardOpen;
            world.LabelsVisible = !cardOpen;

            if (!(touring || roaming) || !anchor.IsAnchored)
            {
                way.Active = false;
                world.ShowLockers = false;
                if (!touring && !roaming) return;
            }

            Vector3 me = anchor.CameraLab;
            Station target = touring ? Current : NearestStation(me);
            if (target == null) return;
            float dist = NavGraph.FlatDist(me, target.Center);

            // Arrival / leaving (with hysteresis so it doesn't flicker at the edge).
            if (anchor.IsAnchored)
            {
                if (arrivedAt != target.id && dist < target.arriveRadius && !(touring && arrived))
                {
                    arrivedAt = target.id;
                    OnArrive(target, touring);
                }
                else if (arrivedAt == target.id && dist > target.arriveRadius + leaveHysteresis)
                {
                    arrivedAt = null;
                    if (roaming) arrived = false;
                }
            }

            if (cardTimer > 0f)
            {
                cardTimer -= Time.deltaTime;
                if (cardTimer <= 0f && arrivedAt == target.id) OpenCard(target, 0);
            }

            // Route + arrow + sound beacon.
            if (touring)
            {
                replanTimer -= Time.deltaTime;
                if (replanTimer <= 0f)
                {
                    replanTimer = 0.75f;
                    way.SetPath(graph.PathTo(me, target.id));
                }
                way.Active = anchor.IsAnchored && !arrived && !cardOpen;
                world.HighlightId = target.id;
                fx.SetBeacon(anchor.IsAnchored && !arrived && !cardOpen ? anchor.LabToWorld(target.Center + Vector3.up * 1.2f) : (Vector3?)null);
            }
            else
            {
                way.Active = false;
                world.HighlightId = null;
                fx.SetBeacon(null);
            }

            world.ShowLockers = target.hasCabinet && dist < 4.5f && !cardOpen && anchor.IsAnchored;

            // HUD text.
            string stopLine = touring ? $"STOP {stopIndex + 1} OF {tour.Count}" : "EXPLORING ON YOUR OWN";
            string title = touring ? target.title : (dist < 6f ? "Nearby: " + target.title : "Walk up to any station");
            string status;
            if (!anchor.IsAnchored) status = "Lost alignment. Scan any station sign.";
            else if (arrived && arrivedAt == target.id) status = "You're here";
            else if (touring && arrived) status = "Visited  ·  tap Next stop when you're ready";
            else status = touring ? $"{dist:0.0} m away  ·  follow the arrow" : $"{dist:0.0} m away";
            string hint = null;
            if (touring && !arrived && !target.marker.surveyed) hint = "First visit to this spot: scan its sign when you get there so the app learns where it is.";
            else if (touring && !arrived && dist < 4f) hint = "Tip: scan the station's sign to fine-tune the alignment.";
            string nextLabel = touring ? (stopIndex < tour.Count - 1 ? "Next stop →" : "Finish tour") : "Plan a tour";
            bool showBar = touring ? arrived : arrived && arrivedAt == target.id;
            ui.UpdateHud(stopLine, title, status, showBar, nextLabel, hint);
        }

        Station NearestStation(Vector3 me)
        {
            Station best = null;
            float bd = float.MaxValue;
            foreach (var s in Data.stations)
            {
                float d = NavGraph.FlatDist(me, s.Center);
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        void OnArrive(Station st, bool touring)
        {
            arrived = true;
            visited.Add(st.id);
            fx.Chime();
            fx.Haptic();
            ui.Toast($"You've arrived: {st.title}", 2.4f);
            cardTimer = cardDelay;
        }

        // ───────────────────────────────── info card ─────────────────────────────────

        public void OpenCurrentInfo()
        {
            fx.Click();
            var st = State == Mode.Tour ? Current : Data.Find(arrivedAt);
            if (st != null) OpenCard(st, 0);
        }

        void OpenCard(Station st, int tab, string lockerName = null)
        {
            cardTimer = -1f;
            cardStation = st;
            demo.Show(st.demo);
            bool isTour = State == Mode.Tour && Current == st;
            ui.ShowCard(st, demo.Texture, isTour, isTour && stopIndex == tour.Count - 1, tab, lockerName);
        }

        public void OpenCabinetCard(int tab)
        {
            var st = Data.stations.Find(s => s.hasCabinet);
            if (st != null) OpenCard(st, tab, world.SelectedLocker);
        }

        public void CloseCard()
        {
            fx.Click();
            CloseCardInternal();
        }

        void CloseCardInternal()
        {
            cardStation = null;
            if (demo != null) demo.Hide();
            if (ui != null) ui.HideCard();
        }

        // ───────────────────────────────── lockers ─────────────────────────────────

        void HandleTaps()
        {
            if (!world.ShowLockers || cam == null) return;
            if (!TryGetTap(out var pos)) return;
            var ray = cam.ScreenPointToRay(pos);
            if (Physics.Raycast(ray, out var hit, 10f) && world.TryGetLocker(hit.collider, out int r, out int c))
                SelectLocker(r, c);
        }

        public void SelectLocker(int row, int col)
        {
            fx.Click();
            world.SelectedLocker = Cabinet.Name(row, col);
            if (!ui.CardOpen) ui.ShowLockerPopup(row, col);
        }

        public void ClearSelectedLocker() => world.SelectedLocker = null;

        static bool TryGetTap(out Vector2 pos)
        {
            pos = default;
            var ts = Touchscreen.current;
            if (ts != null && ts.primaryTouch.press.wasPressedThisFrame)
                pos = ts.primaryTouch.position.ReadValue();
            else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                pos = Mouse.current.position.ReadValue();
            else return false;
            return !OverUI(pos);
        }

        static readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        static bool OverUI(Vector2 pos)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            uiHits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = pos }, uiHits);
            return uiHits.Count > 0;
        }

        // ───────────────────────────────── setup mode ─────────────────────────────────

        public void EnterSetup()
        {
            fx.Click();
            SetupMode = true;
            ui.ShowSetup(true);
            if (anchor.IsAnchored)
            {
                lastNode ??= "start";
                ui.ShowNone();
            }
            else ui.ShowScan(true);
            ui.Toast("Setup mode: scan START, then every station sign", 3f, UIKit.Card3);
        }

        public void ExitSetup()
        {
            fx.Click();
            SetupMode = false;
            ui.ShowSetup(false);
            if (anchor.IsAnchored) GoChoose();
            else GoScan();
        }

        public void DropWaypoint()
        {
            if (!anchor.IsAnchored) { ui.Toast("Scan the START sign first", 2f, UIKit.Danger); return; }
            int n = 1;
            while (Data.waypoints.Exists(w => w.id == "wp" + n)) n++;
            var me = anchor.CameraLab;
            var wp = new Waypoint { id = "wp" + n, x = me.x, z = me.z };
            Data.waypoints.Add(wp);
            droppedWaypoints.Add(wp.id);
            if (lastNode != null) AddLink(lastNode, wp.id);
            lastNode = wp.id;
            graph.Rebuild(Data);
            fx.Click();
            ui.Toast($"Waypoint {wp.id} dropped", 1.6f);
        }

        public void BranchFromNearest()
        {
            if (!anchor.IsAnchored) return;
            graph.Rebuild(Data);
            lastNode = graph.Nearest(anchor.CameraLab, false);
            fx.Click();
            ui.Toast($"Next waypoint will connect to {NodeLabel(lastNode)}", 2.4f, UIKit.Card3);
        }

        public void UndoWaypoint()
        {
            if (droppedWaypoints.Count == 0) { ui.Toast("Nothing to undo", 1.5f, UIKit.Card3); return; }
            string id = droppedWaypoints[droppedWaypoints.Count - 1];
            droppedWaypoints.RemoveAt(droppedWaypoints.Count - 1);
            Data.waypoints.RemoveAll(w => w.id == id);
            Data.links.RemoveAll(l => l.a == id || l.b == id);
            lastNode = droppedWaypoints.Count > 0 ? droppedWaypoints[droppedWaypoints.Count - 1] : "start";
            graph.Rebuild(Data);
            fx.Click();
            ui.Toast($"Removed {id}", 1.5f, UIKit.Card3);
        }

        public void ClearWaypoints()
        {
            Data.waypoints.Clear();
            Data.links.Clear();
            droppedWaypoints.Clear();
            lastNode = anchor.IsAnchored ? "start" : null;
            graph.Rebuild(Data);
            fx.Click();
            ui.Toast("All waypoints cleared", 1.8f, UIKit.Card3);
        }

        public void SaveLayout()
        {
            bool ok = TourDataStore.Save(Data);
            ui.Toast(ok ? "Layout saved on this iPad" : "Save failed", 2.4f, ok ? UIKit.Good : UIKit.Danger);
        }

        public void CopyLayout()
        {
            GUIUtility.systemCopyBuffer = TourDataStore.LayoutJson(Data);
            ui.Toast("Copied. Paste into Assets/LabTour/Resources/LabTour/lab_layout.json", 4f);
        }

        public void DeleteSavedLayout()
        {
            TourDataStore.DeleteSaved();
            ui.Toast("Saved layout deleted. Restart the app to load the project layout.", 4f, UIKit.Card3);
        }

        void AddLink(string a, string b)
        {
            if (a == b) return;
            foreach (var l in Data.links)
                if ((l.a == a && l.b == b) || (l.a == b && l.b == a)) return;
            Data.links.Add(new Link { a = a, b = b });
            graph.Rebuild(Data);
        }

        string NodeLabel(string id)
        {
            if (id == null) return "nothing";
            if (id == "start") return "START";
            var st = Data.Find(id);
            return st != null ? st.title : id;
        }

        string BuildSetupStatus()
        {
            var sb = new StringBuilder();
            sb.AppendLine(anchor.IsAnchored ? "<color=#7CCB93>Aligned</color> (" + NodeLabel(Data.FindByMarker(anchor.LastAnchorMarker)?.id ?? "start") + ")" : "<color=#FFC425>Not aligned yet: scan START</color>");
            sb.AppendLine($"Layout: {TourDataStore.LayoutSource}");
            sb.AppendLine();
            int done = 0;
            foreach (var s in Data.stations) if (s.marker.surveyed) done++;
            sb.AppendLine($"<b>Station signs recorded: {done}/{Data.stations.Count}</b>");
            foreach (var s in Data.stations)
                sb.AppendLine((s.marker.surveyed ? "<color=#7CCB93>[x]</color> " : "<color=#6B7280>[ ]</color> ") + s.title);
            sb.AppendLine();
            sb.AppendLine($"<b>Waypoints:</b> {Data.waypoints.Count}   <b>Links:</b> {Data.links.Count}");
            sb.AppendLine($"Next waypoint connects to: {NodeLabel(lastNode)}");
            sb.AppendLine();
            sb.Append("<size=90%>Walk the aisles and drop a waypoint at every corner. Scan each station sign as you reach it. Then Save.</size>");
            return sb.ToString();
        }
    }
}
