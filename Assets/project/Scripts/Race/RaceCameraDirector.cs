using System.Collections.Generic;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Broadcast-style camera: intro orbit, chase, side, front, overhead, follow a racer, orbit the winner.
    /// The auto director cuts between shots; knockdowns can trigger a quick cut to the victim.
    /// Keys: C = auto director on/off, 1-3 = follow racer, 4 chase, 5 side, 6 front, 7 overhead, 8 orbit leader.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class RaceCameraDirector : MonoBehaviour
    {
        public enum Shot { Intro, Chase, Side, Front, Overhead, Follow, Orbit }

        [Header("Director")]
        public bool autoDirector = true;
        public float minShotTime = 4.5f;
        public float maxShotTime = 7.5f;
        [Range(0f, 1f)] public float knockdownCutChance = 0.6f;

        [Header("Framing")]
        public float fieldOfView = 55f;
        public float positionSmoothTime = 0.35f;
        public float rotationSharpness = 6f;
        public Vector3 chaseOffset = new Vector3(0f, 5.5f, -10f);
        public Vector3 followOffset = new Vector3(0f, 2.4f, -5f);
        public Vector3 frontOffset = new Vector3(0f, 2.6f, 9f);
        public float sideDistance = 9.5f;
        public float overheadHeight = 22f;
        public float orbitRadius = 7f;
        public float orbitSpeed = 25f;

        public Shot CurrentShot { get; private set; } = Shot.Intro;
        public Racer CurrentTarget { get; private set; }

        static readonly Shot[] AutoSequence = { Shot.Chase, Shot.Side, Shot.Follow, Shot.Front, Shot.Chase, Shot.Overhead, Shot.Follow };

        Camera cam;
        RaceManager manager;
        float shotStarted;
        float nextCut = float.MaxValue;
        bool snapNext = true;
        Vector3 velocity;
        float orbitAngle;
        float sideSign = 1f;
        int autoIndex = -1;
        int followRotation;

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.fieldOfView = fieldOfView;
        }

        void Start()
        {
            manager = RaceManager.Instance;
            if (manager != null)
            {
                manager.StateChanged += OnStateChanged;
                manager.RaceStarted += OnRaceStarted;
                manager.RacerFinished += OnRacerFinished;
                manager.RacerKnocked += OnRacerKnocked;
                manager.RacerEliminated += OnRacerEliminated;
            }
            SetShot(Shot.Intro, null);
        }

        void OnDestroy()
        {
            if (manager != null)
            {
                manager.StateChanged -= OnStateChanged;
                manager.RaceStarted -= OnRaceStarted;
                manager.RacerFinished -= OnRacerFinished;
                manager.RacerKnocked -= OnRacerKnocked;
                manager.RacerEliminated -= OnRacerEliminated;
            }
        }

        void OnStateChanged(RaceManager.RaceState state)
        {
            if (state == RaceManager.RaceState.Countdown && autoDirector) SetShot(Shot.Chase, null);
        }

        void OnRaceStarted()
        {
            ScheduleNextCut();
        }

        void OnRacerFinished(Racer racer, int place)
        {
            if (place != 1) return;
            autoDirector = true;
            SetShot(Shot.Orbit, racer);
            nextCut = float.MaxValue;
        }

        /// <summary>Show the splash: follow the eliminated racer for a moment.</summary>
        void OnRacerEliminated(Racer racer)
        {
            if (!autoDirector || manager == null || manager.State != RaceManager.RaceState.Racing) return;
            if (CurrentShot == Shot.Follow && CurrentTarget != null && CurrentTarget.IsEliminated && Time.time - shotStarted < 1.5f) return;
            SetShot(Shot.Follow, racer);
            nextCut = Time.time + 2.8f;
        }

        void OnRacerKnocked(Racer racer)
        {
            if (!autoDirector || manager == null || manager.State != RaceManager.RaceState.Racing) return;
            if (Time.time - shotStarted < 2f || Random.value > knockdownCutChance) return;
            SetShot(Shot.Follow, racer);
            nextCut = Time.time + 3.5f;
        }

        void Update()
        {
            HandleInput();
            if (autoDirector && manager != null && manager.State == RaceManager.RaceState.Racing && Time.time >= nextCut)
                NextAutoShot();
        }

        void HandleInput()
        {
            if (RaceInput.GetKeyDown(KeyCode.C))
            {
                autoDirector = !autoDirector;
                if (autoDirector) NextAutoShot();
            }
            if (manager == null) return;
            for (int i = 0; i < 3; i++) // keys 1-3: first racers; 9: leader
            {
                if (RaceInput.GetKeyDown(KeyCode.Alpha1 + i) && i < manager.racers.Count) Manual(Shot.Follow, manager.racers[i]);
            }
            if (RaceInput.GetKeyDown(KeyCode.Alpha4)) Manual(Shot.Chase, null);
            if (RaceInput.GetKeyDown(KeyCode.Alpha5)) Manual(Shot.Side, null);
            if (RaceInput.GetKeyDown(KeyCode.Alpha6)) Manual(Shot.Front, null);
            if (RaceInput.GetKeyDown(KeyCode.Alpha7)) Manual(Shot.Overhead, null);
            if (RaceInput.GetKeyDown(KeyCode.Alpha8)) Manual(Shot.Orbit, manager.GetLeader());
        }

        void Manual(Shot shot, Racer target)
        {
            autoDirector = false;
            SetShot(shot, target);
        }

        void NextAutoShot()
        {
            autoIndex = (autoIndex + 1) % AutoSequence.Length;
            Shot shot = AutoSequence[autoIndex];
            Racer target = shot == Shot.Follow ? PickFollowTarget() : null;
            if (shot == Shot.Side) sideSign = -sideSign;
            SetShot(shot, target);
            ScheduleNextCut();
        }

        Racer PickFollowTarget()
        {
            if (manager == null || manager.racers.Count == 0) return null;
            followRotation++;
            if (followRotation % 2 == 1) return manager.GetLeader();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Racer r = manager.racers[Random.Range(0, manager.racers.Count)];
                if (r != null && !r.IsEliminated) return r;
            }
            return manager.GetLeader();
        }

        void ScheduleNextCut()
        {
            nextCut = Time.time + Random.Range(minShotTime, maxShotTime);
        }

        void SetShot(Shot shot, Racer target)
        {
            CurrentShot = shot;
            CurrentTarget = target;
            shotStarted = Time.time;
            snapNext = true;
            if (shot == Shot.Orbit && target != null)
            {
                Vector3 d = transform.position - target.transform.position;
                orbitAngle = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            }
        }

        void LateUpdate()
        {
            if (manager == null) manager = RaceManager.Instance;
            if (manager == null || manager.racers.Count == 0) return;

            ComputeShot(out Vector3 position, out Vector3 lookAt);
            float dt = Time.unscaledDeltaTime;

            if (snapNext)
            {
                transform.position = position;
                Vector3 dir = lookAt - position;
                if (dir.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                velocity = Vector3.zero;
                snapNext = false;
                return;
            }

            transform.position = Vector3.SmoothDamp(transform.position, position, ref velocity, positionSmoothTime, Mathf.Infinity, dt);
            Vector3 look = lookAt - transform.position;
            if (look.sqrMagnitude > 0.0001f)
            {
                Quaternion rot = Quaternion.LookRotation(look, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, rot, 1f - Mathf.Exp(-rotationSharpness * dt));
            }
        }

        void ComputeShot(out Vector3 position, out Vector3 lookAt)
        {
            List<Racer> racers = manager.racers;
            Vector3 pack = Vector3.zero;
            int count = 0;
            foreach (Racer r in racers)
            {
                if (r == null || r.State == Racer.RacerState.Respawning || r.IsEliminated) continue;
                pack += r.transform.position;
                count++;
            }
            Racer leader = manager.GetLeader();
            if (count > 0) pack /= count;
            else if (leader != null) pack = leader.transform.position;

            Vector3 leaderPos = leader != null ? leader.transform.position : pack;
            Vector3 focus = Vector3.Lerp(pack, leaderPos, 0.5f);
            Racer target = CurrentTarget != null ? CurrentTarget : leader;
            Vector3 targetPos = target != null ? target.transform.position : focus;

            switch (CurrentShot)
            {
                case Shot.Intro:
                {
                    float k = Mathf.Clamp01((Time.time - shotStarted) / Mathf.Max(1f, manager.introDuration + 0.5f));
                    k = k * k * (3f - 2f * k);
                    float angle = Mathf.Lerp(-70f, 25f, k);
                    Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 9f);
                    position = pack + offset + Vector3.up * 2.8f;
                    lookAt = pack + Vector3.up * 1.1f;
                    break;
                }
                case Shot.Side:
                    position = new Vector3(sideDistance * sideSign, focus.y + 3.4f, focus.z - 1.5f);
                    lookAt = focus + Vector3.up;
                    break;
                case Shot.Front:
                    position = leaderPos + frontOffset;
                    lookAt = Vector3.Lerp(leaderPos, pack, 0.35f) + Vector3.up * 1.2f;
                    break;
                case Shot.Overhead:
                    position = focus + new Vector3(0f, overheadHeight, -6f);
                    lookAt = focus + Vector3.forward * 2f;
                    break;
                case Shot.Follow:
                    position = targetPos + followOffset;
                    lookAt = targetPos + Vector3.up * 1.2f + Vector3.forward * 3f;
                    break;
                case Shot.Orbit:
                {
                    orbitAngle += orbitSpeed * Time.unscaledDeltaTime;
                    Vector3 offset = Quaternion.Euler(0f, orbitAngle, 0f) * new Vector3(0f, 0f, -orbitRadius);
                    position = targetPos + offset + Vector3.up * 2.6f;
                    lookAt = targetPos + Vector3.up * 1.1f;
                    break;
                }
                default:
                    position = focus + chaseOffset;
                    lookAt = focus + new Vector3(0f, 1f, 6f);
                    break;
            }
        }
    }
}
