using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace IwGcs.Data
{
    public sealed class SessionDataSource : MonoBehaviour, IDataSource
    {
        [SerializeField] private string manifestRelativePath = "Session/session-manifest.json";

        private readonly List<TelemetrySample> telemetry = new();
        private SessionManifest loadedManifest;

        public DataSourceStatus Status { get; private set; }
        public string ErrorMessage { get; private set; }
        public long AvailableStartTimeNs => telemetry.Count == 0 ? 0L : telemetry[0].SessionTimeNs;
        public long AvailableEndTimeNs => telemetry.Count == 0 ? 0L : telemetry[^1].SessionTimeNs;

        public event Action AvailabilityChanged;

        public IEnumerator Initialize()
        {
            if (Status == DataSourceStatus.Ready)
                yield break;
            if (Status == DataSourceStatus.Loading)
            {
                while (Status == DataSourceStatus.Loading)
                    yield return null;
                yield break;
            }

            Status = DataSourceStatus.Loading;
            ErrorMessage = null;
            var manifestPath = CombineUri(Application.streamingAssetsPath, manifestRelativePath);
            using var manifestRequest = UnityWebRequest.Get(manifestPath);
            yield return manifestRequest.SendWebRequest();
            if (manifestRequest.result != UnityWebRequest.Result.Success)
            {
                Fail($"Failed to load session manifest: {manifestRequest.error}");
                yield break;
            }

            SessionManifest manifest;
            try
            {
                manifest = SessionManifest.ParseAndValidate(manifestRequest.downloadHandler.text);
            }
            catch (FormatException exception)
            {
                Fail($"Failed to validate session manifest: {exception.Message}");
                yield break;
            }

            var telemetryEntry = manifest.FindFile("telemetry");
            var manifestDirectory = manifestPath.Substring(0, manifestPath.LastIndexOf('/') + 1);
            using var telemetryRequest = UnityWebRequest.Get(manifestDirectory + telemetryEntry.path);
            yield return telemetryRequest.SendWebRequest();
            if (telemetryRequest.result != UnityWebRequest.Result.Success)
            {
                Fail($"Failed to load session telemetry: {telemetryRequest.error}");
                yield break;
            }

            try
            {
                var actualHash = Sha256(telemetryRequest.downloadHandler.data);
                if (!string.Equals(actualHash, telemetryEntry.sha256, StringComparison.Ordinal))
                    throw new FormatException("telemetry.csv SHA-256 does not match the manifest.");
                var loaded = TelemetryCsv.Parse(telemetryRequest.downloadHandler.text);
                ValidateTimeline(loaded);
                ValidateManifestRange(manifest, loaded);
                telemetry.Clear();
                telemetry.AddRange(loaded);
                loadedManifest = manifest;
                Status = DataSourceStatus.Ready;
                AvailabilityChanged?.Invoke();
            }
            catch (FormatException exception)
            {
                Fail($"Failed to parse telemetry: {exception.Message}");
            }
        }

        public bool TryGetTelemetryAtOrBefore(long sessionTimeNs, out TelemetrySample sample)
        {
            sample = default;
            if (Status != DataSourceStatus.Ready || telemetry.Count == 0 || sessionTimeNs < telemetry[0].SessionTimeNs)
                return false;

            var index = UpperBound(sessionTimeNs) - 1;
            sample = telemetry[index];
            return true;
        }

        public bool TryGetOriginWgs84(out Wgs84Origin origin)
        {
            origin = default;
            var source = loadedManifest?.coordinates?.origin_wgs84;
            if (Status != DataSourceStatus.Ready || source == null)
                return false;

            origin = new Wgs84Origin(
                source.latitude_deg,
                source.longitude_deg,
                source.altitude_m,
                source.altitude_reference);
            return true;
        }

        public void CopyTelemetryRange(long startTimeNs, long endTimeNs, List<TelemetrySample> destination)
        {
            if (destination == null)
                throw new ArgumentNullException(nameof(destination));
            destination.Clear();
            if (Status != DataSourceStatus.Ready || startTimeNs > endTimeNs || telemetry.Count == 0)
                return;

            var startIndex = LowerBound(startTimeNs);
            var endIndex = UpperBound(endTimeNs);
            for (var index = startIndex; index < endIndex; index++)
                destination.Add(telemetry[index]);
        }

        private int LowerBound(long sessionTimeNs)
        {
            var low = 0;
            var high = telemetry.Count;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (telemetry[middle].SessionTimeNs < sessionTimeNs)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        private int UpperBound(long sessionTimeNs)
        {
            var low = 0;
            var high = telemetry.Count;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (telemetry[middle].SessionTimeNs <= sessionTimeNs)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        private void Fail(string message)
        {
            telemetry.Clear();
            loadedManifest = null;
            ErrorMessage = message;
            Status = DataSourceStatus.Failed;
        }

        private static string CombineUri(string root, string relativePath) =>
            root.TrimEnd('/', '\\') + "/" + relativePath.Replace('\\', '/').TrimStart('/');

        private static string Sha256(byte[] content)
        {
            using var algorithm = SHA256.Create();
            return BitConverter.ToString(algorithm.ComputeHash(content)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void ValidateManifestRange(SessionManifest manifest, IReadOnlyList<TelemetrySample> samples)
        {
            if (samples.Count == 0)
                throw new FormatException("telemetry.csv has no samples.");
            if (samples[0].TimestampNs != manifest.time.start_ns || samples[^1].TimestampNs != manifest.time.end_ns)
                throw new FormatException("Telemetry timestamp range does not match the manifest.");
        }

        private static void ValidateTimeline(IReadOnlyList<TelemetrySample> samples)
        {
            for (var index = 0; index < samples.Count; index++)
            {
                if (samples[index].SessionTimeNs < 0L)
                    throw new FormatException($"session_time_ns is negative at row {index + 2}.");
                if (index > 0 && samples[index].SessionTimeNs < samples[index - 1].SessionTimeNs)
                    throw new FormatException($"telemetry.csv is not sorted at row {index + 2}.");
            }
        }
    }
}
