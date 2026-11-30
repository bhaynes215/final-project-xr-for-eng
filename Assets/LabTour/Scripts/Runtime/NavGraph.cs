using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// Walkable graph. Paths are the links placed in setup. A station with no stop placed for it hooks onto the nearest
    /// path in front of its sign (a guess, reported by IsGuess). Walkways that go through a marked table are ignored.
    /// With no walkways at all, routes go straight to the target.
    /// </summary>
    public class NavGraph
    {
        /// <summary>A station's sign must be within this distance of a walkway to be connected.</summary>
        public const float ConnectDistance = 3.5f;

        readonly Dictionary<string, Vector3> nodes = new Dictionary<string, Vector3>();
        readonly Dictionary<string, List<string>> adj = new Dictionary<string, List<string>>();
        readonly List<(string a, string b)> walk = new List<(string, string)>();   // walkways people move along
        readonly HashSet<string> places = new HashSet<string>();                   // START + stations: ends, never passed through
        List<TableShape> tables;

        public int BlockedLinks { get; private set; }
        readonly Dictionary<string, Vector3> guesses = new Dictionary<string, Vector3>();
        public bool IsGuess(string id) => guesses.ContainsKey(id);
        public bool HasLinks => adj.Count > 0;

        public void Rebuild(TourData d)
        {
            nodes.Clear();
            adj.Clear();
            walk.Clear();
            places.Clear();
            guesses.Clear();
            BlockedLinks = 0;
            tables = d.tables;

            places.Add("start");
            nodes["start"] = Flat(d.startMarker.Position);
            foreach (var s in d.stations) { nodes[s.id] = s.Center; places.Add(s.id); }
            foreach (var w in d.waypoints) nodes[w.id] = w.Position;

            var linked = new HashSet<string>();
            foreach (var l in d.links)
            {
                if (l == null || l.a == l.b || !nodes.ContainsKey(l.a) || !nodes.ContainsKey(l.b)) continue;
                bool place = places.Contains(l.a) || places.Contains(l.b);
                if (Geo.Blocked(nodes[l.a], nodes[l.b], tables, place)) { BlockedLinks++; continue; }
                walk.Add((l.a, l.b));
                linked.Add(l.a);
                linked.Add(l.b);
            }

            var spurs = new List<(string, string)>();
            if (!linked.Contains("start")) Hook("start", d.startMarker, spurs, null);

            // Stations prefer walkways that actually lead back to START over stray, unconnected pieces.
            var main = new HashSet<string> { "start" };
            foreach (var s in spurs) main.Add(s.Item1);
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var e in walk)
                    if (main.Contains(e.a) != main.Contains(e.b)) { main.Add(e.a); main.Add(e.b); grew = true; }
            }
            foreach (var s in d.stations) if (!linked.Contains(s.id) && !Hook(s.id, s.marker, spurs, main)) Hook(s.id, s.marker, spurs, null);

            foreach (var e in walk) { Connect(e.a, e.b); Connect(e.b, e.a); }
            foreach (var e in spurs) { Connect(e.Item1, e.Item2); Connect(e.Item2, e.Item1); }
        }

        /// <summary>Connects a sign to the closest walkway, measured from where you'd stand to read it.</summary>
        bool Hook(string id, MarkerPose m, List<(string, string)> spurs, HashSet<string> only)
        {
            var stand = Flat(m.Position + m.Facing * 0.8f);
            int best = -1;
            Vector3 at = default;
            float bd = ConnectDistance;
            for (int i = 0; i < walk.Count; i++)
            {
                if (only != null && !only.Contains(walk[i].a)) continue;
                var c = Geo.ClosestOnSegment(stand, nodes[walk[i].a], nodes[walk[i].b]);
                float dist = FlatDist(stand, c);
                if (dist < bd && !Geo.Blocked(stand, c, tables, true)) { bd = dist; best = i; at = c; }
            }
            if (best < 0) return false;
            var e = walk[best];
            string j;
            if (FlatDist(at, nodes[e.a]) < 0.05f) j = e.a;
            else if (FlatDist(at, nodes[e.b]) < 0.05f) j = e.b;
            else
            {
                j = "@" + id;
                nodes[j] = at;
                walk[best] = (e.a, j);
                walk.Add((j, e.b));
                only?.Add(j);
            }
            spurs.Add((j, id));
            guesses[id] = at;
            return true;
        }

        void Connect(string a, string b)
        {
            if (!adj.TryGetValue(a, out var list)) adj[a] = list = new List<string>();
            if (!list.Contains(b)) list.Add(b);
        }

        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        public static float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>Is there a walkway route from START to this station?</summary>
        public bool Reachable(string id) => adj.ContainsKey("start") && adj.ContainsKey(id) && Distances(id, out _).ContainsKey("start");

        public bool StartConnected => adj.ContainsKey("start");

        /// <summary>Walking distance from every reachable node to the target, and the next node on the way.</summary>
        Dictionary<string, float> Distances(string target, out Dictionary<string, string> next)
        {
            var dist = new Dictionary<string, float> { [target] = 0f };
            next = new Dictionary<string, string>();
            var open = new List<string> { target };
            var done = new HashSet<string>();
            while (open.Count > 0)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++) if (dist[open[i]] < dist[open[bi]]) bi = i;
                string u = open[bi];
                open.RemoveAt(bi);
                if (!done.Add(u) || !adj.TryGetValue(u, out var list)) continue;
                foreach (var v in list)
                {
                    float nd = dist[u] + FlatDist(nodes[u], nodes[v]);
                    if (dist.TryGetValue(v, out float old) && old <= nd) continue;
                    dist[v] = nd;
                    next[v] = u;
                    open.Add(v);
                }
            }
            return dist;
        }

        /// <summary>Route from a lab-space position to a node, as floor points ending at the target.</summary>
        public List<Vector3> PathTo(Vector3 fromLab, string targetId)
        {
            var result = new List<Vector3>();
            if (!nodes.TryGetValue(targetId, out var target)) return result;
            var from = Flat(fromLab);
            if (!adj.ContainsKey(targetId)) { result.Add(target); return result; }

            var dist = Distances(targetId, out var next);

            // Already right by the target? Don't send people back out to the walkway.
            float direct = FlatDist(from, target);
            if (direct < 1.2f && !Geo.Blocked(from, target, tables, true)) { result.Add(target); return result; }

            // Step onto the closest walkway that leads there (one you can reach without crossing a table, if possible).
            string a = null, b = null;
            Vector3 at = default;
            float bd = float.MaxValue;
            foreach (var e in walk)
            {
                if (!dist.ContainsKey(e.a) || !dist.ContainsKey(e.b)) continue;
                var c = Geo.ClosestOnSegment(from, nodes[e.a], nodes[e.b]);
                float d = FlatDist(from, c) + (Geo.Blocked(from, c, tables, true) ? 10f : 0f);
                if (d < bd) { bd = d; a = e.a; b = e.b; at = c; }
            }
            if (a == null) { result.Add(target); return result; }

            string node = FlatDist(at, nodes[a]) + dist[a] <= FlatDist(at, nodes[b]) + dist[b] ? a : b;
            result.Add(at);
            while (node != null)
            {
                result.Add(nodes[node]);
                if (node == targetId) break;
                node = next.TryGetValue(node, out var n) ? n : null;
            }
            return result;
        }

        public float PathLength(Vector3 fromLab, string targetId)
        {
            var p = PathTo(fromLab, targetId);
            float len = 0f;
            var prev = Flat(fromLab);
            foreach (var q in p) { len += FlatDist(prev, q); prev = q; }
            return len;
        }

        /// <summary>Greedy nearest-next ordering for a custom tour (walk length, not straight-line).</summary>
        public List<string> OrderShortest(Vector3 fromLab, IEnumerable<string> ids)
        {
            var remaining = new List<string>(ids);
            var order = new List<string>();
            var pos = fromLab;
            while (remaining.Count > 0)
            {
                string best = remaining[0];
                float bestLen = float.MaxValue;
                foreach (var id in remaining)
                {
                    float l = PathLength(pos, id);
                    if (l < bestLen) { bestLen = l; best = id; }
                }
                order.Add(best);
                remaining.Remove(best);
                if (nodes.TryGetValue(best, out var p)) pos = p;
            }
            return order;
        }
    }
}
