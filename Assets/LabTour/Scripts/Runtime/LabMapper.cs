using System;
using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>Floor-plan geometry (all in lab space, y ignored).</summary>
    public static class Geo
    {
        /// <summary>Tables are tested this much smaller, so a path right along a table's edge still counts as clear.</summary>
        public const float TableSlack = 0.08f;

        public static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        public static Vector3 Floor(Vector2 v, float y = 0f) => new Vector3(v.x, y, v.y);

        public static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            a = NavGraph.Flat(a); b = NavGraph.Flat(b); p = NavGraph.Flat(p);
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-8f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
        }

        /// <summary>True if the segments properly cross; <paramref name="t"/> is how far along a→b.</summary>
        public static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t)
        {
            t = 0f;
            Vector2 r = b - a, s = d - c;
            float den = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(den) < 1e-8f) return false;
            var ac = c - a;
            t = (ac.x * s.y - ac.y * s.x) / den;
            float u = (ac.x * r.y - ac.y * r.x) / den;
            return t > 0.001f && t < 0.999f && u > 0.001f && u < 0.999f;
        }

        public static bool Inside(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if (poly[i].y > p.y != poly[j].y > p.y &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        /// <summary>Moves every edge inward, which also works for L-shapes.</summary>
        static List<Vector2> Inset(List<Vector2> poly, float d)
        {
            int n = poly.Count;
            float area = 0f, shortest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
                shortest = Mathf.Min(shortest, (b - a).magnitude);
            }
            d = Mathf.Min(d, shortest * 0.25f);
            float sign = area >= 0f ? 1f : -1f;
            var r = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 p = poly[(i + n - 1) % n], c = poly[i], q = poly[(i + 1) % n];
                Vector2 e1 = (c - p).normalized, e2 = (q - c).normalized;
                Vector2 n1 = new Vector2(-e1.y, e1.x) * sign, n2 = new Vector2(-e2.y, e2.x) * sign;
                float k = 1f + Vector2.Dot(n1, n2);
                r.Add(k < 0.2f ? c + (n1 + n2) * d : c + (n1 + n2) * (d / k));
            }
            return r;
        }

        /// <summary>Does walking straight from a to b go through a table?</summary>
        /// <param name="ignoreIfEndInside">Skip tables that contain either end (equipment often sits on a table).</param>
        public static bool Blocked(Vector3 a, Vector3 b, List<TableShape> tables, bool ignoreIfEndInside = false)
        {
            if (tables == null) return false;
            Vector2 p = XZ(a), q = XZ(b);
            foreach (var t in tables)
            {
                if (t == null || t.corners == null || t.corners.Count < 3) continue;
                var poly = Inset(t.corners, TableSlack);
                if (Inside(p, poly) || Inside(q, poly))
                {
                    if (ignoreIfEndInside) continue;
                    return true;
                }
                if (Inside((p + q) * 0.5f, poly)) return true;
                for (int i = 0; i < poly.Count; i++)
                    if (Cross(p, q, poly[i], poly[(i + 1) % poly.Count], out _)) return true;
            }
            return false;
        }

        // ───────────── table shapes ─────────────

        public enum Shape { Rectangle, LShape, Round, Other }

        /// <summary>How many corners have to be marked (0 = as many as you like).</summary>
        public static int CornersNeeded(Shape s) => s == Shape.Rectangle ? 3 : s == Shape.LShape ? 5 : s == Shape.Round ? 2 : 0;

        /// <summary>
        /// Full outline from the marked corners. Rectangles and L-shapes are squared up to the first edge and the last
        /// corner is worked out; a round table becomes the square around it, from two opposite edge points.
        /// Also used for the live preview, with the aimed-at point as the last entry.
        /// </summary>
        public static List<Vector2> Outline(Shape shape, List<Vector2> m)
        {
            var r = new List<Vector2>(m);
            if (m.Count < 2) return r;
            Vector2 a = m[0], along = (m[1] - a).normalized, across = new Vector2(-along.y, along.x);
            if (along == Vector2.zero) return r;

            if (shape == Shape.Round)
            {
                Vector2 c = (a + m[1]) * 0.5f;
                float h = (m[1] - a).magnitude * 0.5f;
                return new List<Vector2> { c - along * h - across * h, c + along * h - across * h, c + along * h + across * h, c - along * h + across * h };
            }
            if (shape == Shape.Rectangle)
            {
                if (m.Count < 3) return r;
                var w = across * Vector2.Dot(m[2] - m[1], across);
                return new List<Vector2> { a, m[1], m[1] + w, a + w };
            }
            if (shape == Shape.LShape)
            {
                r = new List<Vector2> { a, m[1] };
                for (int i = 2; i < m.Count && i < 5; i++)
                {
                    var dir = i % 2 == 0 ? across : along;
                    r.Add(r[i - 1] + dir * Vector2.Dot(m[i] - r[i - 1], dir));
                }
                if (r.Count == 5) r.Add(a + across * Vector2.Dot(r[4] - a, across));
            }
            return r;
        }

        /// <summary>A usable table outline: big enough, and its edges don't cross each other.</summary>
        public static bool Valid(List<Vector2> o)
        {
            int n = o.Count;
            if (n < 3) return false;
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                var a = o[i]; var b = o[(i + 1) % n];
                if ((b - a).magnitude < 0.05f) return false;
                area += a.x * b.y - b.x * a.y;
                for (int j = i + 1; j < n; j++)
                    if (Cross(a, b, o[j], o[(j + 1) % n], out _)) return false;
            }
            return Mathf.Abs(area) * 0.5f > 0.02f;
        }
    }

    /// <summary>
    /// The walking path, made only of markers the user places and the lines between them. Nothing is recorded
    /// automatically: placing a marker joins it to the selected one, and the new marker becomes selected.
    /// </summary>
    public class LabMapper
    {
        public const float GrabMarker = 0.2f;   // aiming this close to a marker means that marker
        public const float GrabLine = 0.12f;    // … or this close to a line means a junction on it

        readonly TourData data;
        readonly List<string> undo = new List<string>();

        public event Action Changed;
        /// <summary>The next marker connects to this one ("start", a marker id, or null = nothing).</summary>
        public string Selected { get; private set; } = "start";

        public LabMapper(TourData d) { data = d; }

        [Serializable]
        class Snapshot
        {
            public List<Waypoint> waypoints;
            public List<Link> links;
            public List<TableShape> tables;
            public string selected;
        }

        void Remember()
        {
            undo.Add(JsonUtility.ToJson(new Snapshot { waypoints = data.waypoints, links = data.links, tables = data.tables, selected = Selected ?? "" }));
            if (undo.Count > 100) undo.RemoveAt(0);
        }

        public bool Undo()
        {
            if (undo.Count == 0) return false;
            var s = JsonUtility.FromJson<Snapshot>(undo[undo.Count - 1]);
            undo.RemoveAt(undo.Count - 1);
            data.waypoints = s.waypoints;
            data.links = s.links;
            data.tables = s.tables;
            Selected = string.IsNullOrEmpty(s.selected) ? null : s.selected;
            Changed?.Invoke();
            return true;
        }

        public void Reset()
        {
            undo.Clear();
            Selected = data.waypoints.Count == 0 ? "start" : null;
        }

        public bool Exists(string id) => id == "start" || data.waypoints.Exists(w => w.id == id) || data.Find(id) != null;

        public Vector3 Pos(string id)
        {
            if (id == "start") return NavGraph.Flat(data.startMarker.Position);
            foreach (var w in data.waypoints) if (w.id == id) return w.Position;
            var st = data.Find(id);
            return st != null ? st.Center : Vector3.zero;
        }

        /// <summary>The marker (or START) being aimed at, if any.</summary>
        public string MarkerAt(Vector3 p)
        {
            string best = NavGraph.FlatDist(p, Pos("start")) < GrabMarker ? "start" : null;
            float bd = best != null ? NavGraph.FlatDist(p, Pos("start")) : GrabMarker;
            foreach (var w in data.waypoints)
            {
                float d = NavGraph.FlatDist(p, w.Position);
                if (d < bd) { bd = d; best = w.id; }
            }
            return best;
        }

        Link LineAt(Vector3 p, out Vector3 at)
        {
            Link best = null;
            float bd = GrabLine;
            at = p;
            foreach (var l in data.links)
            {
                if (!Exists(l.a) || !Exists(l.b)) continue;
                var c = Geo.ClosestOnSegment(p, Pos(l.a), Pos(l.b));
                float d = NavGraph.FlatDist(p, c);
                if (d < bd) { bd = d; best = l; at = c; }
            }
            return best;
        }

        /// <summary>Where a marker would really go if placed now (snaps onto markers and lines).</summary>
        public Vector3 SnapPoint(Vector3 p)
        {
            var id = MarkerAt(p);
            if (id != null) return Pos(id);
            return LineAt(p, out var at) != null ? at : NavGraph.Flat(p);
        }

        public bool OnLine(Vector3 p) => MarkerAt(p) == null && LineAt(p, out _) != null;

        string NewPoint(Vector3 p)
        {
            int n = data.waypoints.Count + 1;
            while (data.waypoints.Exists(w => w.id == "wp" + n)) n++;
            data.waypoints.Add(new Waypoint { id = "wp" + n, x = p.x, z = p.z });
            return "wp" + n;
        }

        string Split(Link l, Vector3 at)
        {
            string j = NewPoint(at);
            data.links.Remove(l);
            data.links.Add(new Link { a = l.a, b = j });
            data.links.Add(new Link { a = j, b = l.b });
            return j;
        }

        public bool Linked(string a, string b) => data.links.Exists(l => (l.a == a && l.b == b) || (l.a == b && l.b == a));

        void Join(string a, string b, int depth = 0)
        {
            if (a == b || a == null || b == null || Linked(a, b)) return;

            // Two paths that cross really do meet, so put a junction there.
            if (depth < 24)
            {
                Link hit = null;
                float best = 2f;
                Vector3 pa = Pos(a), pb = Pos(b);
                foreach (var l in data.links)
                {
                    if (l.a == a || l.b == a || l.a == b || l.b == b || !Exists(l.a) || !Exists(l.b)) continue;
                    if (Geo.Cross(Geo.XZ(pa), Geo.XZ(pb), Geo.XZ(Pos(l.a)), Geo.XZ(Pos(l.b)), out float t) && t < best) { best = t; hit = l; }
                }
                if (hit != null)
                {
                    string j = Split(hit, Vector3.Lerp(pa, pb, best));
                    Join(a, j, depth + 1);
                    Join(j, b, depth + 1);
                    return;
                }
            }
            data.links.Add(new Link { a = a, b = b });
        }

        /// <summary>Place a marker (or use the marker/line being aimed at) and join it to the selected one.</summary>
        public void Place(Vector3 p)
        {
            Remember();
            string id = MarkerAt(p);
            if (id == null)
            {
                var line = LineAt(p, out var at);
                id = line != null ? Split(line, at) : NewPoint(p);
            }
            if (Selected != null && Exists(Selected)) Join(Selected, id);
            Selected = id;
            Changed?.Invoke();
        }

        /// <summary>Continue from this marker without drawing a line to it.</summary>
        public void Select(string id)
        {
            Selected = id;
            Changed?.Invoke();
        }

        public void Delete(string id)
        {
            if (id == null || id == "start") return;
            Remember();
            data.waypoints.RemoveAll(w => w.id == id);
            data.links.RemoveAll(l => l.a == id || l.b == id);
            if (Selected == id) Selected = null;
            Changed?.Invoke();
        }

        /// <summary>The selected marker becomes the place to stand for this station.</summary>
        public void ConnectStation(string stationId)
        {
            if (Selected == null || Linked(Selected, stationId)) return;
            Remember();
            data.links.RemoveAll(l => l.a == stationId || l.b == stationId);   // one stop per station
            data.links.Add(new Link { a = Selected, b = stationId });
            Changed?.Invoke();
        }

        /// <summary>The nearest recorded station the selected marker could be the stop for.</summary>
        public Station StationNearSelected(float range = 3f)
        {
            if (Selected == null || Selected == "start" || !Exists(Selected)) return null;
            Station best = null;
            float bd = range;
            foreach (var s in data.stations)
            {
                if (!s.marker.surveyed || Linked(Selected, s.id)) continue;
                float d = Mathf.Min(NavGraph.FlatDist(Pos(Selected), s.marker.Position), NavGraph.FlatDist(Pos(Selected), s.Center));
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        public void AddTable(List<Vector2> outline, float height)
        {
            Remember();
            data.tables.Add(new TableShape { corners = new List<Vector2>(outline), height = height });
            Changed?.Invoke();
        }

        public TableShape TableAt(Vector3 p)
        {
            foreach (var t in data.tables) if (Geo.Inside(Geo.XZ(p), t.corners)) return t;
            return null;
        }

        public void DeleteTable(TableShape t)
        {
            if (t == null) return;
            Remember();
            data.tables.Remove(t);
            Changed?.Invoke();
        }

        public void ClearPath()
        {
            Remember();
            data.waypoints = new List<Waypoint>();
            data.links = new List<Link>();
            Selected = "start";
            Changed?.Invoke();
        }

        public void ClearTables()
        {
            Remember();
            data.tables = new List<TableShape>();
            Changed?.Invoke();
        }
    }
}
