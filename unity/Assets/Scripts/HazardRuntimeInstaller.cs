using IwGcs.Data;
using IwGcs.Playback;
using IwGcs.UI;
using UnityEngine;

namespace IwGcs
{
    public static class HazardRuntimeInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var clock = Object.FindAnyObjectByType<PlaybackClock>();
            if (clock == null || clock.GetComponent<HazardDetectionStore>() != null) return;
            clock.gameObject.AddComponent<HazardDetectionStore>();
            clock.gameObject.AddComponent<HazardVideoPanel>();
        }
    }
}
