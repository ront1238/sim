using System;

namespace ObstacleRace
{
    /// <summary>Predicts a complete seam crossing with the same fixed-step acceleration as the racer.</summary>
    internal static class FerryDockTiming
    {
        internal const float DockTolerance = 0.13f; // smaller than the capsule's support footprint
        internal const float BoardSpeed = 4.8f;
        internal const float DockAcceleration = 16f;

        internal static bool HasWindow(float z, float speed, bool exit, float dt, float seam, float radius,
            float deckMin, float deckMax, float braking, Func<float, float> displacement)
        {
            float destination = seam + radius + 0.12f;
            float distance = 0f;
            int steps = (int)Math.Ceiling(0.7f / dt);
            for (int i = 1; i <= steps; i++)
            {
                float rate = (speed > BoardSpeed || speed < 0f ? braking : DockAcceleration) * dt;
                speed += Math.Max(-rate, Math.Min(rate, BoardSpeed - speed));
                distance += speed * dt;
                float deckDelta = displacement(i * dt);
                float min = deckMin + deckDelta;
                float max = deckMax + deckDelta;
                float predicted = z + distance + (exit ? deckDelta : 0f);
                bool supported = exit ? predicted <= max + 0.04f || predicted >= seam - 0.04f
                    : predicted <= seam + 0.04f || predicted >= min - 0.04f;
                if (!supported && (exit ? seam - max : min - seam) > DockTolerance) return false;
                if (predicted >= destination) return exit || predicted <= max - radius;
            }
            return false;
        }
    }
}
