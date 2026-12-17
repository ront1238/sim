using System.Collections.Generic;
using static ObstacleRace.FerryDockTiming;
using UnityEngine;

namespace ObstacleRace
{
    public partial class Racer
    {
        enum Detour { None, Retreat, Shift, Clear }
        enum Crossing { None, Wait, Board, Ride, Exit }

        const float SampleSpacing = 0.32f;
        const float ContactGrace = 0.12f;

        Detour detour;
        Crossing crossing;
        FerryPlatform ferry;
        float crossingSince, crossingStartedAt, lastDeckContact, nextDetourDecision;
        FerryPlatform contactDeck;
        float supportContactAt = -100f;
        float holdSince, detourSince, blockedZ, retreatZ;
        bool holding;
        readonly HashSet<float> failedLanes = new HashSet<float>();
        float lastGroundY;
        public bool SeesDanger { get; private set; }
        public bool FallingTowardWater { get; private set; }
        Vector3 animationSurface;
        public Vector3 MotionVelocity
        {
            get
            {
                if (body == null || body.isKinematic || IsEliminated || IsDown) return Vector3.zero;
                Vector3 relative = body.linearVelocity - animationSurface;
                relative.y = 0f;
                return relative;
            }
        }

        void ResetNavigation()
        {
            detour = Detour.None;
            SetCrossing(Crossing.None);
            failedLanes.Clear();
            holding = false;
            SeesDanger = false;
            FallingTowardWater = false;
            animationSurface = Vector3.zero;
        }

        void SetCrossing(Crossing next)
        {
            crossing = next;
            crossingSince = Time.time;
            if (next == Crossing.None) ferry = null;
        }

        void RecordPlatformContact(Collision collision)
        {
            if (!collision.collider.TryGetComponent(out FerryPlatform candidate)) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint point = collision.GetContact(i);
                if (point.normal.y < 0.65f || point.separation > 0.04f || point.point.y > body.position.y + 0.12f) continue;
                contactDeck = candidate;
                supportContactAt = Time.fixedTime;
                break;
            }
        }

        float Steer(float x, float target) => Mathf.Clamp((target - x) * steering, -lateralSpeed, lateralSpeed);

        void Hold()
        {
            if (!holding) holdSince = WaitingSince = Time.time;
            holding = IsWaiting = true;
        }

        Vector3 Drive(Vector3 current, Vector3 relativeTarget, Vector3 surface, bool supported, float accel, float dt)
        {
            // Brake each axis independently; turning must not consume the forward stopping budget.
            Vector3 relative = current - surface;
            float control = supported ? 1f : airControl;
            float x = DriveAxis(relative.x, relativeTarget.x, accel, control, dt);
            float z = DriveAxis(relative.z, relativeTarget.z, accel, control, dt);
            animationSurface = surface;
            return new Vector3(x, 0f, z) + surface;
        }

        float DriveAxis(float from, float to, float accel, float control, float dt)
        {
            bool brake = Mathf.Abs(from) > Mathf.Abs(to) || from * to < 0f;
            return Mathf.MoveTowards(from, to, (brake ? braking : accel) * control * dt);
        }

