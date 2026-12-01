using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ObstacleRace
{
    /// <summary>
    /// Race flow: Intro -> Countdown -> Racing -> Finishing (after the winner) -> Results.
    /// Keeps the finish order, standings, slow motion on the winning moment and restart.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class RaceManager : MonoBehaviour
    {
        public enum RaceState { Intro, Countdown, Racing, Finishing, Results }

        public static RaceManager Instance { get; private set; }

        [Header("Track")]
        public float[] lanes = { -4f, -2f, 0f, 2f, 4f };
        public float startZ = -6f;
        public float finishZ = 136.5f;
        public float killY = -5f;

        [Header("Flow")]
        public float introDuration = 4f;
        public int countdownFrom = 3;
        [Range(0.05f, 1f)] public float winnerSlowMotion = 0.35f;
        public float slowMotionDuration = 1.5f;
        public float maxWaitAfterWinner = 20f;
        public float resultsDelay = 2.5f;

        [Header("References")]
        public List<Racer> racers = new List<Racer>();
        public StartGate startGate;
        public ParticleSystem[] finishEffects;

        public RaceState State { get; private set; } = RaceState.Intro;
        public bool IsRaceActive => State == RaceState.Racing || State == RaceState.Finishing || State == RaceState.Results;
        public IReadOnlyList<Racer> FinishOrder => finishOrder;
        public Racer Winner => finishOrder.Count > 0 ? finishOrder[0] : null;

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
        public event Action ResultsShown;

        readonly List<Racer> finishOrder = new List<Racer>();
        readonly List<Racer> standingsBuffer = new List<Racer>();
        float raceStartTime;
        float resultsTime;
        float defaultFixedDeltaTime;
        bool skipIntro;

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
            if (State == RaceState.Intro && (RaceInput.GetKeyDown(KeyCode.Space) || RaceInput.GetKeyDown(KeyCode.Return))) skipIntro = true;
        }

        IEnumerator Flow()
        {
            SetState(RaceState.Intro);
            float t = 0f;
            while (t < introDuration && !skipIntro)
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
        }

        public void NotifyFinish(Racer racer)
        {
            if (racer == null || racer.HasFinished) return;
            if (State != RaceState.Racing && State != RaceState.Finishing) return;

            finishOrder.Add(racer);
            int place = finishOrder.Count;
            racer.Finish(place, Time.time - raceStartTime);
            RacerFinished?.Invoke(racer, place);

            if (place == 1)
            {
                SetState(RaceState.Finishing);
                if (finishEffects != null)
                {
                    foreach (ParticleSystem fx in finishEffects)
                    {
                        if (fx != null) fx.Play(true);
                    }
                }
                StartCoroutine(FinishSequence());
            }
        }

        public void NotifyKnocked(Racer racer)
        {
            RacerKnocked?.Invoke(racer);
        }

        IEnumerator FinishSequence()
        {
            if (winnerSlowMotion < 0.999f && slowMotionDuration > 0f)
            {
                SetTimeScale(winnerSlowMotion);
                yield return new WaitForSecondsRealtime(slowMotionDuration);
                SetTimeScale(1f);
            }

            float waited = 0f;
            while (finishOrder.Count < racers.Count && waited < maxWaitAfterWinner)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            yield return new WaitForSeconds(resultsDelay);
            resultsTime = Time.time;
            SetState(RaceState.Results);
            ResultsShown?.Invoke();
        }

        public void Restart()
        {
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

        /// <summary>Finished racers in finish order, then the rest by distance.</summary>
        public void GetStandings(List<Racer> result)
        {
            result.Clear();
            result.AddRange(finishOrder);
            standingsBuffer.Clear();
            foreach (Racer racer in racers)
            {
                if (racer != null && !racer.HasFinished) standingsBuffer.Add(racer);
            }
            standingsBuffer.Sort((a, b) => b.transform.position.z.CompareTo(a.transform.position.z));
            result.AddRange(standingsBuffer);
        }

        public Racer GetLeader()
        {
            if (finishOrder.Count > 0) return finishOrder[0];
            Racer leader = null;
            foreach (Racer racer in racers)
            {
                if (racer == null) continue;
                if (leader == null || racer.transform.position.z > leader.transform.position.z) leader = racer;
            }
            return leader;
        }
    }
}
