using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace LabTour
{
    /// <summary>
    /// Reads the printed QR codes from the AR camera (Apple's QR reader + our own precise pose, in Plugins/iOS/LabQR.mm)
    /// and hands them to <see cref="LabAnchoring"/>. Unlike image tracking, codes can't be mistaken for one another
    /// and work at 1.25 inches. Code patterns are in Resources/LabTour/qr_codes.txt.
    /// </summary>
    public class QrScanner : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Hit
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] name;
            public float px, py, pz, nx, ny, nz, tx, ty, tz;
            public float score, errorPx, sizePx;
        }

        public const string Prefix = "LT-";
        public static string MarkerName(string payload) => payload.StartsWith(Prefix) ? "LT_" + payload.Substring(Prefix.Length) : null;

        /// <summary>True on a device, where codes are read for real.</summary>
        public static bool Supported =>
#if UNITY_IOS && !UNITY_EDITOR
            true;
#else
            false;
#endif

        LabAnchoring anchor;
        ARSession session;
        Transform space;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void LabQR_Reset(float sizeMeters);
        [DllImport("__Internal")] static extern void LabQR_AddCode(string payload, string modules);
        [DllImport("__Internal")] static extern void LabQR_Tick(IntPtr session);
        [DllImport("__Internal")] static extern int LabQR_Poll(IntPtr hits, int max);
#endif

        IntPtr buffer;
        const int Max = 8;
        static readonly int HitSize = Marshal.SizeOf<Hit>();

        public void Init(LabAnchoring a, Camera cam, float sizeMeters)
        {
            anchor = a;
            session = FindAnyObjectByType<ARSession>();
            var origin = cam != null ? cam.transform.root.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>() : null;
            space = origin != null ? origin.TrackablesParent : null;
            if (!Supported) return;
            buffer = Marshal.AllocHGlobal(HitSize * Max);
#if UNITY_IOS && !UNITY_EDITOR
            LabQR_Reset(sizeMeters);
            var txt = Resources.Load<TextAsset>("LabTour/qr_codes");
            if (txt == null) { Debug.LogError("[LabTour] qr_codes.txt is missing"); return; }
            foreach (var line in txt.text.Split('\n'))
            {
                var p = line.Trim().Split(' ');
                if (p.Length == 2) LabQR_AddCode(p[0], p[1]);
            }
#endif
        }

        void OnDestroy()
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            buffer = IntPtr.Zero;
        }

        void Update()
        {
            if (buffer == IntPtr.Zero || session == null || session.subsystem == null || !session.subsystem.running) return;
#if UNITY_IOS && !UNITY_EDITOR
            LabQR_Tick(session.subsystem.nativePtr);
            int n = LabQR_Poll(buffer, Max);
            if (n == 0) return;
            var hits = new Hit[n];
            for (int i = 0; i < n; i++) hits[i] = Marshal.PtrToStructure<Hit>(buffer + i * HitSize);
            Deliver(hits);
#endif
        }

        public void Deliver(Hit[] hits)
        {
            // When several codes are in view, the closest one is the one meant.
            Hit best = default;
            string name = null;
            float bd = float.MaxValue;
            foreach (var h in hits)
            {
                int len = Array.IndexOf(h.name, (byte)0);
                var marker = MarkerName(System.Text.Encoding.ASCII.GetString(h.name, 0, len < 0 ? h.name.Length : len));
                if (marker == null) continue;
                float d = anchor.DistanceTo(ToWorld(h.px, h.py, h.pz));
                if (d < bd) { bd = d; best = h; name = marker; }
            }
            if (name == null) return;
            anchor.Seen(name, ToWorld(best.px, best.py, best.pz), ToDir(best.nx, best.ny, best.nz), ToDir(best.tx, best.ty, best.tz));
        }

        Vector3 ToWorld(float x, float y, float z) { var v = new Vector3(x, y, z); return space != null ? space.TransformPoint(v) : v; }
        Vector3 ToDir(float x, float y, float z) { var v = new Vector3(x, y, z); return space != null ? space.TransformDirection(v) : v; }
    }
}
