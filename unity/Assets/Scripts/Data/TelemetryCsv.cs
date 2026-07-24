using System;
using System.Collections.Generic;
using System.Globalization;
using IwGcs.Data;
using UnityEngine;

namespace IwGcs.Data
{
    public static class TelemetryCsv
    {
        public static List<TelemetrySample> Parse(string csv)
        {
            var samples = new List<TelemetrySample>();
            var lines = csv.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2)
                return samples;

            var header = IndexHeader(lines[0]);
            var required = new[]
            {
                "timestamp_ns", "session_time_ns", "position_valid",
                "unity_x_m", "unity_y_m", "unity_z_m",
                "epsg5186_easting_m", "epsg5186_northing_m",
                "horizontal_accuracy_m", "vertical_accuracy_m",
                "orientation_valid", "qx", "qy", "qz", "qw", "orientation_quality",
                "accelerometer_valid", "accel_x_mps2", "accel_y_mps2", "accel_z_mps2",
                "gyroscope_valid", "gyro_x_radps", "gyro_y_radps", "gyro_z_radps"
            };
            foreach (var name in required)
            {
                if (!header.ContainsKey(name))
                    throw new FormatException($"telemetry.csv is missing '{name}'.");
            }

            for (var lineIndex = 1; lineIndex < lines.Length; lineIndex++)
            {
                var cells = lines[lineIndex].Split(',');
                try
                {
                    var timestampNs = long.Parse(cells[header["timestamp_ns"]], CultureInfo.InvariantCulture);
                    var sessionTimeNs = long.Parse(cells[header["session_time_ns"]], CultureInfo.InvariantCulture);
                    var positionValid = cells[header["position_valid"]] == "1";
                    var orientationValid = cells[header["orientation_valid"]] == "1";
                    var accelerationValid = cells[header["accelerometer_valid"]] == "1";
                    var angularVelocityValid = cells[header["gyroscope_valid"]] == "1";
                    var position = positionValid
                        ? new Vector3(
                            Float(cells[header["unity_x_m"]]),
                            Float(cells[header["unity_y_m"]]),
                            Float(cells[header["unity_z_m"]]))
                        : Vector3.zero;
                    var orientation = orientationValid
                        ? new Quaternion(
                            Float(cells[header["qx"]]),
                            Float(cells[header["qy"]]),
                            Float(cells[header["qz"]]),
                            Float(cells[header["qw"]])).normalized
                        : Quaternion.identity;
                    var projectedPosition = positionValid
                        ? new Vector2(
                            Float(cells[header["epsg5186_easting_m"]]),
                            Float(cells[header["epsg5186_northing_m"]]))
                        : Vector2.zero;
                    var acceleration = accelerationValid
                        ? new Vector3(
                            Float(cells[header["accel_x_mps2"]]),
                            Float(cells[header["accel_y_mps2"]]),
                            Float(cells[header["accel_z_mps2"]]))
                        : Vector3.zero;
                    var angularVelocity = angularVelocityValid
                        ? new Vector3(
                            Float(cells[header["gyro_x_radps"]]),
                            Float(cells[header["gyro_y_radps"]]),
                            Float(cells[header["gyro_z_radps"]]))
                        : Vector3.zero;
                    samples.Add(new TelemetrySample(
                        timestampNs,
                        sessionTimeNs,
                        positionValid,
                        position,
                        projectedPosition,
                        positionValid ? Float(cells[header["horizontal_accuracy_m"]]) : float.NaN,
                        positionValid ? Float(cells[header["vertical_accuracy_m"]]) : float.NaN,
                        orientationValid,
                        orientation,
                        cells[header["orientation_quality"]].Trim(),
                        accelerationValid,
                        acceleration,
                        angularVelocityValid,
                        angularVelocity));
                }
                catch (Exception exception) when (exception is FormatException || exception is IndexOutOfRangeException)
                {
                    throw new FormatException($"Invalid telemetry row {lineIndex + 1}.", exception);
                }
            }
            return samples;
        }

        private static Dictionary<string, int> IndexHeader(string line)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            var cells = line.Split(',');
            for (var index = 0; index < cells.Length; index++)
                result[cells[index].Trim()] = index;
            return result;
        }

        private static float Float(string value) =>
            float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
