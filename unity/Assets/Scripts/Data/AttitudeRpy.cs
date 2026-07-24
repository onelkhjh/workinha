using System;

namespace IwGcs.Data
{
    public readonly struct AttitudeRpy
    {
        public readonly double RollRad;
        public readonly double PitchRad;
        public readonly double YawRad;

        public double RollDeg => RollRad * 180d / Math.PI;
        public double PitchDeg => PitchRad * 180d / Math.PI;
        public double YawDeg => YawRad * 180d / Math.PI;

        public AttitudeRpy(double rollRad, double pitchRad, double yawRad)
        {
            RollRad = rollRad;
            PitchRad = pitchRad;
            YawRad = yawRad;
        }
    }
}
