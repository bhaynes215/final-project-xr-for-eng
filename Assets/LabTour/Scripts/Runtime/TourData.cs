using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LabTour
{
    // ─────────────────────────────────────────────────────────────────────────────
    // Lab coordinate frame ("lab space")
    //   • Origin is on the FLOOR directly below the START sign.
    //   • +Z points straight out of the START sign (into the room, toward a person reading it).
    //   • +Y is up. Units are meters.
    // Every sign (marker) has a pose in lab space: position of the sign's center + "yaw",
    // the compass direction the sign faces (0 = same way as the START sign).
    // ─────────────────────────────────────────────────────────────────────────────

    [Serializable]
    public class MarkerPose
    {
        public float x, y, z, yaw;
        [Tooltip("True once the real position was measured by scanning the sign (setup mode or first visit).")]
        public bool surveyed;

        public Vector3 Position
        {
            get => new Vector3(x, y, z);
            set { x = value.x; y = value.y; z = value.z; }
        }

        public Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);

        /// <summary>Direction the sign faces (out of the sign, toward the reader), in lab space.</summary>
        public Vector3 Facing => Rotation * Vector3.forward;

        /// <summary>
        /// Converts an offset measured from the sign into lab space.
        /// Offset axes: x = to YOUR right while you face the sign, y = up, z = out of the sign toward you.
        /// </summary>
        public Vector3 LocalToLab(Vector3 viewerOffset) =>
            Position + Rotation * new Vector3(-viewerOffset.x, viewerOffset.y, viewerOffset.z);

        public MarkerPose Clone() => (MarkerPose)MemberwiseClone();
    }

    [Serializable] public class InfoSection { public string heading; [TextArea] public string body; }
    [Serializable] public class SpecRow { public string label; public string value; }

    [Serializable]
    public class Station
    {
        public string id;
        public string title;
        public string subtitle;
        public string category;
        [Tooltip("Name of this station's sign in the reference image library (file name without .png).")]
        public string markerName;
        [Tooltip("Which mini animation to show: headset, glove, printer, treadmill, racing, robotarm, turtlebot, robotdog")]
        public string demo;
        public MarkerPose marker = new MarkerPose();
        [Tooltip("Where the equipment is, measured from its sign (x = your right, y = up, z = toward you), meters.")]
        public Vector3 contentOffset = new Vector3(0f, 0f, 0.5f);
        [Tooltip("Arrival radius in meters: chime + info card trigger.")]
        public float arriveRadius = 1.6f;
        public string safety;
        public List<InfoSection> sections = new List<InfoSection>();
        public List<SpecRow> specs = new List<SpecRow>();
        public string whoToAsk;
        public bool hasCabinet;

        /// <summary>Equipment location in lab space, projected to the floor.</summary>
        public Vector3 Center
        {
            get
            {
                var p = marker.LocalToLab(contentOffset);
                p.y = 0f;
                return p;
            }
        }
    }

    [Serializable] public class Waypoint { public string id; public float x, z; public Vector3 Position => new Vector3(x, 0f, z); }
    [Serializable] public class Link { public string a, b; }

    /// <summary>Outline of a table (or any obstacle) on the floor plan: x = lab x, y = lab z, meters.</summary>
    [Serializable]
    public class TableShape
    {
        public List<Vector2> corners = new List<Vector2>();
        [Tooltip("Height of the table top, meters.")] public float height = 0.74f;
    }

    [Serializable]
    public class Headset
    {
        public string id, name, shortName, type, display, fov, tracking, compute, bestFor, notes;
    }

    [Serializable]
    public class Locker
    {
        [Tooltip("Column letter A–F, left to right as you face the cabinet.")] public string column;
        [Tooltip("Row 1–5, top to bottom.")] public int row;
        public string headsetId;
        public string note;
    }

    [Serializable]
    public class Cabinet
    {
        public float cabinetWidthIn = 118f;
        public float cabinetHeightIn = 56.5f;
        public float lockerWidthIn = 16.5f;
        public float lockerHeightIn = 10f;
        public float rowGapIn = 0.75f;
        public List<float> columnGapsIn = new List<float> { 0.75f, 3.5f, 0.75f, 3.5f, 0.75f };
        public int rows = 5;
        public int cols = 6;
        [Tooltip("Cabinet sign: inches from the cabinet's RIGHT edge to the CENTER of the QR code.")]
        public float signFromRightIn = 0.863f;
        [Tooltip("Cabinet sign: inches from the cabinet's TOP edge to the CENTER of the QR code.")]
        public float signFromTopIn = 0.863f;
        public bool lockerAssignmentsVerified;
        public List<Locker> lockers = new List<Locker>();
        public List<Headset> headsets = new List<Headset>();

        public const float Inch = 0.0254f;

        public float GridWidthIn
        {
            get
            {
                float w = cols * lockerWidthIn;
                for (int i = 0; i < cols - 1 && i < columnGapsIn.Count; i++) w += columnGapsIn[i];
                return w;
            }
        }

        /// <summary>From the sign (top-right corner of the cabinet) to the cabinet's left edge, meters.</summary>
        public float SignToLeftEdge => (cabinetWidthIn - signFromRightIn) * Inch;

        /// <summary>
        /// Bottom-left corner of the bottom-left locker, from the sign (x = your right, y = up, z = toward you), meters.
        /// The locker grid is centered on the cabinet front.
        /// </summary>
        public Vector3 GridOffset => new Vector3(
            (signFromRightIn - cabinetWidthIn + (cabinetWidthIn - GridWidthIn) * 0.5f) * Inch,
            (signFromTopIn - cabinetHeightIn + (cabinetHeightIn - GridHeightIn) * 0.5f) * Inch,
            0.01f);

        public float GridHeightIn => rows * lockerHeightIn + (rows - 1) * rowGapIn;

        public static string Name(int row, int col) => $"{(char)('A' + col)}{row + 1}";

        /// <summary>Left edge of a column, in inches from the grid's left edge.</summary>
        public float ColumnLeftIn(int col)
        {
            float x = 0f;
            for (int i = 0; i < col; i++) x += lockerWidthIn + (i < columnGapsIn.Count ? columnGapsIn[i] : 0f);
            return x;
        }

        /// <summary>Bottom edge of a row (row 0 = top), in inches from the grid's bottom edge.</summary>
        public float RowBottomIn(int row) => (rows - 1 - row) * (lockerHeightIn + rowGapIn);

        /// <summary>Center of a locker door, as an offset from the cabinet sign (viewer axes, meters).</summary>
        public Vector3 LockerCenterFromMarker(int row, int col)
        {
            float cx = ColumnLeftIn(col) + lockerWidthIn * 0.5f;
            float cy = RowBottomIn(row) + lockerHeightIn * 0.5f;
            return GridOffset + new Vector3(cx * Inch, cy * Inch, 0f);
        }

        public Locker Find(int row, int col)
        {
            string letter = ((char)('A' + col)).ToString();
            foreach (var l in lockers)
                if (l != null && l.row == row + 1 && string.Equals(l.column, letter, StringComparison.OrdinalIgnoreCase))
                    return l;
            return null;
        }

        public Headset FindHeadset(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var h in headsets) if (h.id == id) return h;
            return null;
        }
    }

    [Serializable]
    public class TourData
    {
        public string tourName = "XR Makerspace Tour";
        public float markerSizeMeters = 0.03175f;
        public string startMarkerName = "LT_START";
        public MarkerPose startMarker = new MarkerPose { y = 1.3f, surveyed = true };
        public List<Station> stations = new List<Station>();
        public List<string> guidedOrder = new List<string>();
        public List<Waypoint> waypoints = new List<Waypoint>();
        public List<Link> links = new List<Link>();
        public List<TableShape> tables = new List<TableShape>();
        [NonSerialized] public bool floorSet;   // START's height above the floor was measured in setup
        public Cabinet cabinet = new Cabinet();

        public Station Find(string id)
        {
            foreach (var s in stations) if (s.id == id) return s;
            return null;
        }

        public Station FindByMarker(string markerName)
        {
            foreach (var s in stations) if (s.markerName == markerName) return s;
            return null;
        }

        public void Normalize()
        {
            stations ??= new List<Station>();
            guidedOrder ??= new List<string>();
            waypoints ??= new List<Waypoint>();
            links ??= new List<Link>();
            tables ??= new List<TableShape>();
            cabinet ??= new Cabinet();
            startMarker ??= new MarkerPose { y = 1.3f };
            startMarker.surveyed = true;
            foreach (var s in stations)
            {
                s.marker ??= new MarkerPose();
                s.sections ??= new List<InfoSection>();
                s.specs ??= new List<SpecRow>();
                if (s.arriveRadius <= 0f) s.arriveRadius = 1.6f;
            }
            if (guidedOrder.Count == 0) foreach (var s in stations) guidedOrder.Add(s.id);
        }

        public void ApplyLayout(LayoutFile layout)
        {
            if (layout == null) return;
            floorSet = layout.startHeight != 0f;
            if (floorSet) startMarker.y = layout.startHeight;
            if (layout.stations != null)
                foreach (var sp in layout.stations)
                {
                    var st = Find(sp.id);
                    if (st != null && sp.marker != null) st.marker = sp.marker.Clone();
                }
            if (layout.waypoints != null) waypoints = new List<Waypoint>(layout.waypoints);
            if (layout.links != null) links = new List<Link>(layout.links);
            tables = layout.tables != null ? new List<TableShape>(layout.tables) : new List<TableShape>();
        }
    }

    [Serializable] public class StationPose { public string id; public MarkerPose marker; }

    /// <summary>The part of the data that setup mode measures in the real lab.</summary>
    [Serializable]
    public class LayoutFile
    {
        public int version = 1;
        public string savedAt;
        public float startHeight;   // START sign center above the floor, meters (0 = not measured)
        public List<StationPose> stations = new List<StationPose>();
        public List<Waypoint> waypoints = new List<Waypoint>();
        public List<Link> links = new List<Link>();
        public List<TableShape> tables = new List<TableShape>();
    }

    public static class TourDataStore
    {
        public const string DataResource = "LabTour/tour_data";
        public const string LayoutResource = "LabTour/lab_layout";

        public static string SavedLayoutPath => Path.Combine(Application.persistentDataPath, "lab_layout.json");
        public static string LayoutSource { get; private set; } = "placeholder positions";
        static string savedAt = "";   // when the layout in use was made (yyyy-MM-dd HH:mm, so it sorts as text)

        static LayoutFile ReadDevice()
        {
            try { if (File.Exists(SavedLayoutPath)) return JsonUtility.FromJson<LayoutFile>(File.ReadAllText(SavedLayoutPath)); }
            catch (Exception e) { Debug.LogWarning("[LabTour] Could not read saved layout: " + e.Message); }
            return null;
        }

        static LayoutFile ReadProject()
        {
            var lt = Resources.Load<TextAsset>(LayoutResource);
            if (lt == null || string.IsNullOrWhiteSpace(lt.text) || !lt.text.Contains("stations")) return null;
            try { return JsonUtility.FromJson<LayoutFile>(lt.text); }
            catch (Exception e) { Debug.LogWarning("[LabTour] lab_layout.json could not be read: " + e.Message); return null; }
        }

        public static TourData Load()
        {
            var ta = Resources.Load<TextAsset>(DataResource);
            TourData data;
            if (ta == null)
            {
                Debug.LogError("[LabTour] Missing Resources/LabTour/tour_data.json");
                data = new TourData();
            }
            else data = JsonUtility.FromJson<TourData>(ta.text) ?? new TourData();
            data.Normalize();

            // Use whichever layout is newer: the one saved on this device or the one shipped in the project.
            LayoutFile device = ReadDevice(), project = ReadProject();
            bool useProject = project != null && (device == null || string.CompareOrdinal(project.savedAt ?? "", device.savedAt ?? "") > 0);
            var layout = useProject ? project : device;
            LayoutSource = layout == null ? "placeholder positions" : useProject ? "project layout file (lab_layout.json)" : "layout saved on this device";
            savedAt = layout?.savedAt ?? "";
            data.ApplyLayout(layout);
            return data;
        }

        public static LayoutFile BuildLayout(TourData data)
        {
            var f = new LayoutFile { savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            f.tables.AddRange(data.tables);
            if (data.floorSet) f.startHeight = data.startMarker.y;
            foreach (var s in data.stations) f.stations.Add(new StationPose { id = s.id, marker = s.marker.Clone() });
            f.waypoints.AddRange(data.waypoints);
            f.links.AddRange(data.links);
            return f;
        }

        public static string LayoutJson(TourData data) => JsonUtility.ToJson(BuildLayout(data), true);

        /// <param name="newVersion">False for small automatic additions during a tour: keeps the layout's date, so they
        /// can't make an old layout outrank a newer one shipped with the app.</param>
        public static bool Save(TourData data, bool newVersion = true)
        {
            try
            {
                var f = BuildLayout(data);
                if (!newVersion) f.savedAt = savedAt;
                File.WriteAllText(SavedLayoutPath, JsonUtility.ToJson(f, true));
                savedAt = f.savedAt;
                LayoutSource = "layout saved on this device";
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LabTour] Save failed: " + e.Message);
                return false;
            }
        }

        public static void DeleteSaved()
        {
            try { if (File.Exists(SavedLayoutPath)) File.Delete(SavedLayoutPath); }
            catch (Exception e) { Debug.LogWarning(e.Message); }
        }
    }
}
