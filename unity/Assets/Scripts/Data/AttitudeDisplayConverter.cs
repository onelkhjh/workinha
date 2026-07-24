using System;

namespace IwGcs.Data
{
    public static class AttitudeDisplayConverter
    {
        public static bool TryConvert(TelemetrySample sample, out AttitudeRpy attitude)
        {
            attitude = default;
            if (!sample.OrientationValid)
                return false;

            var x = (double)sample.Orientation.x;
            var y = (double)sample.Orientation.y;
            var z = (double)sample.Orientation.z;
            var w = (double)sample.Orientation.w;
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z) || !double.IsFinite(w))
                return false;

            var norm = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (norm < 1e-12)
                return false;
            x /= norm;
            y /= norm;
            z /= norm;
            w /= norm;

            // Display-only intrinsic ZYX roll-pitch-yaw for the declared body-to-ENU xyzw quaternion.
            var roll = Math.Atan2(2d * (w * x + y * z), 1d - 2d * (x * x + y * y));
            var pitchInput = Math.Clamp(2d * (w * y - z * x), -1d, 1d);
            var pitch = Math.Asin(pitchInput);
            var yaw = Math.Atan2(2d * (w * z + x * y), 1d - 2d * (y * y + z * z));
            attitude = new AttitudeRpy(roll, pitch, yaw);
            return true;
        }
    }
}
