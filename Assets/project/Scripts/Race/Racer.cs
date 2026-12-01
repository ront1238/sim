using System.Collections;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// AI racer: runs along +Z, picks lanes to avoid barriers and overtake slower racers,
    /// waits for moving platforms, gets knocked down by hazards (Fall -> GetUp -> Running),
    /// respawns at the last checkpoint after falling off the course.
    /// The prefab pivot is at the feet.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public class Racer : MonoBehaviour
    {
        public enum RacerState { Idle, Running, Knocked, Respawning, Finished }

        [Header("Identity")]
        public string displayName = "Racer";
        public Color color = Color.white;

        [Header("Speed")]
        public float baseSpeed = 5.2f;
        [Range(0f, 0.3f)] public float speedVariance = 0.08f;
        public float variationFrequency = 0.15f;
        public float acceleration = 10f;
        public float braking = 16f;
        public float lateralSpeed = 3.5f;
        public float steering = 3f;
        [Range(0f, 1f)] public float airControl = 0.25f;

        [Header("AI")]
        public float lookAhead = 6f;
        public float laneDecisionInterval = 0.2f;
        public float laneChangeCooldown = 0.7f;
        [Tooltip("Max drop the racer walks off without waiting.")]
        public float maxStepDown = 0.8f;
        [Tooltip("Max ledge the racer hops onto.")]
        public float maxStepUp = 0.3f;
        public float hopSpeed = 3.2f;
        public float maxWaitTime = 8f;

        [Header("Knockdown")]
        public float fallDuration = 1.4f;
        public float getUpDuration = 2.0f;
        public float invulnerabilityAfterRecover = 1.0f;
        public float knockedFriction = 6f;
        public float recoverBoost = 1.12f;
        public float recoverBoostDuration = 1.5f;
        public float finishRunout = 6f;

        [Header("Animation")]
        public Animator animator;
        public Transform visual;
        public string hitTrigger = "hit";
        public string runSpeedParameter = "RunSpeed";
        public string runStateName = "Running";
        public float animationReferenceSpeed = 5f;
        public float minRunAnimSpeed = 0.35f;
        public float turnSharpness = 10f;

        public RacerState State { get; private set; } = RacerState.Idle;
        public int Place { get; private set; }
        public float FinishTime { get; private set; }
        public int Knockdowns { get; private set; }
        public int Respawns { get; private set; }
        public bool HasFinished { get; private set; }
        public bool IsWaiting { get; private set; }
        public bool IsDown => State == RacerState.Knocked || State == RacerState.Respawning;
        public Vector3 Velocity => body != null ? body.linearVelocity : Vector3.zero;
        public float Progress => manager != null ? manager.GetProgress(transform.position) : transform.position.z;

        Rigidbody body;
        CapsuleCollider capsule;
        RaceManager manager;
        Checkpoint lastCheckpoint;
        Vector3 startPosition;
        float laneX;
        float nextLaneDecision;
        float laneChangeAllowedAt;
        float stateTimer;
        float invulnerableUntil;
        float boostUntil;
        float noiseSeed;
        float waitTimer;
        float stuckTimer;
        float stuckRefZ;
        float finishStopZ;
        bool grounded;
        Collider groundCollider;
        Vector3 groundPoint;
        int hitHash;
        int runSpeedHash;
        int runStateHash;
        bool hasHitParam;
        bool hasRunSpeedParam;
        readonly RaycastHit[] hits = new RaycastHit[24];

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual == null) visual = animator != null ? animator.transform : transform;
            noiseSeed = Random.Range(0f, 100f);
            startPosition = transform.position;
            laneX = transform.position.x;
            hitHash = Animator.StringToHash(hitTrigger);
            runSpeedHash = Animator.StringToHash(runSpeedParameter);
            runStateHash = Animator.StringToHash(runStateName);
        }

        void Start()
        {
            manager = RaceManager.Instance;
            if (manager != null) laneX = manager.NearestLane(transform.position.x);
            if (animator != null)
            {
                animator.applyRootMotion = false;
                if (animator.runtimeAnimatorController != null)
                {
                    foreach (AnimatorControllerParameter p in animator.parameters)
                    {
                        if (p.nameHash == hitHash && p.type == AnimatorControllerParameterType.Trigger) hasHitParam = true;
                        if (p.nameHash == runSpeedHash && p.type == AnimatorControllerParameterType.Float) hasRunSpeedParam = true;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ public API

        public void StartRunning()
        {
            if (State != RacerState.Idle) return;
            State = RacerState.Running;
            stuckTimer = 0f;
            stuckRefZ = body.position.z;
        }

        public void Finish(int place, float time)
        {
            if (HasFinished) return;
            HasFinished = true;
            Place = place;
            FinishTime = time;
            if (State != RacerState.Knocked && State != RacerState.Respawning) EnterFinished();
        }

        public void ReachCheckpoint(Checkpoint checkpoint)
        {
            if (lastCheckpoint == null || checkpoint.index >= lastCheckpoint.index) lastCheckpoint = checkpoint;
        }

        public void Respawn()
        {
            if (HasFinished || State == RacerState.Respawning) return;
            StartCoroutine(RespawnRoutine());
        }

        public void Knock(Vector3 velocityChange)
        {
            if (State != RacerState.Running) return;
            State = RacerState.Knocked;
            stateTimer = 0f;
            Knockdowns++;
            IsWaiting = false;
            Vector3 v = body.linearVelocity;
            body.linearVelocity = new Vector3(velocityChange.x, Mathf.Max(0f, v.y) + velocityChange.y, velocityChange.z);
            if (animator != null && hasHitParam) animator.SetTrigger(hitHash);
            if (manager != null) manager.NotifyKnocked(this);
        }

        // ------------------------------------------------------------------ simulation

        void FixedUpdate()
        {
            if (manager == null) manager = RaceManager.Instance;
            if (body.isKinematic) return;

            float dt = Time.fixedDeltaTime;
            Vector3 pos = body.position;

            if (manager != null && pos.y < manager.killY)
            {
                Respawn();
                return;
            }

            UpdateGround(pos);
            Vector3 v = body.linearVelocity;
            Vector3 horizontal = new Vector3(v.x, 0f, v.z);
            Vector3 surface = GetSurfaceVelocity();
            Vector3 surfaceH = new Vector3(surface.x, 0f, surface.z);
            IsWaiting = false;

            switch (State)
            {
                case RacerState.Idle:
                    horizontal = Vector3.MoveTowards(horizontal, surfaceH, braking * dt);
                    break;

                case RacerState.Running:
                {
                    if (manager != null && pos.z >= manager.finishZ) manager.NotifyFinish(this);
                    if (State != RacerState.Running) break;

                    UpdateLane(pos);
                    float target = CurrentTargetSpeed();
                    bool safe = CheckGroundAhead(pos, horizontal.magnitude, out bool hop);
                    if (!safe && grounded)
                    {
                        waitTimer += dt;
                        if (waitTimer < maxWaitTime)
                        {
                            target = 0f;
                            IsWaiting = true;
                        }
                    }
                    else
                    {
                        waitTimer = 0f;
                    }

                    float lateral = Mathf.Clamp((laneX - pos.x) * steering, -lateralSpeed, lateralSpeed);
                    Vector3 desired = new Vector3(lateral, 0f, target) + surfaceH;
                    float rate = desired.sqrMagnitude < horizontal.sqrMagnitude ? braking : acceleration;
                    if (!grounded) rate *= airControl;
                    horizontal = Vector3.MoveTowards(horizontal, desired, rate * dt);
                    if (grounded && hop && v.y < hopSpeed * 0.5f) v.y = hopSpeed;
                    UpdateStuck(pos, dt);
                    break;
                }

                case RacerState.Knocked:
                    if (manager != null && !HasFinished && pos.z >= manager.finishZ) manager.NotifyFinish(this);
                    stateTimer += dt;
                    if (grounded) horizontal = Vector3.MoveTowards(horizontal, surfaceH, knockedFriction * dt);
                    if (stateTimer >= fallDuration + getUpDuration) Recover();
                    break;

                case RacerState.Finished:
                {
                    float remaining = finishStopZ - pos.z;
                    float forward = remaining > 0f ? Mathf.Lerp(1.2f, baseSpeed * 0.6f, Mathf.Clamp01(remaining / finishRunout)) : 0f;
                    float lateral = Mathf.Clamp((laneX - pos.x) * steering, -lateralSpeed, lateralSpeed);
                    Vector3 desired = new Vector3(lateral, 0f, forward) + surfaceH;
                    horizontal = Vector3.MoveTowards(horizontal, desired, braking * 0.5f * dt);
                    break;
                }
            }

            if (grounded && surface.y < -0.1f) v.y = Mathf.Min(v.y, surface.y);
            body.linearVelocity = new Vector3(horizontal.x, v.y, horizontal.z);
        }

        void Update()
        {
            if (visual != null && State != RacerState.Knocked && State != RacerState.Respawning)
            {
                Vector3 h = Velocity;
                h.y = 0f;
                Vector3 face = Vector3.forward;
                if (State == RacerState.Finished && h.sqrMagnitude < 0.1f) face = Vector3.back;
                else if (h.sqrMagnitude > 0.25f) face = Vector3.Slerp(Vector3.forward, h.normalized, 0.6f);
                if (face.sqrMagnitude > 0.0001f)
                {
                    Quaternion target = Quaternion.LookRotation(face, Vector3.up);
                    visual.rotation = Quaternion.Slerp(visual.rotation, target, 1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
                }
            }

            if (animator != null && hasRunSpeedParam)
            {
                Vector3 h = Velocity;
                h.y = 0f;
                float animSpeed = Mathf.Clamp(h.magnitude / Mathf.Max(0.1f, animationReferenceSpeed), minRunAnimSpeed, 1.6f);
                animator.SetFloat(runSpeedHash, animSpeed, 0.15f, Time.deltaTime);
            }
        }

        void OnCollisionEnter(Collision collision) => TryHit(collision);
        void OnCollisionStay(Collision collision) => TryHit(collision);

        void TryHit(Collision collision)
        {
            if (State != RacerState.Running || Time.time < invulnerableUntil) return;
            Hazard hazard = collision.collider.GetComponentInParent<Hazard>();
            if (hazard == null || collision.contactCount == 0) return;

            ContactPoint contact = collision.GetContact(0);
            Vector3 hazardVelocity = hazard.GetPointVelocity(contact.point);
            Vector3 normal = contact.normal; // points from the hazard towards this racer
            float approach = Vector3.Dot(hazardVelocity, normal);
            if (hazard.minImpactSpeed > 0f && approach < hazard.minImpactSpeed) return;

            Vector3 dir = hazardVelocity;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.25f)
            {
                dir = normal;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = transform.position - collision.transform.position;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.back;
            dir.Normalize();

            float strength = hazard.knockbackForce + hazardVelocity.magnitude * 0.25f;
            Knock(dir * strength + Vector3.up * hazard.upwardForce);
        }

        void Recover()
        {
            stateTimer = 0f;
            invulnerableUntil = Time.time + invulnerabilityAfterRecover;
            boostUntil = Time.time + recoverBoostDuration;
            if (animator != null && hasHitParam) animator.ResetTrigger(hitHash);
            if (HasFinished)
            {
                EnterFinished();
                return;
            }
            State = RacerState.Running;
            stuckTimer = 0f;
            stuckRefZ = body.position.z;
        }

        void EnterFinished()
        {
            State = RacerState.Finished;
            IsWaiting = false;
            finishStopZ = body.position.z + finishRunout;
        }

        IEnumerator RespawnRoutine()
        {
            State = RacerState.Respawning;
            Respawns++;
            IsWaiting = false;
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;

            yield return new WaitForSeconds(0.6f);

            Vector3 basePoint = lastCheckpoint != null ? lastCheckpoint.transform.position : startPosition;
            float x = PickRespawnLane();
            Vector3 spawn = FindGround(new Vector3(x, basePoint.y, basePoint.z));
            body.position = spawn;
            transform.position = spawn;
            laneX = x;
            if (animator != null)
            {
                if (hasHitParam) animator.ResetTrigger(hitHash);
                animator.Play(runStateHash, 0, 0f);
            }

            yield return new WaitForFixedUpdate();

            body.isKinematic = false;
            body.linearVelocity = Vector3.zero;
            invulnerableUntil = Time.time + 1.5f;
            stuckTimer = 0f;
            stuckRefZ = spawn.z;
            waitTimer = 0f;
            bool raceRunning = manager == null || manager.IsRaceActive;
            State = raceRunning ? RacerState.Running : RacerState.Idle;
        }

        // ------------------------------------------------------------------ helpers

        float CurrentTargetSpeed()
        {
            float n = Mathf.PerlinNoise(noiseSeed, Time.time * variationFrequency) * 2f - 1f;
            float s = baseSpeed * (1f + speedVariance * Mathf.Clamp(n, -1f, 1f));
            if (Time.time < boostUntil) s *= recoverBoost;
            return s;
        }

        void UpdateGround(Vector3 pos)
        {
            grounded = false;
            groundCollider = null;
            float radius = capsule.radius * 0.9f;
            Vector3 origin = pos + Vector3.up * (capsule.radius + 0.05f);
            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, hits, 0.3f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                if (IsRacerCollider(h.collider)) continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    grounded = true;
                    groundCollider = h.collider;
                    groundPoint = h.distance <= 0f ? pos : h.point;
                }
            }
        }

        Vector3 GetSurfaceVelocity()
        {
            if (!grounded || groundCollider == null) return Vector3.zero;
            KinematicMover mover = groundCollider.GetComponentInParent<KinematicMover>();
            if (mover == null || groundCollider.GetComponentInParent<Hazard>() != null) return Vector3.zero;
            return mover.GetPointVelocity(groundPoint);
        }

        bool CheckGroundAhead(Vector3 pos, float speed, out bool hop)
        {
            hop = false;
            Vector3 forward = Vector3.forward;

            if (grounded)
            {
                float reach = capsule.radius + 0.35f;
                bool low = RaycastWorld(pos + Vector3.up * 0.12f, forward, reach, true, out _);
                bool high = RaycastWorld(pos + Vector3.up * (maxStepUp + 0.08f), forward, reach, true, out _);
                hop = low && !high;
            }

            float stopDistance = speed * speed / (2f * Mathf.Max(1f, braking));
            float probe = capsule.radius + 0.35f + stopDistance;
            Vector3 origin = pos + forward * probe + Vector3.up * 1.6f;
            if (!RaycastWorld(origin, Vector3.down, 1.6f + maxStepDown + 0.6f, true, out RaycastHit hit)) return false;

            float dy = hit.point.y - pos.y;
            if (dy < -maxStepDown) return false;
            if (dy > maxStepUp + 0.05f && hit.collider.GetComponentInParent<KinematicMover>() != null) return false;
            return true;
        }

        void UpdateLane(Vector3 pos)
        {
            if (manager == null || manager.lanes == null || manager.lanes.Length == 0) return;
            if (Time.time < nextLaneDecision) return;
            nextLaneDecision = Time.time + laneDecisionInterval;

            float currentFree = FreeDistance(laneX, pos);
            float bestScore = float.MinValue;
            float bestLane = laneX;
            foreach (float lane in manager.lanes)
            {
                bool isCurrent = Mathf.Abs(lane - laneX) < 0.01f;
                float free = isCurrent ? currentFree : FreeDistance(lane, pos);
                float score = free - Mathf.Abs(lane - pos.x) * 0.4f + (isCurrent ? 0.75f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestLane = lane;
                }
            }

            if (Mathf.Abs(bestLane - laneX) > 0.01f && (Time.time >= laneChangeAllowedAt || currentFree < 1.5f))
            {
                laneX = bestLane;
                laneChangeAllowedAt = Time.time + laneChangeCooldown;
            }
        }

        float FreeDistance(float x, Vector3 pos)
        {
            Vector3 origin = new Vector3(x, pos.y + 0.9f, pos.z - 0.3f);
            float radius = capsule.radius + 0.1f;
            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.forward, hits, lookAhead, ~0, QueryTriggerInteraction.Ignore);
            float nearest = lookAhead;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                Collider c = h.collider;
                if (c.attachedRigidbody == body) continue;
                Racer other = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<Racer>() : null;
                if (other != null)
                {
                    float closing = Velocity.z - other.Velocity.z;
                    bool otherBlocks = other.IsDown || other.IsWaiting || closing > 0.25f || h.distance <= 0.5f;
                    if (!otherBlocks) continue;
                }
                else if (c.GetComponentInParent<Blocker>() == null)
                {
                    continue;
                }
                if (h.distance < nearest) nearest = h.distance;
            }
            return nearest;
        }

        void UpdateStuck(Vector3 pos, float dt)
        {
            if (IsWaiting || pos.z > stuckRefZ + 0.75f)
            {
                stuckRefZ = pos.z;
                stuckTimer = 0f;
                return;
            }
            float before = stuckTimer;
            stuckTimer += dt;
            if (before < 2.5f && stuckTimer >= 2.5f) ForceLaneChange();
            if (stuckTimer >= 6f)
            {
                stuckTimer = 0f;
                Respawn();
            }
        }

        void ForceLaneChange()
        {
            if (manager == null || manager.lanes == null || manager.lanes.Length < 2) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float lane = manager.lanes[Random.Range(0, manager.lanes.Length)];
                if (Mathf.Abs(lane - laneX) > 0.01f)
                {
                    laneX = lane;
                    laneChangeAllowedAt = Time.time + laneChangeCooldown * 2f;
                    return;
                }
            }
        }

        float PickRespawnLane()
        {
            if (manager == null || manager.lanes == null || manager.lanes.Length == 0) return startPosition.x;
            return manager.lanes[Random.Range(0, manager.lanes.Length)];
        }

        Vector3 FindGround(Vector3 point)
        {
            if (RaycastWorld(point + Vector3.up * 4f, Vector3.down, 12f, true, out RaycastHit hit))
                return hit.point + Vector3.up * 0.05f;
            return point;
        }

        bool RaycastWorld(Vector3 origin, Vector3 direction, float distance, bool skipHazards, out RaycastHit result)
        {
            result = default;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                if (IsRacerCollider(h.collider)) continue;
                if (skipHazards && h.collider.GetComponentInParent<Hazard>() != null) continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    result = h;
                    found = true;
                }
            }
            return found;
        }

        static bool IsRacerCollider(Collider c)
        {
            return c.attachedRigidbody != null && c.attachedRigidbody.GetComponent<Racer>() != null;
        }
    }
}
