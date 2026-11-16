using System.Collections.Generic;
using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// Walkable graph made of the START point, every station and the waypoints dropped in setup mode.
    /// Links are the aisles people can walk along. With no links, routes go straight to the target.
    /// </summary>
    public class NavGraph
    {
        readonly Dictionary<string, Vector3> nodes = new Dictionary<string, Vector3>();
        readonly Dictionary<string, List<string>> adj = new Dictionary<string, List<string>>();

        public IReadOnlyDictionary<string, Vector3> Nodes => nodes;
        public bool HasLinks => adj.Count > 0;

        public void Rebuild(TourData d)
        {
            nodes.Clear();
            adj.Clear();
            nodes["start"] = Flat(d.startMarker.Position);
            foreach (var s in d.stations) nodes[s.id] = s.Center;
            foreach (var w in d.waypoints) nodes[w.id] = w.Position;
            foreach (var l in d.links)
            {
                if (l == null || l.a == l.b || !nodes.ContainsKey(l.a) || !nodes.ContainsKey(l.b)) continue;
                Connect(l.a, l.b);
                Connect(l.b, l.a);
            }
        }

        void Connect(string a, string b)
        {
            if (!adj.TryGetValue(a, out var list)) adj[a] = list = new List<string>();
            if (!list.Contains(b)) list.Add(b);
        }

        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        public static float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        public string Nearest(Vector3 labPos, bool connectedOnly)
        {
            string best = null;
            float bestD = float.MaxValue;
            foreach (var kv in nodes)
            {
                if (connectedOnly && !adj.ContainsKey(kv.Key)) continue;
                float d = FlatDist(labPos, kv.Value);
                if (d < bestD) { bestD = d; best = kv.Key; }
            }
            return best;
        }

        /// <summary>Route from a lab-space position to a node, as floor points ending at the target.</summary>
        public List<Vector3> PathTo(Vector3 fromLab, string targetId)
        {
            var result = new List<Vector3>();
            if (!nodes.TryGetValue(targetId, out var target)) return result;
            if (!HasLinks || !adj.ContainsKey(targetId)) { result.Add(target); return result; }

            string startId = Nearest(fromLab, true);
            if (startId == null) { result.Add(target); return result; }

            // Dijkstra (graphs here are tiny, so the simple O(n²) version is fine).
            var dist = new Dictionary<string, float>();
            var prev = new Dictionary<string, string>();
            var open = new List<string>();
            foreach (var k in adj.Keys) { dist[k] = float.MaxValue; open.Add(k); }
            dist[startId] = 0f;
            while (open.Count > 0)
            {
                string u = null;
                float ud = float.MaxValue;
                foreach (var k in open) if (dist[k] < ud) { ud = dist[k]; u = k; }
                if (u == null || ud == float.MaxValue) break;
                open.Remove(u);
                if (u == targetId) break;
                foreach (var v in adj[u])
                {
                    float nd = ud + FlatDist(nodes[u], nodes[v]);
                    if (nd < dist[v]) { dist[v] = nd; prev[v] = u; }
                }
            }
            if (!dist.ContainsKey(targetId) || dist[targetId] == float.MaxValue) { result.Add(target); return result; }

            var ids = new List<string>();
            for (string c = targetId; c != null; c = prev.TryGetValue(c, out var p) ? p : null) ids.Insert(0, c);
            foreach (var id in ids) result.Add(nodes[id]);

            // Don't send people backwards to a node they've already passed.
            while (result.Count >= 2 && FlatDist(fromLab, result[1]) < FlatDist(result[0], result[1]))
                result.RemoveAt(0);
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
