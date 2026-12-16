using UnityEngine;
using UnityEngine.Rendering;

namespace ObstacleRace
{
    public partial class Racer
    {
        static readonly int WaterborneHash = Animator.StringToHash("Waterborne");
        bool hasWaterborne;
        int waterStateHash;
        float waterY;
        float submergedAt = -1f;
        Material splashMaterial;

        public float Submersion => submergedAt < 0f ? 0f : Mathf.Clamp01((Time.time - submergedAt) / 1.25f);

        /// <summary>Terminal off-course fallback. A water trigger supplies the actual surface separately.</summary>
        public void Eliminate() => BeginElimination(null, null);

        public void EnterWater(float surfaceY, Material droplets) => BeginElimination(surfaceY, droplets);

        void BeginElimination(float? surfaceY, Material droplets)
        {
            if (HasFinished || IsEliminated) return;
            if (manager == null) manager = RaceManager.Instance;
            if (manager != null && manager.State == RaceManager.RaceState.Results) return;
            StopAllCoroutines();
            ResetNavigation();
            State = RacerState.Eliminated;
            IsWaiting = false;
            EliminatedTime = Time.time;
            waterY = surfaceY ?? float.NegativeInfinity;
            splashMaterial = droplets;
            if (body.isKinematic)
            {
                body.isKinematic = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            Vector3 v = body.linearVelocity;
            body.linearVelocity = new Vector3(v.x, Mathf.Min(v.y, -1.2f), v.z);
            if (animator != null)
            {
                if (hasHitParam) animator.ResetTrigger(hitHash);
                if (hasWaterborne && animator.HasState(0, waterStateHash))
                {
                    animator.SetBool(WaterborneHash, true);
                    animator.Play(waterStateHash, 0, 0f); // interrupt Fall/GetUp in the same frame
                }
                else if (animator.runtimeAnimatorController != null) animator.speed = 0f;
            }
            if (manager != null) manager.NotifyEliminated(this);
        }

        void UpdateWater(Vector3 pos, float dt)
        {
            if (submergedAt < 0f)
            {
                if (pos.y <= waterY)
                {
                    submergedAt = Time.time;
                    SpawnSplash(new Vector3(pos.x, waterY + 0.035f, pos.z));
                }
                else if (float.IsNegativeInfinity(waterY) || Time.time - EliminatedTime > 0.8f)
                    submergedAt = Time.time; // no fake splash outside the surface or above a blocked trigger
            }

            if (Submersion >= 1f)
            {
                body.linearVelocity = Vector3.zero;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                // Only a terminal, fully hidden racer becomes non-solid. No crossing contacts are disabled.
                capsule.enabled = false;
                if (visual != null && visual != transform) visual.gameObject.SetActive(false);
                else foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
                return;
            }

            Vector3 v = body.linearVelocity;
            float drag = Mathf.Exp(-(submergedAt < 0f ? 1.2f : 5f) * dt);
            float fall = submergedAt < 0f ? Mathf.Max(v.y, -9f) : -Mathf.Lerp(1.4f, 0.85f, Submersion);
            body.linearVelocity = new Vector3(v.x * drag, fall, v.z * drag);
        }

        void SpawnSplash(Vector3 origin)
        {
            GameObject splash = new GameObject("WaterSplash");
            splash.transform.position = origin;
            ParticleSystem ps = splash.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.gravityModifier = 1.1f;
            main.maxParticles = 36;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var renderer = splash.GetComponent<ParticleSystemRenderer>();
            if (splashMaterial != null) renderer.sharedMaterial = splashMaterial;
            Mesh mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (mesh != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = mesh;
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            for (int i = 0; i < 32; i++)
            {
                float a = i * 2.3999632f; // evenly distributed golden-angle burst
                bool foam = i % 3 == 0;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = origin + radial * (foam ? 0.19f : 0.06f),
                    velocity = radial * Random.Range(1.6f, 3.6f) + Vector3.up * (foam ? 1.35f : Random.Range(3.2f, 5.7f)),
                    startSize = Random.Range(0.12f, 0.26f),
                    startLifetime = foam ? 0.32f : Random.Range(0.47f, 0.88f),
                    startColor = foam ? Color.white : new Color(0.36f, 0.84f, 1f)
                }, 1);
            }
        }
    }
}
