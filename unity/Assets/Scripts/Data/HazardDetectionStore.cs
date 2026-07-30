using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace IwGcs.Data
{
    public sealed class HazardDetectionStore : MonoBehaviour
    {
        [SerializeField] private string relativePath = "HazardSession/detections.json";
        [SerializeField, Min(0.05f)] private float sampleHoldSeconds = 0.55f;
        public HazardDetectionFile Data { get; private set; }
        public string ErrorMessage { get; private set; }
        public bool IsReady => Data != null;

        private IEnumerator Start()
        {
            var uri = Application.streamingAssetsPath.TrimEnd('/', '\\') + "/" + relativePath;
            using var request = UnityWebRequest.Get(uri);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) { Fail(request.error); yield break; }
            try { var parsed = JsonUtility.FromJson<HazardDetectionFile>(request.downloadHandler.text); Validate(parsed); Data = parsed; }
            catch (Exception exception) when (exception is ArgumentException or FormatException) { Fail(exception.Message); }
        }

        public bool TryGetSample(long timeNs, out HazardDetectionSample sample)
        {
            sample = null; var items = Data?.samples;
            if (items == null || items.Length == 0) return false;
            var low = 0; var high = items.Length;
            while (low < high) { var middle = low + (high - low) / 2; if (items[middle].session_time_ns <= timeNs) low = middle + 1; else high = middle; }
            if (low == 0) return false;
            sample = items[low - 1];
            return timeNs - sample.session_time_ns <= sampleHoldSeconds * 1_000_000_000L;
        }

        private void Fail(string message) { ErrorMessage = message; Debug.LogWarning($"Hazard AI unavailable; base playback continues: {message}", this); }
        private static void Validate(HazardDetectionFile data)
        {
            if (data == null || data.schema_version != "1.0.0" || data.time_basis != "session_time_ns") throw new FormatException("Unsupported hazard detection contract.");
            if (data.video == null || string.IsNullOrWhiteSpace(data.video.path) || data.video.duration_ns <= 0) throw new FormatException("Video metadata is missing.");
            long previous = -1;
            foreach (var sample in data.samples ?? Array.Empty<HazardDetectionSample>())
            {
                if (sample == null || sample.session_time_ns < previous) throw new FormatException("Samples are not sorted."); previous = sample.session_time_ns;
                foreach (var item in sample.objects ?? Array.Empty<HazardObject>()) if (item?.bounding_box == null || !item.bounding_box.IsNormalized) throw new FormatException("Invalid normalized bbox.");
            }
        }
    }
}
