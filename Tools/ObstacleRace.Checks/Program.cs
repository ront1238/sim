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

// ---------------------------------------------------------------- tournament flow

int flowChecks = 0;

// Normal episode: 8 -> 5 -> 3 -> 1.
Tournament.Reset();
Flow(Tournament.RoundIndex == 0 && Tournament.RoundNumber == 1 && !Tournament.IsFinal, "episode starts in the qualifier");
Flow(Tournament.QualifyTarget(8) == 5, "qualifier: top 5 of 8 go through");

bool nextAfterQualifier = RaceFlowRules.HasNextRound(true, Tournament.IsFinal, 5);
Flow(nextAfterQualifier, "qualifier with 5 qualified has a next round");
Flow(!RaceFlowRules.HasChampion(true, Tournament.IsFinal, nextAfterQualifier, 5), "no champion is crowned after the qualifier");

Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
Flow(Tournament.RoundIndex == 1 && Tournament.RoundNumber == 2 && !Tournament.IsFinal, "advance to the semi-final");
Flow(Tournament.Alive != null && Tournament.Alive.Count == 5 && Tournament.IsAlive("A") && Tournament.IsAlive("a") && !Tournament.IsAlive("F"), "only qualified racers stay alive (case-insensitive)");
Flow(Tournament.QualifyTarget(5) == 3, "semi-final: top 3 of 5 go through");

bool nextAfterSemi = RaceFlowRules.HasNextRound(true, Tournament.IsFinal, 3);
Flow(nextAfterSemi, "semi-final with 3 qualified has a next round");
Flow(!RaceFlowRules.HasChampion(true, Tournament.IsFinal, nextAfterSemi, 3), "no champion is crowned after the semi-final");

Tournament.Advance(new[] { "A", "B", "C" });
Flow(Tournament.RoundIndex == 2 && Tournament.IsFinal, "advance to the grand final");
Flow(Tournament.QualifyTarget(3) == 1, "final: only the winner qualifies");
bool nextAfterFinal = RaceFlowRules.HasNextRound(true, Tournament.IsFinal, 1);
Flow(!nextAfterFinal, "the final has no next round");
Flow(RaceFlowRules.HasChampion(true, Tournament.IsFinal, nextAfterFinal, 1), "the first finisher of the final is the champion");
Flow(!RaceFlowRules.HasChampion(false, Tournament.IsFinal, nextAfterFinal, 1), "no champion before the results screen");
Tournament.Advance(new[] { "A" });
Flow(Tournament.RoundIndex == 2, "the last round index never overflows");

// Early finish in a non-final round: no champion, no next round.
for (int round = 0; round < 2; round++)
{
    Tournament.Reset();
    if (round == 1) Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
    int racerCount = round == 0 ? 8 : 5;
    Flow(!Tournament.IsFinal, $"early-finish setup in round {round + 1} is not the final");
    int target = Tournament.QualifyTarget(racerCount);
    foreach (int finishers in new[] { 0, 1 })
    {
        int qualified = Math.Min(finishers, target);
        bool next = RaceFlowRules.HasNextRound(true, Tournament.IsFinal, qualified);
        Flow(!next, $"round {round + 1} with {finishers} finisher(s) has no next round");
        Flow(!RaceFlowRules.HasChampion(true, Tournament.IsFinal, next, finishers), $"round {round + 1} with {finishers} finisher(s) declares no champion");
    }
}

// Final with two participants (reached from a three-racer semi-final).
Tournament.Reset();
Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
Flow(Tournament.QualifyTarget(5) == 3, "five-racer semi-final still qualifies the configured top 3");
Tournament.Advance(new[] { "A", "B" });
Flow(Tournament.IsFinal && Tournament.Alive.Count == 2, "two racers can reach the final");
Flow(Tournament.QualifyTarget(2) == 1, "a two-racer final still qualifies only the winner");
Flow(RaceFlowRules.HasChampion(true, Tournament.IsFinal, false, 1), "the first finisher of a two-racer final is the champion");
Flow(!RaceFlowRules.HasChampion(true, Tournament.IsFinal, false, 0), "a two-racer final without finishers declares no champion");

// Two-racer semi-final: both go through, otherwise the episode could end without a final.
Tournament.Reset();
Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
Flow(Tournament.QualifyTarget(2) == 2, "a two-racer semi-final lets both racers through");
Flow(RaceFlowRules.HasNextRound(true, Tournament.IsFinal, 2), "a two-racer semi-final has a next round");
Tournament.Advance(new[] { "A", "B" });
Flow(Tournament.IsFinal && Tournament.Alive.Count == 2, "both semi-finalists reach the final");

// Small fields in a non-final round: never eliminate everybody, always qualify the lone racer.
Tournament.Reset();
Flow(Tournament.QualifyTarget(2) == 2, "a two-racer qualifier lets both through");
Flow(Tournament.QualifyTarget(3) == 2, "a three-racer qualifier keeps two places");
Flow(Tournament.QualifyTarget(1) == 1, "a lone racer cannot be eliminated in a non-final round");
Flow(Tournament.QualifyTarget(0) == 1, "an empty field still reports one qualification place");
Flow(!RaceFlowRules.HasNextRound(true, false, 1), "a single qualifier is not enough for a next round");

// Single race (tournament mode off): the winner is still the champion on the results screen.
Flow(RaceFlowRules.HasChampion(true, true, false, 1), "a single-race winner is the champion");
Flow(!RaceFlowRules.HasNextRound(false, false, 8), "single race mode never schedules a next round");

// Continue()/Restart() guards: a repeated call while the scene loads must not advance twice.
bool loading = false;
Flow(RaceFlowRules.CanContinue(true, loading), "Continue() on the results screen is accepted");
loading = true; // ReloadScene() sets this synchronously on the first call
Flow(!RaceFlowRules.CanContinue(true, loading), "a repeated Continue() while loading is rejected");
Flow(!RaceFlowRules.CanContinue(false, false), "Continue() outside the results screen is rejected");
Flow(RaceFlowRules.CanRestart(false) && !RaceFlowRules.CanRestart(true), "Restart() is rejected only while loading");

Tournament.Reset();
loading = false;
if (RaceFlowRules.CanContinue(true, loading))
{
    Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
    loading = true; // ReloadScene()
}
if (RaceFlowRules.CanContinue(true, loading))
{
    Tournament.Advance(new[] { "A", "B", "C", "D", "E" });
    loading = true;
}
Flow(Tournament.RoundIndex == 1, "a repeated Continue() does not skip a round");

Console.WriteLine($"PASS: {flowChecks} tournament flow checks (normal episode, early finish, two-racer final, duplicate Continue/Restart).");

static float Center(float t) => 54f + 5f * MathF.Sin(t * MathF.PI * 2f / 6f);
static void Require(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
void Flow(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    flowChecks++;
}