        Vector3 RunOnTrack(Vector3 pos, Vector3 horizontal, Vector3 surface, float dt)
        {
            if (TryCrossFerry(pos, horizontal, dt, out Vector3 crossingVelocity)) return crossingVelocity;
            Vector3 desired = new Vector3(Steer(pos.x, laneX), 0f, CurrentTargetSpeed());
            if (!grounded)
            {
                IsWaiting = false;
                return Drive(horizontal, desired, surface, false, acceleration, dt);
            }

            if (detour == Detour.None && !holding) UpdateLane(pos);
            desired.x = Steer(pos.x, laneX);
            float speed = Mathf.Max(0f, horizontal.z);
            float brakeRange = Mathf.Max(2.6f, speed * speed / (2f * Mathf.Max(braking, 1f)) + speed * dt + 1.3f);
            float edge = GroundDistance(pos, brakeRange);
            SeesDanger = edge < brakeRange || detour != Detour.None;
            if (detour != Detour.None)
            {
                if (Time.time - detourSince > 5f)
                {
                    failedLanes.Add(laneX);
                    detour = Detour.None;
                    nextLaneDecision = Time.time;
                }
                else if (detour == Detour.Retreat)
                {
                    if (pos.z > retreatZ + 0.08f && GroundSegment(pos, new Vector3(pos.x, pos.y, retreatZ)))
                    {
                        holding = false;
                        float back = Mathf.Clamp((retreatZ - pos.z) * 4f, -2f, 0f);
                        return Drive(horizontal, Vector3.forward * back, surface, true, acceleration, dt);
                    }
                    if (LateralPathClear(pos, laneX, 0f)) detour = Detour.Shift;
                    else
                    {
                        failedLanes.Add(laneX);
                        detour = Detour.None;
                    }
                }
                if (detour == Detour.Shift)
                {
                    if (LateralPathClear(pos, laneX, 0f))
                    {
                        holding = false;
                        if (Mathf.Abs(pos.x - laneX) > 0.12f || Mathf.Abs(horizontal.x) > 0.4f)
                            return Drive(horizontal, Vector3.right * Steer(pos.x, laneX), surface, true, acceleration, dt);
                        detour = Detour.Clear;
                    }
                    else
                    {
                        failedLanes.Add(laneX);
                        detour = Detour.None;
                    }
                }
                if (detour == Detour.Clear && pos.z >= blockedZ + 0.9f)
                {
                    detour = Detour.None;
                    failedLanes.Clear();
                }
            }

            if (edge < brakeRange)
            {
                float room = edge - Mathf.Max(waitMargin, capsule.radius + 0.1f);
                if (detour != Detour.Clear && Time.time >= nextDetourDecision)
                {
                    nextDetourDecision = Time.time + laneDecisionInterval;
                    if (TryDetour(pos, edge))
                    {
                        holding = false;
                        return Drive(horizontal, Vector3.zero, surface, true, acceleration, dt);
                    }
                }
                desired.z = Mathf.Min(desired.z, Mathf.Sqrt(2f * braking * 0.65f * Mathf.Max(0f, room)));
                // Don't continue a lane change that would move sideways off a narrow deck.
                if (!LateralPathClear(pos, laneX, 0f)) desired.x = 0f;
                if (room < 0.09f)
                {
                    Hold();
                    if (Time.time - holdSince > Mathf.Max(4f, resumeDelay + 2f)) Respawn();
                }
            }
            else if (Mathf.Abs(pos.x - laneX) > 0.15f && !LateralPathClear(pos, laneX, 0.35f))
            {
                desired.x = 0f;
            }
            if (!IsWaiting) holding = false;
            if (detour == Detour.None && !IsWaiting) UpdateStuck(pos, dt);
            return Drive(horizontal, desired, surface, true, acceleration, dt);
        }

