using System.Collections;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// AI racer: runs along +Z with supported detours and timed ferry crossings.
    /// Ordinary hits recover via Fall/GetUp; entering water is terminal.
    /// Checkpoint recovery is reserved for a blocked racer still on the course.
    /// The prefab pivot is at the feet.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public partial class Racer : MonoBehaviour
    {
        public enum RacerState { Idle, Running, Knocked, Respawning, Finished, Eliminated }

        [Header("Identity")]
        [HideInInspector] public string characterSlot;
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
        [Tooltip("Maximum step up for the support probes.")]
        public float maxStepUp = 0.3f;
        [Tooltip("Ferry crossing timeout before checkpoint recovery.")]
        public float maxWaitTime = 25f;
        [Tooltip("Distance kept to an unsafe edge while waiting at an unsafe edge.")]
        public float waitMargin = 0.55f;
        [Tooltip("Extra tolerance before recovering from a blocked static route.")]
        public float resumeDelay = 0.2f;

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
        public string waitingParameter = "Waiting";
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
        public bool IsEliminated => State == RacerState.Eliminated;
        public bool IsCelebrating => HasFinished && State == RacerState.Finished && Place == 1;
        public float EliminatedTime { get; private set; }
        public float LastHitTime { get; private set; } = -100f;
        public float LastBumpTime { get; private set; } = -100f;
        public float WaitingSince { get; private set; }
        /// <summary>Stable 0..1 value used for small individual differences.</summary>
        public float Personality => noiseSeed / 100f;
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
        int waitingHash;
        bool hasWaitingParam;
        float nextHop;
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
            lastGroundY = startPosition.y;
            laneX = transform.position.x;
            hitHash = Animator.StringToHash(hitTrigger);
            runSpeedHash = Animator.StringToHash(runSpeedParameter);
            runStateHash = Animator.StringToHash(runStateName);
            waitingHash = Animator.StringToHash(waitingParameter);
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
                    waterStateHash = Animator.StringToHash(animator.GetLayerName(0) + ".WaterFall");
                    foreach (AnimatorControllerParameter p in animator.parameters)
                    {
                        if (p.nameHash == hitHash && p.type == AnimatorControllerParameterType.Trigger) hasHitParam = true;
                        if (p.nameHash == runSpeedHash && p.type == AnimatorControllerParameterType.Float) hasRunSpeedParam = true;
                        if (p.nameHash == WaterborneHash && p.type == AnimatorControllerParameterType.Bool) hasWaterborne = true;
                        if (p.nameHash == waitingHash && p.type == AnimatorControllerParameterType.Bool) hasWaitingParam = true;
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
            if (HasFinished || IsEliminated) return;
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
            if (HasFinished || State == RacerState.Respawning || State == RacerState.Eliminated) return;
            if (manager == null) manager = RaceManager.Instance;
            if (manager != null && manager.State == RaceManager.RaceState.Results) return;
            StartCoroutine(RespawnRoutine());
        }

        /// <summary>
        /// Freezes a racer that is still on course when the results screen opens:
        /// stops the body, movement and a pending respawn. Finished and eliminated racers keep their state and animation.
        /// </summary>
        public void ParkForResults()
        {
            if (HasFinished || IsEliminated) return;
            StopAllCoroutines(); // Racer's only coroutine is RespawnRoutine
            ResetNavigation();
            State = RacerState.Idle;
            IsWaiting = false;
            if (body == null) return;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
        }

        public void Knock(Vector3 velocityChange)
        {
            if (State != RacerState.Running) return;
            ResetNavigation();
            State = RacerState.Knocked;
            stateTimer = 0f;
            Knockdowns++;
            IsWaiting = false;
            holding = false;
            LastHitTime = Time.time;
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

            if (State == RacerState.Eliminated)
            {
                UpdateWater(pos, dt);
                return;
            }

            if (manager != null && pos.y < manager.killY && !HasFinished)
            {
                Eliminate();
                return;
            }

            UpdateGround(pos);
            Vector3 v = body.linearVelocity;
            if (grounded) lastGroundY = groundPoint.y;
            FallingTowardWater = !HasFinished && !grounded && v.y < -1.8f && pos.y < lastGroundY - maxStepDown - 0.18f;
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

                    horizontal = RunOnTrack(pos, horizontal, surfaceH, dt);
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
                    // podium places celebrate with little jumps
                    if (Place <= 3 && grounded && remaining <= 0.5f && Time.time >= nextHop && v.y < 0.5f)
                    {
                        v.y = Place == 1 ? 3.4f + Personality * 0.6f : 2.2f;
                        nextHop = Time.time + 0.9f + Personality * 0.5f;
                    }
                    break;
                }
            }

            if (body.isKinematic) return; // a recovery may have started inside the running state
            if (State != RacerState.Running) animationSurface = surfaceH;
            if (grounded && surface.y < -0.1f) v.y = Mathf.Min(v.y, surface.y);
            body.linearVelocity = new Vector3(horizontal.x, v.y, horizontal.z);
        }

        void Update()
        {
            RestoreJumpPose();
            if (visual != null && visual != transform && State != RacerState.Knocked && State != RacerState.Respawning && State != RacerState.Eliminated)
            {
                Vector3 h = MotionVelocity;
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
                Vector3 h = MotionVelocity;
                h.y = 0f;
                float animSpeed = Mathf.Clamp(h.magnitude / Mathf.Max(0.1f, animationReferenceSpeed), minRunAnimSpeed, 1.6f);
                animator.SetFloat(runSpeedHash, animSpeed, 0.15f, Time.deltaTime);
            }

            if (animator != null && hasWaitingParam)
            {
                Vector3 h = MotionVelocity;
                h.y = 0f;
                bool idle = State == RacerState.Idle || IsWaiting || (State == RacerState.Finished && h.sqrMagnitude < 0.3f);
                animator.SetBool(waitingHash, idle);
            }
        }

        // Airborne overlay on the animated skeleton only; no force or root displacement.
        float jumpPose;
        Transform jumpLeftLeg, jumpRightLeg;
        Quaternion jumpLeftRotation, jumpRightRotation;
        bool jumpPoseApplied;

        void OnDisable() => RestoreJumpPose();

        void RestoreJumpPose()
        {
            if (!jumpPoseApplied) return;
            if (jumpLeftLeg != null) jumpLeftLeg.localRotation = jumpLeftRotation;
            if (jumpRightLeg != null) jumpRightLeg.localRotation = jumpRightRotation;
            jumpPoseApplied = false;
        }

        void LateUpdate()
        {
            if (string.IsNullOrEmpty(characterSlot) || !animator || !animator.isHuman || !animator.isActiveAndEnabled) return;
            bool airborne = !grounded && (State == RacerState.Running || State == RacerState.Finished) && Mathf.Abs(Velocity.y) > .3f;
            jumpPose = Mathf.MoveTowards(jumpPose, airborne ? 1f : 0f, Time.deltaTime * 9f);
            if (jumpPose <= 0 || IsDown || IsEliminated || animator.cullingMode != AnimatorCullingMode.AlwaysAnimate) return;
            if (jumpLeftLeg == null) jumpLeftLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            if (jumpRightLeg == null) jumpRightLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (jumpLeftLeg != null)
            {
                jumpLeftRotation = jumpLeftLeg.localRotation;
                jumpLeftLeg.Rotate(-22f * jumpPose, 0, 0);
            }
            if (jumpRightLeg != null)
            {
                jumpRightRotation = jumpRightLeg.localRotation;
                jumpRightLeg.Rotate(28f * jumpPose, 0, 0);
            }
            jumpPoseApplied = true;
        }

        void OnCollisionEnter(Collision collision) => TryHit(collision);
        void OnCollisionStay(Collision collision) => TryHit(collision);

        void TryHit(Collision collision)
        {
            RecordPlatformContact(collision);
            if (collision.rigidbody != null && collision.rigidbody != body && collision.relativeVelocity.sqrMagnitude > 4f
                && collision.rigidbody.GetComponent<Racer>() != null) LastBumpTime = Time.time;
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
            // bounced off something solid that does not move (e.g. a locked door): try another lane
            if (hazardVelocity.sqrMagnitude < 0.04f) ForceLaneChange();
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
            ResetNavigation();
            State = RacerState.Finished;
            IsWaiting = false;
            finishStopZ = body.position.z + finishRunout;
        }

        IEnumerator RespawnRoutine()
        {
            ResetNavigation();
            State = RacerState.Respawning;
            Respawns++;
            IsWaiting = false;
            body.linearVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;

            yield return new WaitForSeconds(0.6f);

            if (manager != null && manager.State == RaceManager.RaceState.Results)
            {
                // the round is over: stay parked instead of respawning behind the results screen
                State = RacerState.Idle;
                yield break;
            }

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
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = Vector3.zero;
            invulnerableUntil = Time.time + 1.5f;
            stuckTimer = 0f;
            stuckRefZ = spawn.z;
            lastGroundY = spawn.y;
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
            float radius = capsule.radius * 0.78f;
            Vector3 origin = pos + Vector3.up * (capsule.radius + 0.05f);
            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, hits, 0.22f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                if (IsRacerCollider(h.collider) || h.normal.y < 0.62f || h.distance <= 0f
                    || h.collider.GetComponentInParent<Hazard>() != null) continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    grounded = true;
                    groundCollider = h.collider;
                    groundPoint = h.point;
                }
            }
        }

        Vector3 GetSurfaceVelocity()
        {
            if (!grounded || groundCollider == null) return Vector3.zero;
            FerryPlatform ferrySurface = groundCollider.GetComponent<FerryPlatform>();
            if (ferrySurface != null) return ferrySurface.Velocity;
            SurfaceFlow flow = groundCollider.GetComponent<SurfaceFlow>();
            if (flow != null) return flow.velocity;
            KinematicMover mover = groundCollider.GetComponentInParent<KinematicMover>();
            if (mover == null || groundCollider.GetComponentInParent<Hazard>() != null) return Vector3.zero;
            return mover.GetPointVelocity(groundPoint);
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
