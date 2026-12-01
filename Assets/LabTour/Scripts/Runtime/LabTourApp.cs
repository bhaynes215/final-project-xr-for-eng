using System.Collections.Generic;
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

        /// <summary>Guided mapping of the lab.</summary>
        public LabSetup Setup { get; private set; }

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
            anchor.Init(Data, imageManager, cam);
            gameObject.AddComponent<QrScanner>().Init(anchor, cam, Data.markerSizeMeters);
            if (QrScanner.Supported && imageManager != null) imageManager.enabled = false;   // the QR reader replaces image tracking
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
            Setup = new LabSetup(Data, anchor, graph, cam, (m, s, c) => ui.Toast(m, s, c), () => fx.Click());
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
            if (ui.ScanVisible) ui.SetScanHint(anchor.ScanHint());
            if (SetupMode) Setup.Update(Time.deltaTime);
            if (SetupMode && Setup.Current == LabSetup.Step.Scan && !ui.ScanVisible) ui.ShowScan(true);
            world.HideStations = SetupMode;
            world.Setup = SetupMode ? Setup : null;
            world.ShowGizmos = SetupMode && anchor.IsAnchored;
        }

        // ─────────────────────────────── anchoring events ───────────────────────────────

        void OnAnchored(string markerName)
        {
            fx.Click();
            if (SetupMode)
            {
                ui.ShowNone();
                ui.ShowSetup(true);
                ui.Toast(markerName == Data.startMarkerName ? "Aligned with the START sign" : "Realigned", 1.6f, UIKit.Card3);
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
                Setup.OnSurveyed(st);
                fx.Haptic();
                fx.Click();
            }
            else
            {
                TourDataStore.Save(Data, false);   // remember it for next time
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
            Vector3 destination = touring ? graph.Destination(target.id) : target.Center;
            float dist = NavGraph.FlatDist(me, destination);

            // Arrival / leaving (with hysteresis so it doesn't flicker at the edge).
            if (anchor.IsAnchored)
            {
                if (arrivedAt != target.id && dist < target.arriveRadius &&
                    (!touring || !Geo.Blocked(me, destination, Data.tables)) && !(touring && arrived))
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
                fx.SetBeacon(anchor.IsAnchored && !arrived && !cardOpen && way.NextPointLab.HasValue ? anchor.LabToWorld(destination + Vector3.up * 1.2f) : (Vector3?)null);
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
            else if (touring && !way.NextPointLab.HasValue) status = "No clear route to this stop. Ask staff to check the map.";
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
            Setup.Begin();
            ui.ShowSetup(true);
            ui.ShowScan(true);
        }

        public void ExitSetup()
        {
            fx.Click();
            SetupMode = false;
            ui.Toast("", 0f);
            Setup.End();
            graph.Rebuild(Data);
            ui.ShowSetup(false);
            if (anchor.IsAnchored) GoChoose();
            else GoScan();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && SetupMode) Setup.SaveIfDirty();
        }
    }
}