        bool TryDetour(Vector3 pos, float distanceToEdge)
        {
            if (manager == null || manager.lanes == null) return false;
            if (failedLanes.Count == 0) blockedZ = pos.z + distanceToEdge;
            float best = float.PositiveInfinity;
            foreach (float lane in manager.lanes)
            {
                if (Mathf.Abs(lane - pos.x) < 0.24f || failedLanes.Contains(lane)) continue;
                // Prefer the smallest retreat and nearest useful lane. A lane that ends at the
                // same pit is not useful. Scan on the current deck first, then walk back on it.
                for (float back = 0f; back <= Mathf.Max(5f, lookAhead); back += 0.5f)
                {
                    Vector3 from = pos - Vector3.forward * back;
                    if (back > 0f && !GroundSegment(pos, from)) break;
                    if (!LateralPathClear(from, lane, 0f)) continue;
                    Vector3 candidate = new Vector3(lane, pos.y, from.z);
                    float need = Mathf.Max(2.4f, blockedZ + 1.4f - from.z);
                    float staticClear = GroundDistance(candidate, need);
                    float obstacle = ObstacleDistance(lane, candidate, false, need);
                    if (staticClear < need && !HasFerryRoute(lane, candidate.z, staticClear, obstacle)) continue;
                    if (staticClear >= need && obstacle < need) continue;
                    float cost = back * 2f + Mathf.Abs(lane - pos.x);
                    if (cost < best)
                    {
                        best = cost;
                        laneX = lane;
                        retreatZ = from.z;
                    }
                    break;
                }
            }
            if (float.IsPositiveInfinity(best)) return false;
            detour = retreatZ < pos.z - 0.1f ? Detour.Retreat : Detour.Shift;
            detourSince = Time.time;
            laneChangeAllowedAt = Time.time + laneChangeCooldown;
            return true;
        }

