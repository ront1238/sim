using System;
using ObstacleRace;

// This checks the production timing algorithm, not Rigidbody contacts or animation.
const float near = 46f, far = 62f, radius = 0.35f, braking = 16f;
Require(FerryDockTiming.HasWindow(45.45f, 0f, false, 0.02f, near, radius, 46f, 52f, braking, _ => 0f), "board at a docked deck");
Require(FerryDockTiming.HasWindow(61.38f, 0f, true, 0.02f, far, radius, 56f, 62f, braking, _ => 0f), "exit at a docked deck");
Require(!FerryDockTiming.HasWindow(45.45f, 0f, false, 0.02f, near, radius, 46f, 52f, braking, t => t * 5f), "reject a deck leaving the near shore before contact");
Require(!FerryDockTiming.HasWindow(61.38f, 0f, true, 0.02f, far, radius, 56f, 62f, braking, t => -t * 5f), "reject a deck leaving the far shore before exit");
Require(!FerryDockTiming.HasWindow(45.45f, 0f, false, 0.02f, near, radius, 51f, 57f, braking, _ => 0f), "reject a deck stranded mid-pit");

foreach (float dt in new[] { 0.01f, 0.02f, 0.033333f, 0.04f })
{
    foreach (float phase in new[] { 0f, 3f })
    {
        int boardTicks = 0, exitTicks = 0;
        int n = (int)Math.Ceiling(6f / dt);
        for (int i = 0; i < n; i++)
        {
            float now = i * dt + phase;
            float center = Center(now);
            float Predict(float offset) => Center(now + offset) - center;
            if (FerryDockTiming.HasWindow(45.45f, 0f, false, dt, near, radius, center - 3f, center + 3f, braking, Predict)) boardTicks++;
            if (FerryDockTiming.HasWindow(center + 3f - 0.62f, 0f, true, dt, far, radius, center - 3f, center + 3f, braking, Predict)) exitTicks++;
        }
        Require(boardTicks > 1 && boardTicks < n / 4, $"bounded boarding window, dt={dt} phase={phase} (ticks={boardTicks})");
        Require(exitTicks > 1 && exitTicks < n / 4, $"bounded exit window, dt={dt} phase={phase} (ticks={exitTicks})");
    }
}
Console.WriteLine("PASS: 21 ferry timing checks (stationary/closing docks, both phases, four fixed timesteps).");

static float Center(float t) => 54f + 5f * MathF.Sin(t * MathF.PI * 2f / 6f);
static void Require(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
