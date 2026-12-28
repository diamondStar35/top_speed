using System;

namespace TopSpeed.Input
{
    internal static class TiltSteering
    {
        private const float Gravity = 9.80665f;
        private const float MinProjection = Gravity * 0.35f;
        private const float MinAcceleration = Gravity * 0.7f;
        private const float MaxAcceleration = Gravity * 1.3f;
        private const float DeadZone = 3f * MathF.PI / 180f;
        private const float FullSteering = 45f * MathF.PI / 180f;

        public static int Read(float x, float y, float z)
        {
            // SDL reports acceleration in m/s² with +X to the right and +Y up.
            // Near flat, gravity's projection onto the face cannot give a stable roll angle.
            var projection = x * x + y * y;
            var magnitude = projection + z * z;
            if (!float.IsFinite(magnitude) ||
                projection < MinProjection * MinProjection ||
                magnitude < MinAcceleration * MinAcceleration ||
                magnitude > MaxAcceleration * MaxAcceleration)
            {
                return 0;
            }

            // Dipping the right grip points the controller's +X axis down, so it reads negative.
            // Folding past vertical keeps the same steering direction until the grips level out.
            var roll = MathF.Atan2(-x, MathF.Abs(y));
            var steering = Math.Clamp((MathF.Abs(roll) - DeadZone) / (FullSteering - DeadZone), 0f, 1f);
            return (int)MathF.Round(MathF.CopySign(steering, roll) * 100f);
        }
    }
}