        bool TryCrossFerry(Vector3 pos, Vector3 horizontal, float dt, out Vector3 velocity)
        {
            velocity = horizontal;
            FerryPlatform deck = groundCollider != null ? groundCollider.GetComponent<FerryPlatform>() : null;
            bool contactIsRecent = Time.fixedTime - supportContactAt <= dt * 1.5f;
            if (contactIsRecent && (deck == contactDeck || !grounded)) deck = contactDeck;
            bool supportedByDeck = deck != null && (contactIsRecent && contactDeck == deck
                || grounded && groundCollider == deck.Deck && pos.y - groundPoint.y <= 0.05f && body.linearVelocity.y < 0.5f);
            if (supportedByDeck && deck.isActiveAndEnabled && deck != ferry)
            {
                crossingStartedAt = Time.time;
                ferry = deck; // also handles landing on a ferry after an ordinary knockdown
                SetCrossing(Crossing.Ride);
            }
            if (crossing == Crossing.None && (detour == Detour.None || detour == Detour.Clear) && grounded)
            {
                foreach (FerryPlatform candidate in FerryPlatform.Active)
                {
                    float distance = candidate.nearBank - pos.z;
                    if (!candidate.Deck.enabled || distance < -0.1f || distance > Mathf.Min(lookAhead, 3.6f) || !candidate.FitsLane(pos.x, capsule.radius + 0.04f)
                        || !candidate.FitsLane(laneX, capsule.radius + 0.04f) || Mathf.Abs(pos.y - candidate.CurrentDeck.max.y) > maxStepUp
                        || ObstacleDistance(pos.x, pos, false) < distance - 0.1f) continue;
                    detour = Detour.None;
                    failedLanes.Clear();
                    holding = false;
                    crossingStartedAt = Time.time;
                    ferry = candidate;
                    SetCrossing(Crossing.Wait);
                    break;
                }
            }
            if (crossing == Crossing.None) return false;
            if (ferry == null || !ferry.isActiveAndEnabled || !ferry.Deck.enabled)
            {
                SetCrossing(Crossing.None);
                return false;
            }

            float r = capsule.radius;
            float now = Time.time;
            Bounds bounds = ferry.CurrentDeck;
            bool onDeck = supportedByDeck && deck == ferry;
            bool nearShore = grounded && deck == null && pos.z < ferry.nearBank + 0.08f;
            bool farShore = grounded && deck == null && pos.z >= ferry.farBank - 0.03f;
            if (onDeck) lastDeckContact = now;
            if (farShore && (crossing == Crossing.Exit || crossing == Crossing.Ride))
            {
                SetCrossing(Crossing.None);
                holding = false;
                stuckRefZ = pos.z;
                stuckTimer = 0f;
                return false;
            }
            if (crossing == Crossing.Ride && !onDeck && now - lastDeckContact > ContactGrace)
            {
                SetCrossing(nearShore ? Crossing.Wait : Crossing.None);
                if (crossing == Crossing.None) return false;
            }
            if (now - crossingStartedAt > Mathf.Max(8f, maxWaitTime) && (nearShore || onDeck))
            {
                SetCrossing(Crossing.None);
                Respawn();
                return true;
            }
            if (crossing == Crossing.Wait && onDeck) SetCrossing(Crossing.Board);
            SeesDanger = crossing == Crossing.Wait || crossing == Crossing.Board;
            float safeX = Mathf.Clamp(laneX, bounds.min.x + r + 0.06f, bounds.max.x - r - 0.06f);
            float lateral = Steer(pos.x, safeX);

            switch (crossing)
            {
                case Crossing.Wait:
                {
                    if (!nearShore)
                    {
                        SetCrossing(Crossing.None);
                        return false;
                    }
                    float stage = ferry.nearBank - r - 0.20f;
                    float dz = stage - pos.z;
                    float traffic = ObstacleDistance(pos.x, pos, true, 1.6f);
                    if (traffic > 0.85f && Mathf.Abs(pos.x - safeX) < 0.30f && dz < 0.13f && horizontal.z >= -0.15f
                        && CanCrossDock(pos.z, horizontal.z, false, dt))
                    {
                        SetCrossing(Crossing.Board);
                        goto case Crossing.Board;
                    }
                    float forward = dz > 0f ? Mathf.Min(dz * 4f, CurrentTargetSpeed()) : Mathf.Max(dz * 4f, -1.6f);
                    if (forward > 0f) forward = Mathf.Min(forward, Mathf.Sqrt(2f * braking * Mathf.Max(0f, traffic - 0.85f)));
                    if ((Mathf.Abs(dz) < 0.08f || traffic <= 0.9f) && Mathf.Abs(horizontal.z) < 0.4f) { forward = 0f; Hold(); }
                    velocity = Drive(horizontal, new Vector3(lateral, 0f, forward), Vector3.zero, true, acceleration, dt);
                    return true;
                }
                case Crossing.Board:
                {
                    if (onDeck && (pos.z >= bounds.min.z + r + 0.12f || now - crossingSince > 0.8f))
                    {
                        SetCrossing(Crossing.Ride);
                        goto case Crossing.Ride;
                    }
                    if (!onDeck && nearShore && (now - crossingSince > 0.85f
                        || (pos.z < ferry.nearBank - 0.2f && !CanCrossDock(pos.z, horizontal.z, false, dt))))
                    {
                        SetCrossing(Crossing.Wait);
                        velocity = Drive(horizontal, Vector3.zero, Vector3.zero, true, DockAcceleration, dt);
                        return true;
                    }
                    if (now - crossingSince > 1.2f && !onDeck && !nearShore)
                    {
                        SetCrossing(Crossing.None);
                        return false;
                    }
                    // Keep control across the short seam, but do not stick to a deck we haven't landed on.
                    Vector3 carry = onDeck ? ferry.Velocity : Vector3.zero;
                    velocity = Drive(horizontal, new Vector3(lateral, 0f, BoardSpeed), carry, grounded || now - crossingSince < 0.45f, DockAcceleration, dt);
                    return true;
                }
                case Crossing.Ride:
                {
                    float room = bounds.max.z - r - 0.27f - pos.z;
                    Vector3 carry = ferry.Velocity;
                    if (onDeck && room < 0.35f && CanCrossDock(pos.z, horizontal.z - carry.z, true, dt)
                        && StaticGround(pos, new Vector3(safeX, pos.y, ferry.farBank + r + 0.2f), out _))
                    {
                        SetCrossing(Crossing.Exit);
                        goto case Crossing.Exit;
                    }
                    float forward = Mathf.Clamp(room * 3f, -1.4f, 3.4f);
                    IsWaiting = Mathf.Abs(forward) < 0.4f;
                    velocity = Drive(horizontal, new Vector3(lateral, 0f, forward), carry, true, acceleration, dt);
                    return true;
                }
                case Crossing.Exit:
                {
                    if (onDeck && pos.z < ferry.farBank - 0.2f && !CanCrossDock(pos.z, horizontal.z - ferry.Velocity.z, true, dt))
                    {
                        SetCrossing(Crossing.Ride);
                        goto case Crossing.Ride;
                    }
                    if (now - crossingSince > 0.95f)
                    {
                        SetCrossing(onDeck ? Crossing.Ride : Crossing.None);
                        if (onDeck)
                        {
                            velocity = Drive(horizontal, Vector3.zero, ferry.Velocity, true, DockAcceleration, dt);
                            return true;
                        }
                        return false;
                    }
                    Vector3 carry = onDeck ? ferry.Velocity : Vector3.zero;
                    velocity = Drive(horizontal, new Vector3(lateral, 0f, BoardSpeed), carry, grounded || now - crossingSince < 0.45f, DockAcceleration, dt);
                    return true;
                }
                default: return false;
            }
        }

