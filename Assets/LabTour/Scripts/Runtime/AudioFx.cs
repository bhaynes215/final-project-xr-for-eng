using UnityEngine;

namespace LabTour
{
    /// <summary>
    /// Arrival chime + haptic, button clicks, and a soft spatial "ping" coming from the next stop
    /// so people can find it by ear instead of staring at the arrow. All sounds are synthesized; no audio files.
    /// </summary>
    public class AudioFx : MonoBehaviour
    {
        public bool BeaconEnabled = true;
        public float beaconInterval = 2.4f;

        AudioSource ui;
        AudioSource beacon;
        AudioClip chime, ping, click, success;
        bool beaconActive;
        float beaconTimer;

        public void Init(Camera cam)
        {
            if (cam != null && cam.GetComponent<AudioListener>() == null && FindAnyObjectByType<AudioListener>() == null)
                cam.gameObject.AddComponent<AudioListener>();

            ui = gameObject.AddComponent<AudioSource>();
            ui.playOnAwake = false;
            ui.spatialBlend = 0f;

            beacon = new GameObject("Stop Sound Beacon").AddComponent<AudioSource>();
            beacon.playOnAwake = false;
            beacon.spatialBlend = 1f;
            beacon.rolloffMode = AudioRolloffMode.Linear;
            beacon.minDistance = 1f;
            beacon.maxDistance = 25f;
            beacon.dopplerLevel = 0f;

            chime = Synth("LT Chime", 1.1f, new[] { 1318.5f, 1760f, 2637f }, new[] { 0f, 0.12f, 0.24f }, 4.5f, 0.32f);
            success = Synth("LT Success", 1.2f, new[] { 1046.5f, 1318.5f, 1568f, 2093f }, new[] { 0f, 0.1f, 0.2f, 0.3f }, 4f, 0.28f);
            ping = Synth("LT Ping", 0.35f, new[] { 880f }, new[] { 0f }, 12f, 0.5f);
            click = Synth("LT Click", 0.05f, new[] { 2200f }, new[] { 0f }, 80f, 0.25f);
        }

        public void Chime() { if (ui) ui.PlayOneShot(chime, 1f); }
        public void Success() { if (ui) ui.PlayOneShot(success, 1f); }
        public void Click() { if (ui) ui.PlayOneShot(click, 0.6f); }

        public void Haptic()
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        /// <summary>Move the beacon to a world position, or pass null to silence it.</summary>
        public void SetBeacon(Vector3? worldPos)
        {
            beaconActive = worldPos.HasValue && BeaconEnabled;
            if (worldPos.HasValue && beacon) beacon.transform.position = worldPos.Value;
        }

        void Update()
        {
            if (!beaconActive || beacon == null) { beaconTimer = 0.5f; return; }
            beaconTimer -= Time.deltaTime;
            if (beaconTimer <= 0f)
            {
                beaconTimer = beaconInterval;
                beacon.PlayOneShot(ping, 0.9f);
            }
        }

        static AudioClip Synth(string name, float seconds, float[] freqs, float[] starts, float decay, float gain)
        {
            const int rate = 44100;
            int n = Mathf.CeilToInt(seconds * rate);
            var data = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                int s0 = Mathf.FloorToInt(starts[k] * rate);
                for (int i = s0; i < n; i++)
                {
                    float t = (i - s0) / (float)rate;
                    float env = Mathf.Exp(-decay * t) * Mathf.Clamp01(t * 400f); // quick attack, smooth decay
                    float v = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * freqs[k] * t);
                    data[i] += v * env * gain;
                }
            }
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
