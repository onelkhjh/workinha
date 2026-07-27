using System;
using System.IO;
using UnityEngine;

namespace IwGcs.Data
{
    [Serializable]
    public sealed class SessionManifest
    {
        public string schema_version;
        public string session_id;
        public string source_type;
        public string platform_type;
        public SessionManifestTime time;
        public SessionManifestCoordinates coordinates;
        public SessionManifestTelemetry telemetry;
        public SessionManifestFile[] files;

        public static SessionManifest ParseAndValidate(string json)
        {
            SessionManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<SessionManifest>(json);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException("session-manifest.json is not valid JSON.", exception);
            }

            if (manifest == null)
                throw new FormatException("session-manifest.json is empty.");
            var versionParts = (manifest.schema_version ?? string.Empty).Split('.');
            if (versionParts.Length != 3 || versionParts[0] != "1")
                throw new FormatException($"Unsupported session schema_version '{manifest.schema_version}'.");
            if (string.IsNullOrWhiteSpace(manifest.session_id) ||
                string.IsNullOrWhiteSpace(manifest.source_type) ||
                string.IsNullOrWhiteSpace(manifest.platform_type))
                throw new FormatException("Session identity and source fields are required.");
            if (manifest.time == null || manifest.time.basis != "utc_unix_ns" ||
                manifest.time.start_ns <= 0 || manifest.time.end_ns < manifest.time.start_ns)
                throw new FormatException("Session UTC time range is invalid.");
            if (manifest.time.sync_quality != "exact" && manifest.time.sync_quality != "metadata" &&
                manifest.time.sync_quality != "estimated" && manifest.time.sync_quality != "unknown")
                throw new FormatException("Session sync_quality is invalid.");
            if (manifest.coordinates == null || manifest.coordinates.geodetic != "WGS84" ||
                manifest.coordinates.local != "ENU" ||
                manifest.coordinates.unity_mapping != "x=east,y=up,z=north")
                throw new FormatException("Session coordinate contract is unsupported.");
            var origin = manifest.coordinates.origin_wgs84;
            if (origin == null || !IsFinite(origin.latitude_deg) || !IsFinite(origin.longitude_deg) ||
                !IsFinite(origin.altitude_m) || origin.latitude_deg < -90.0 || origin.latitude_deg > 90.0 ||
                origin.longitude_deg < -180.0 || origin.longitude_deg > 180.0 ||
                string.IsNullOrWhiteSpace(origin.altitude_reference))
                throw new FormatException("Session WGS84 origin is missing or invalid.");
            if (manifest.files == null || manifest.files.Length == 0)
                throw new FormatException("Session file index is empty.");

            var telemetryFile = manifest.FindFile("telemetry");
            ValidateRelativePath(telemetryFile.path);
            if (telemetryFile.format != "csv" || !IsSha256(telemetryFile.sha256))
                throw new FormatException("Telemetry file format or SHA-256 is invalid.");
            if (manifest.telemetry == null || manifest.telemetry.file != telemetryFile.path ||
                !string.Equals(manifest.telemetry.sha256, telemetryFile.sha256, StringComparison.Ordinal))
                throw new FormatException("Telemetry metadata does not match the file index.");
            return manifest;
        }

        public SessionManifestFile FindFile(string role)
        {
            foreach (var file in files)
            {
                if (file != null && file.role == role)
                    return file;
            }
            throw new FormatException($"Session file role '{role}' is missing.");
        }

        private static void ValidateRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains("\\") || path.Contains(":"))
                throw new FormatException("Session file path must be a package-relative POSIX path.");
            foreach (var part in path.Split('/'))
            {
                if (part == ".." || part == "." || part.Length == 0)
                    throw new FormatException("Session file path contains an unsafe segment.");
            }
        }

        private static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64)
                return false;
            foreach (var character in value)
            {
                if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')))
                    return false;
            }
            return true;
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    [Serializable] public sealed class SessionManifestTime { public string basis; public long start_ns; public long end_ns; public string sync_quality; }
    [Serializable] public sealed class SessionManifestCoordinates
    {
        public string local;
        public string geodetic;
        public string unity_mapping;
        public SessionManifestWgs84Origin origin_wgs84;
    }
    [Serializable] public sealed class SessionManifestWgs84Origin
    {
        public double latitude_deg;
        public double longitude_deg;
        public double altitude_m;
        public string altitude_reference;
    }
    [Serializable] public sealed class SessionManifestTelemetry { public string file; public string sha256; }
    [Serializable] public sealed class SessionManifestFile { public string role; public string path; public string format; public string sha256; }
}