        bool CanCrossDock(float z, float speed, bool exit, float dt)
        {
            Bounds deck = ferry.CurrentDeck;
            return HasWindow(z, speed, exit, dt, exit ? ferry.farBank : ferry.nearBank, capsule.radius,
                deck.min.z, deck.max.z, braking, ferry.PredictDisplacement);
        }

        float GroundDistance(Vector3 from, float range)
        {
            Vector3 last = from;
            int n = Mathf.Max(1, Mathf.CeilToInt(range / SampleSpacing));
            for (int i = 1; i <= n; i++)
            {
                float d = range * i / n;
                if (!StaticFootprint(last, from + Vector3.forward * d, out Vector3 next)) return d - range / n;
                last = next;
            }
            return range;
        }

        bool GroundSegment(Vector3 from, Vector3 to)
        {
            Vector3 last = from;
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / SampleSpacing));
            for (int i = 1; i <= n; i++)
            {
                if (!StaticFootprint(last, Vector3.Lerp(from, to, (float)i / n), out Vector3 next)) return false;
                last = next;
            }
            return true;
        }

        bool StaticFootprint(Vector3 from, Vector3 to, out Vector3 point)
        {
            point = to;
            float foot = capsule.radius * 0.7f;
            if (!StaticGround(from, to, out float y) || !StaticGround(from, to + Vector3.right * foot, out _)
                || !StaticGround(from, to - Vector3.right * foot, out _)) return false;
            point.y = y;
            return true;
        }

        bool StaticGround(Vector3 from, Vector3 point, out float height)
        {
            height = from.y;
            float up = maxStepUp + 0.08f;
            Vector3 origin = new Vector3(point.x, from.y + up, point.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, up + maxStepDown, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                Collider c = hit.collider;
                if (hit.normal.y < 0.6f || IsRacerCollider(c) || c.GetComponentInParent<Blocker>() != null
                    || c.GetComponentInParent<Hazard>() != null || c.GetComponentInParent<KinematicMover>() != null) continue;
                if (!found || hit.point.y > height) { height = hit.point.y; found = true; }
            }
            return found;
        }

        bool LateralPathClear(Vector3 pos, float lane, float advance)
        {
            Vector3 delta = new Vector3(lane - pos.x, 0f, 0f);
            float distance = Mathf.Abs(delta.x);
            if (distance < 0.08f) return true;
            if (!GroundSegment(pos, pos + delta) || (advance > 0f && !GroundSegment(pos, pos + delta + Vector3.forward * advance))) return false;
            int count = Physics.SphereCastNonAlloc(pos + Vector3.up * 0.64f, capsule.radius, delta / distance, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider.GetComponentInParent<Blocker>() != null || IsLockedDoor(hits[i].collider)) return false;
            return true;
        }

        // Locked doors block the path even before BreakableDoor adds its Blocker component on first contact.
        static bool IsLockedDoor(Collider c)
        {
            if (!c.TryGetComponent(out BreakableDoor door)) door = c.GetComponentInParent<BreakableDoor>();
            return door != null && !door.breakable;
        }

        void UpdateLane(Vector3 pos)
        {
            if (manager == null || manager.lanes == null || Time.time < nextLaneDecision || Time.time < laneChangeAllowedAt) return;
            nextLaneDecision = Time.time + laneDecisionInterval;
            float current = FreeDistance(laneX, pos);
            if (current >= lookAhead - 0.65f) return;
            float best = current + 0.65f;
            float chosen = laneX;
            foreach (float lane in manager.lanes)
            {
                if (Mathf.Abs(lane - laneX) < 0.01f || !LateralPathClear(pos, lane, 0.55f)) continue;
                float score = FreeDistance(lane, pos) - Mathf.Abs(lane - pos.x) * 0.38f;
                if (score > best) { best = score; chosen = lane; }
            }
            if (chosen != laneX)
            {
                laneX = chosen;
                laneChangeAllowedAt = Time.time + laneChangeCooldown;
            }
        }

        float FreeDistance(float lane, Vector3 pos)
        {
            float obstacle = ObstacleDistance(lane, pos, true);
            float ground = GroundDistance(new Vector3(lane, pos.y, pos.z), obstacle);
            return HasFerryRoute(lane, pos.z, ground, obstacle) ? obstacle : ground;
        }

        bool HasFerryRoute(float lane, float z, float ground, float obstacle)
        {
            foreach (FerryPlatform f in FerryPlatform.Active)
            {
                float shore = f.nearBank - z;
                if (f.Deck.enabled && shore >= 0f && ground >= shore - SampleSpacing * 1.5f
                    && obstacle >= shore && f.FitsLane(lane, capsule.radius + 0.08f)) return true;
            }
            return false;
        }

        float ObstacleDistance(float x, Vector3 pos, bool traffic, float range = -1f)
        {
            if (range < 0f) range = lookAhead;
            Vector3 origin = new Vector3(x, pos.y + 0.86f, pos.z - 0.3f);
            int count = Physics.SphereCastNonAlloc(origin, capsule.radius + 0.07f, Vector3.forward, hits, range, ~0, QueryTriggerInteraction.Ignore);
            float nearest = range;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                Collider c = h.collider;
                if (c.attachedRigidbody == body) continue;
                Racer other = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<Racer>() : null;
                if (other != null)
                {
                    if (!traffic || other.IsEliminated || !(other.IsDown || other.IsWaiting || Velocity.z - other.Velocity.z > 0.25f || h.distance <= 0.5f)) continue;
                }
                else if (c.GetComponentInParent<Blocker>() == null && !IsLockedDoor(c)) continue;
                nearest = Mathf.Min(nearest, h.distance);
            }
            return nearest;
        }

        void UpdateStuck(Vector3 pos, float dt)
        {
            if (pos.z > stuckRefZ + 0.75f)
            {
                stuckRefZ = pos.z;
                stuckTimer = 0f;
                return;
            }
            float before = stuckTimer;
            stuckTimer += dt;
            if (before < 2f && stuckTimer >= 2f) ForceLaneChange();
            if (stuckTimer >= 6f) Respawn();
        }

        void ForceLaneChange()
        {
            if (manager == null || manager.lanes == null || !grounded || crossing != Crossing.None || detour != Detour.None) return;
            Vector3 pos = body.position;
            float best = 0.4f;
            float chosen = laneX;
            foreach (float lane in manager.lanes)
            {
                if (Mathf.Abs(lane - laneX) < 0.1f || !LateralPathClear(pos, lane, 0f)) continue;
                float score = FreeDistance(lane, pos) - Mathf.Abs(lane - pos.x) * 0.25f;
                if (score > best) { best = score; chosen = lane; }
            }
            laneX = chosen;
            laneChangeAllowedAt = Time.time + laneChangeCooldown;
        }
    }
}
