using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.World.FloatingOrigin
{
    public static class WorldAltitude
    {
        public static float FromRuntimeY(float runtimeY) =>
            runtimeY - GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset.y;

        public static float ToRuntimeY(float altitudeMeters) =>
            altitudeMeters + GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset.y;
    }
}
