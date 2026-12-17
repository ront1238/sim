using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ObstacleRace
{
    /// <summary>
    /// Race flow: Intro -> Countdown -> Racing -> Finishing (after the first finisher) -> Results.
    /// Keeps the finish order, eliminations (water), standings, slow motion on the winning moment,
    /// the round / qualification logic of the episode (see <see cref="Tournament"/>) and restart.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class RaceManager : MonoBehaviour
    {
        public enum RaceState { Intro, Countdown, Racing, Finishing, Results }

        public static RaceManager Instance { get; private set; }

        [Header("Track")]
        public float[] lanes = { -4.5f, -3f, -1.5f, 0f, 1.5f, 3f, 4.5f };
        public float startZ = -6f;
        public float finishZ = 214f;
        public float killY = -5f;

        [Header("Flow")]
        public float introDuration = 4f;
        public float nextRoundIntroDuration = 3f;
        public int countdownFrom = 3;
        [Range(0.05f, 1f)] public float winnerSlowMotion = 0.35f;
        public float slowMotionDuration = 1.5f;
        public float maxWaitAfterWinner = 20f;
        public float resultsDelay = 2.5f;
        [Tooltip("Several rounds with qualification (8 -> 5 -> 3 -> winner). Off = single race.")]
        public bool tournamentMode = true;
        [Tooltip("Results switch to the next round automatically after this many seconds (0 = wait for Enter / button).")]
        public float autoNextRoundDelay = 12f;

        [Header("References")]
        public List<Racer> racers = new List<Racer>();
        public StartGate startGate;
        public ParticleSystem[] finishEffects;

        public RaceState State { get; private set; } = RaceState.Intro;
        /// <summary>True while racers should still be running; the results screen is no longer an active race.</summary>
        public bool IsRaceActive => State == RaceState.Racing || State == RaceState.Finishing;
        public IReadOnlyList<Racer> FinishOrder => finishOrder;
        public IReadOnlyList<Racer> EliminatedOrder => eliminatedOrder;
        public Racer Winner => finishOrder.Count > 0 ? finishOrder[0] : null;
        public int QualifyTarget { get; private set; } = 1;
        public bool IsFinalRound => !tournamentMode || Tournament.IsFinal;
        public int RoundNumber => tournamentMode ? Tournament.RoundNumber : 1;
        public int RoundCount => tournamentMode ? Tournament.RoundCount : 1;
        public string RoundName => tournamentMode ? Tournament.RoundName : "RACE";
        /// <summary>A next round follows these results (at least two qualified racers).</summary>
        public bool HasNextRound => RaceFlowRules.HasNextRound(tournamentMode, Tournament.IsFinal, QualifiedCount);
        /// <summary>Winner of the whole episode once the final is decided (null otherwise, including early-ended rounds).</summary>
        public Racer Champion
        {
            get
            {
                if (!RaceFlowRules.HasChampion(State == RaceState.Results, IsFinalRound, HasNextRound, finishOrder.Count)) return null;
                return finishOrder[0];
            }
        }
        public float ResultsRealtime { get; private set; }
        public int QualifiedCount => Mathf.Min(finishOrder.Count, QualifyTarget);

        public float RaceTime
        {
            get
            {
                if (State == RaceState.Intro || State == RaceState.Countdown) return 0f;
                if (State == RaceState.Results) return resultsTime - raceStartTime;
                return Time.time - raceStartTime;
            }
        }

        public event Action<RaceState> StateChanged;
        public event Action<int> CountdownTick;
        public event Action RaceStarted;
        public event Action<Racer, int> RacerFinished;
        public event Action<Racer> RacerKnocked;
        public event Action<Racer> RacerEliminated;
        public event Action ResultsShown;

        readonly List<Racer> finishOrder = new List<Racer>();
        readonly List<Racer> eliminatedOrder = new List<Racer>();
        readonly List<Racer> standingsBuffer = new List<Racer>();
        float raceStartTime;
        float resultsTime;
        float defaultFixedDeltaTime;
        bool skipIntro;
        bool finishing;
        bool loading;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Time.timeScale = 1f;
            defaultFixedDeltaTime = Time.fixedDeltaTime;

            racers.RemoveAll(r => r == null);
            if (racers.Count == 0)
            {
                racers.AddRange(FindObjectsByType<Racer>(FindObjectsSortMode.None));
                racers.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            }

            if (tournamentMode)
            {
                // racers knocked out in previous rounds sit this round out
                for (int i = racers.Count - 1; i >= 0; i--)
                {
                    if (Tournament.IsAlive(racers[i].displayName)) continue;
                    racers[i].gameObject.SetActive(false);
                    racers.RemoveAt(i);
                }
                QualifyTarget = Tournament.QualifyTarget(racers.Count);
                Tournament.MarkEpisodeStart(Time.realtimeSinceStartup);
            }
            else
            {
                QualifyTarget = 1;
            }
        }

        void Start()
        {
            StartCoroutine(Flow());
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
                if (defaultFixedDeltaTime > 0f) Time.fixedDeltaTime = defaultFixedDeltaTime;
            }
        }

        void Update()
        {
            if (RaceInput.GetKeyDown(KeyCode.R)) Restart();
            bool confirm = RaceInput.GetKeyDown(KeyCode.Space) || RaceInput.GetKeyDown(KeyCode.Return);
            if (State == RaceState.Intro && confirm) skipIntro = true;
            if (State == RaceState.Results)
            {
                if (confirm) Continue();
                else if (HasNextRound && autoNextRoundDelay > 0f && Time.realtimeSinceStartup - ResultsRealtime >= autoNextRoundDelay) Continue();
            }
        }

        IEnumerator Flow()
        {
            SetState(RaceState.Intro);
            float duration = tournamentMode && Tournament.RoundIndex > 0 ? nextRoundIntroDuration : introDuration;
            float t = 0f;
            while (t < duration && !skipIntro)
            {
                t += Time.deltaTime;
                yield return null;
            }

            SetState(RaceState.Countdown);
            for (int i = countdownFrom; i > 0; i--)
            {
                CountdownTick?.Invoke(i);
                yield return new WaitForSeconds(1f);
            }
            CountdownTick?.Invoke(0);

            if (startGate != null) startGate.Open();
            raceStartTime = Time.time;
            SetState(RaceState.Racing);
            foreach (Racer racer in racers)
            {
                if (racer != null) racer.StartRunning();
            }
            RaceStarted?.Invoke();
            // An empty roster (or everybody filtered out by the tournament) must never leave Racing
            // without finish/elimination events: finish the round through the normal results flow.
            if (racers.Count == 0) BeginFinishing(false);
        }

        public void NotifyFinish(Racer racer)
        {
            if (racer == null || racer.HasFinished || racer.IsEliminated) return;
            if (State != RaceState.Racing && State != RaceState.Finishing) return;

            finishOrder.Add(racer);
            int place = finishOrder.Count;
            racer.Finish(place, Time.time - raceStartTime);
            RacerFinished?.Invoke(racer, place);

            if (place == 1)
            {
                if (finishEffects != null)
                {
                    foreach (ParticleSystem fx in finishEffects)
                    {
                        if (fx != null) fx.Play(true);
                    }
                }
                BeginFinishing(true);
            }
        }

        public void NotifyKnocked(Racer racer)
        {
            RacerKnocked?.Invoke(racer);
        }

        public void NotifyEliminated(Racer racer)
        {
            if (racer == null || eliminatedOrder.Contains(racer)) return;
            eliminatedOrder.Add(racer);
            RacerEliminated?.Invoke(racer);
            // everybody left is out: end the round even without a winner
            if (State == RaceState.Racing && ActiveCount() == 0) BeginFinishing(false);
        }

        void BeginFinishing(bool slowMotion)
        {
            if (finishing) return;
            finishing = true;
            SetState(RaceState.Finishing);
            StartCoroutine(FinishSequence(slowMotion));
        }

        public int ActiveCount()
        {
            int n = 0;
            foreach (Racer r in racers)
            {
                if (r != null && !r.HasFinished && !r.IsEliminated) n++;
            }
            return n;
        }

        bool RoundComplete()
        {
            if (ActiveCount() == 0) return true;
            return !IsFinalRound && finishOrder.Count >= QualifyTarget;
        }

        IEnumerator FinishSequence(bool slowMotion)
        {
            if (slowMotion && winnerSlowMotion < 0.999f && slowMotionDuration > 0f)
            {
                SetTimeScale(winnerSlowMotion);
                yield return new WaitForSecondsRealtime(slowMotionDuration);
                SetTimeScale(1f);
            }

            float waited = 0f;
            while (!RoundComplete() && waited < maxWaitAfterWinner)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            yield return new WaitForSeconds(resultsDelay);
            resultsTime = Time.time;
            ResultsRealtime = Time.realtimeSinceStartup;
            foreach (Racer racer in racers)
            {
                if (racer != null) racer.ParkForResults();
            }
            SetState(RaceState.Results);
            ResultsShown?.Invoke();
        }

        /// <summary>Qualified in this round (finished inside the qualification places).</summary>
        public bool IsQualified(Racer racer)
        {
            return racer != null && racer.HasFinished && racer.Place <= QualifyTarget;
        }

        /// <summary>Results screen action: next round, or a new episode after the final.</summary>
        public void Continue()
        {
            if (!RaceFlowRules.CanContinue(State == RaceState.Results, loading)) return;
            if (!HasNextRound)
            {
                Restart();
                return;
            }
            List<string> qualified = new List<string>();
            foreach (Racer r in finishOrder)
            {
                if (IsQualified(r)) qualified.Add(r.displayName);
            }
            Tournament.Advance(qualified);
            ReloadScene();
        }

        /// <summary>Restart the whole episode from round 1.</summary>
        public void Restart()
        {
            if (!RaceFlowRules.CanRestart(loading)) return;
            Tournament.Reset();
            ReloadScene();
        }

        void ReloadScene()
        {
            if (loading) return;
            loading = true;
            SetTimeScale(1f);
            Scene scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
            else SceneManager.LoadScene(scene.name);
        }

        void SetTimeScale(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = defaultFixedDeltaTime * scale;
        }

        void SetState(RaceState state)
        {
            State = state;
            StateChanged?.Invoke(state);
        }

        public float GetProgress(Vector3 position)
        {
            return Mathf.InverseLerp(startZ, finishZ, position.z);
        }

        public float NearestLane(float x)
        {
            if (lanes == null || lanes.Length == 0) return x;
            float best = lanes[0];
            foreach (float lane in lanes)
            {
                if (Mathf.Abs(lane - x) < Mathf.Abs(best - x)) best = lane;
            }
            return best;
        }

        /// <summary>Finished racers in finish order, then racers still running by distance, then the eliminated (latest first).</summary>
        public void GetStandings(List<Racer> result)
        {
            result.Clear();
            result.AddRange(finishOrder);
            standingsBuffer.Clear();
            foreach (Racer racer in racers)
            {
                if (racer != null && !racer.HasFinished && !racer.IsEliminated) standingsBuffer.Add(racer);
            }
            standingsBuffer.Sort((a, b) => b.transform.position.z.CompareTo(a.transform.position.z));
            result.AddRange(standingsBuffer);
            for (int i = eliminatedOrder.Count - 1; i >= 0; i--)
            {
                if (eliminatedOrder[i] != null && !result.Contains(eliminatedOrder[i])) result.Add(eliminatedOrder[i]);
            }
        }

        public Racer GetLeader()
        {
            if (finishOrder.Count > 0) return finishOrder[0];
            Racer leader = null;
            foreach (Racer racer in racers)
            {
                if (racer == null || racer.IsEliminated) continue;
                if (leader == null || racer.transform.position.z > leader.transform.position.z) leader = racer;
            }
            return leader;
        }
    }
}
