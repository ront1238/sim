using System.Collections.Generic;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Cartoon look and procedural secondary motion for a racer built on the X Bot humanoid rig.
    /// - Proportions: big head, mitten hands, slightly chunkier body (bone scale; humanoid clips do not animate scale).
    /// - Two-tone colours, big eyes that blink and an individual accessory made of primitives (no colliders).
    /// - LateUpdate adds motion on top of the Animator (it never replaces it): running lean, arm flail,
    ///   head bob, idle breathing and looking around while waiting, squash and stretch on hits and bumps,
    ///   dizzy stars while getting up, waving arms when eliminated, arms up and jumps for the winner.
    /// </summary>
    [DisallowMultipleComponent]
    public class RacerStyle : MonoBehaviour
    {
        public enum Accessory { None, Mohawk, Beanie, Antenna, Sprout, WizardHat, BunnyEars, TopHat, Crown }

        [Header("Look")]
        public Color primary = Color.white;
        public Color secondary = Color.white;
        public Accessory accessory = Accessory.None;
        public bool cartoonEyes = true;
        public bool tintBody; // use a shared neutral material for differently coloured prefab instances

        [Header("Proportions")]
        public float headScale = 1.55f;
        public float handScale = 1.35f;
        public float footScale = 1.15f;
        public Vector3 bodyScale = new Vector3(1.06f, 0.95f, 1.06f);

        [Header("Secondary motion")]
        public float leanAngle = 9f;
        public float armSwing = 14f;
        public float headBob = 6f;
        public float bounce = 0.045f;

        Racer racer;
        Animator animator;
        Transform visual;
        Transform spine, chest, neck, head, lArm, rArm, lFore, rFore;
        Vector3 baseScale, basePos;
        Transform eyes, stars;
        Material template;
        float seed, phase, squash, squashVel, lastHit = -100f, lastBump = -100f;
        float lookYaw, lookPitch, lookYawTarget, lookPitchTarget, nextLook, nextBlink, blinkUntil;
        float celebrateW, frightW, runW, idleW, headKick, turnW, bumpW;
        Transform[] overlayBones;
        Quaternion[] animatorRotations;
        readonly List<Material> ownedMaterials = new List<Material>();
        bool overlayApplied;
        bool ready;

        void Start()
        {
            racer = GetComponent<Racer>();
            animator = racer != null && racer.animator != null ? racer.animator : GetComponentInChildren<Animator>();
            visual = racer != null && racer.visual != null ? racer.visual : (animator != null ? animator.transform : null);
            if (visual == null || visual == transform) return;
            seed = racer != null ? racer.Personality : Random.value;

            // individual variation of the motion style
            armSwing *= Mathf.Lerp(0.7f, 1.5f, Frac(seed * 7.13f));
            headBob *= Mathf.Lerp(0.6f, 1.5f, Frac(seed * 3.71f));
            leanAngle *= Mathf.Lerp(0.8f, 1.35f, Frac(seed * 5.29f));
            bounce *= Mathf.Lerp(0.5f, 1.4f, Frac(seed * 9.17f));

            FindBones();
            overlayBones = new[] { spine, chest, neck, head, lArm, rArm, lFore, rFore };
            animatorRotations = new Quaternion[overlayBones.Length];
            if (head != null) head.localScale = Vector3.one * headScale;
            ScaleBone(HumanBodyBones.LeftHand, "LeftHand", handScale);
            ScaleBone(HumanBodyBones.RightHand, "RightHand", handScale);
            ScaleBone(HumanBodyBones.LeftFoot, "LeftFoot", footScale);
            ScaleBone(HumanBodyBones.RightFoot, "RightFoot", footScale);
            visual.localScale = Vector3.Scale(visual.localScale, bodyScale);
            baseScale = visual.localScale;
            basePos = visual.localPosition;

            SkinnedMeshRenderer smr = visual.GetComponentInChildren<SkinnedMeshRenderer>();
            template = smr != null ? smr.sharedMaterial : null;
            if (tintBody) TintBody();
            if (head != null && template != null) BuildHeadDecor();
            ready = true;
        }

        static float Frac(float v) => v - Mathf.Floor(v);

        void FindBones()
        {
            spine = Bone(HumanBodyBones.Spine, "Spine");
            chest = Bone(HumanBodyBones.Chest, "Spine1");
            neck = Bone(HumanBodyBones.Neck, "Neck");
            head = Bone(HumanBodyBones.Head, "Head");
            lArm = Bone(HumanBodyBones.LeftUpperArm, "LeftArm");
            rArm = Bone(HumanBodyBones.RightUpperArm, "RightArm");
            lFore = Bone(HumanBodyBones.LeftLowerArm, "LeftForeArm");
            rFore = Bone(HumanBodyBones.RightLowerArm, "RightForeArm");
        }

        Transform Bone(HumanBodyBones bone, string suffix)
        {
            if (animator != null && animator.isHuman)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t != null) return t;
            }
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith(":" + suffix) || t.name == suffix) return t;
            }
            return null;
        }

        void ScaleBone(HumanBodyBones bone, string suffix, float scale)
        {
            Transform t = Bone(bone, suffix);
            if (t != null) t.localScale = Vector3.one * scale;
        }

        // ------------------------------------------------------------------ decor

        void TintBody()
        {
            var block = new MaterialPropertyBlock();
            foreach (SkinnedMeshRenderer mesh in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Material[] materials = mesh.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (material == null || !material.HasProperty("_BaseColor") || material.name.Contains("Joints")) continue;
                    mesh.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", primary);
                    block.SetColor("_EmissionColor", primary * 0.08f);
                    mesh.SetPropertyBlock(block, i);
                }
            }
        }

        Material Tint(Color c, float smoothness = 0.6f, float emission = 0f)
        {
            Material m = new Material(template);
            ownedMaterials.Add(m);
            m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
            }
            return m;
        }

        Transform Part(PrimitiveType type, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material m)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = "Style_" + type;
            Collider c = go.GetComponent<Collider>();
            if (c != null) DestroyImmediate(c); // decorations must not change the racer physics
            go.GetComponent<Renderer>().sharedMaterial = m;
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.transform.SetParent(parent, true);
            return go.transform;
        }

        /// <summary>Measures the scaled head from the skinned mesh (front, top, width) and attaches eyes and the accessory.</summary>
        void BuildHeadDecor()
        {
            Vector3 hp = head.position;
            float front = hp.z + 0.1f, back = hp.z - 0.1f, top = hp.y + 0.2f, side = 0.1f;
            bool measured = false;
            Mesh baked = new Mesh();
            foreach (SkinnedMeshRenderer smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.BakeMesh(baked, true);
                Matrix4x4 m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                Vector3[] verts = baked.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 q = m.MultiplyPoint3x4(verts[i]);
                    if (q.y < hp.y + 0.02f || Mathf.Abs(q.x - hp.x) > 0.4f || Mathf.Abs(q.z - hp.z) > 0.4f) continue;
                    if (!measured) { front = back = q.z; top = q.y; side = 0f; measured = true; }
                    front = Mathf.Max(front, q.z);
                    back = Mathf.Min(back, q.z);
                    top = Mathf.Max(top, q.y);
                    side = Mathf.Max(side, Mathf.Abs(q.x - hp.x));
                }
            }
            Destroy(baked);

            float h = Mathf.Max(0.12f, top - hp.y);
            float depth = Mathf.Max(0.1f, front - back);
            Vector3 center = new Vector3(hp.x, hp.y + h * 0.55f, (front + back) * 0.5f);
            Vector3 crown = new Vector3(hp.x, top, center.z);
            Quaternion rot = visual.rotation;
            Vector3 f = visual.forward, u = Vector3.up, r = visual.right;

            Material main = Tint(primary), accent = Tint(secondary);
            if (cartoonEyes)
            {
                Material white = Tint(Color.white, 0.85f), black = Tint(new Color(0.05f, 0.05f, 0.08f), 0.9f);
                eyes = new GameObject("Style_Eyes").transform;
                eyes.SetPositionAndRotation(center + u * h * 0.05f + f * (front - center.z - h * 0.04f), rot);
                eyes.SetParent(head, true);
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 e = eyes.position + r * s * side * 0.42f;
                    float er = h * 0.36f;
                    Part(PrimitiveType.Sphere, eyes, e, rot, new Vector3(er, er * 1.15f, er * 0.6f), white);
                    Part(PrimitiveType.Sphere, eyes, e + f * er * 0.26f + u * er * 0.05f, rot, new Vector3(er * 0.5f, er * 0.62f, er * 0.3f), black);
                }
            }

            float w = Mathf.Max(side, 0.08f);
            switch (accessory)
            {
                case Accessory.Mohawk:
                    for (int i = 0; i < 5; i++)
                    {
                        float t = i / 4f;
                        Vector3 p = crown + f * Mathf.Lerp(depth * 0.35f, -depth * 0.45f, t) + u * h * (0.12f - Mathf.Abs(t - 0.4f) * 0.15f);
                        Part(PrimitiveType.Sphere, head, p, rot * Quaternion.Euler(-20f + t * 50f, 0f, 0f), new Vector3(h * 0.16f, h * 0.55f, h * 0.3f), i % 2 == 0 ? accent : main);
                    }
                    break;
                case Accessory.Beanie:
                    Part(PrimitiveType.Sphere, head, crown - u * h * 0.2f, rot, new Vector3(w * 2.25f, h * 0.75f, depth * 1.1f), accent);
                    Part(PrimitiveType.Cylinder, head, crown - u * h * 0.42f, rot, new Vector3(w * 2.3f, h * 0.06f, depth * 1.12f), main);
                    Part(PrimitiveType.Sphere, head, crown + u * h * 0.22f, rot, Vector3.one * h * 0.32f, main);
                    break;
                case Accessory.Antenna:
                    Part(PrimitiveType.Cylinder, head, crown + u * h * 0.3f, rot, new Vector3(h * 0.05f, h * 0.3f, h * 0.05f), Tint(new Color(0.2f, 0.2f, 0.25f)));
                    Part(PrimitiveType.Sphere, head, crown + u * h * 0.65f, rot, Vector3.one * h * 0.25f, Tint(secondary, 0.8f, 1.5f));
                    break;
                case Accessory.Sprout:
                    Part(PrimitiveType.Cylinder, head, crown + u * h * 0.15f, rot, new Vector3(h * 0.05f, h * 0.15f, h * 0.05f), main);
                    foreach (float s in new[] { -1f, 1f })
                        Part(PrimitiveType.Sphere, head, crown + u * h * 0.32f + r * s * h * 0.17f, rot * Quaternion.Euler(0f, 0f, -s * 35f), new Vector3(h * 0.34f, h * 0.12f, h * 0.2f), accent);
                    break;
                case Accessory.WizardHat:
                {
                    Quaternion tilt = rot * Quaternion.Euler(-12f, 0f, 8f);
                    Vector3 basePoint = crown - u * h * 0.12f;
                    Part(PrimitiveType.Cylinder, head, basePoint, tilt, new Vector3(w * 3f, h * 0.03f, w * 3f), main);
                    for (int i = 0; i < 4; i++)
                    {
                        float k = 1f - i * 0.24f;
                        Part(PrimitiveType.Cylinder, head, basePoint + tilt * Vector3.up * h * (0.12f + i * 0.22f), tilt, new Vector3(w * 1.9f * k, h * 0.12f, w * 1.9f * k), i % 2 == 0 ? main : accent);
                    }
                    Part(PrimitiveType.Sphere, head, basePoint + tilt * Vector3.up * h * 0.98f, tilt, Vector3.one * h * 0.16f, Tint(secondary, 0.8f, 1.2f));
                    break;
                }
                case Accessory.BunnyEars:
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Quaternion q = rot * Quaternion.Euler(0f, 0f, -s * 14f);
                        Vector3 p = crown + r * s * w * 0.45f + u * h * 0.38f;
                        Part(PrimitiveType.Capsule, head, p, q, new Vector3(h * 0.22f, h * 0.38f, h * 0.1f), main);
                        Part(PrimitiveType.Capsule, head, p + f * h * 0.03f, q, new Vector3(h * 0.12f, h * 0.3f, h * 0.1f), accent);
                    }
                    break;
                case Accessory.TopHat:
                {
                    Material dark = Tint(secondary, 0.7f);
                    Part(PrimitiveType.Cylinder, head, crown, rot, new Vector3(w * 2.8f, h * 0.025f, w * 2.8f), dark);
                    Part(PrimitiveType.Cylinder, head, crown + u * h * 0.38f, rot, new Vector3(w * 1.7f, h * 0.38f, w * 1.7f), dark);
                    Part(PrimitiveType.Cylinder, head, crown + u * h * 0.12f, rot, new Vector3(w * 1.74f, h * 0.08f, w * 1.74f), main);
                    break;
                }
                case Accessory.Crown:
                {
                    Material gold = Tint(new Color(1f, 0.8f, 0.2f), 0.9f, 0.4f);
                    Part(PrimitiveType.Cylinder, head, crown + u * h * 0.02f, rot, new Vector3(w * 1.7f, h * 0.1f, w * 1.7f), gold);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * 60f * Mathf.Deg2Rad;
                        Vector3 p = crown + u * h * 0.2f + (r * Mathf.Sin(a) + f * Mathf.Cos(a)) * w * 0.8f;
                        Part(PrimitiveType.Cube, head, p, rot * Quaternion.Euler(0f, i * 60f, 45f), Vector3.one * h * 0.16f, gold);
                        if (i % 2 == 0) Part(PrimitiveType.Sphere, head, p + u * h * 0.14f, rot, Vector3.one * h * 0.1f, Tint(secondary, 0.9f, 1.2f));
                    }
                    break;
                }
            }

            // dizzy stars (shown while getting up after a hit)
            stars = new GameObject("Style_Stars").transform;
            stars.SetParent(transform, false);
            Material starMat = Tint(new Color(1f, 0.9f, 0.2f), 0.5f, 2.5f);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                Part(PrimitiveType.Cube, stars, stars.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.32f, Quaternion.Euler(45f, 0f, 45f), Vector3.one * 0.11f, starMat);
            }
            stars.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ motion

        // Remove last frame's additive overlay before Animator evaluates. This also prevents drift
        // on frozen poses (Idle/WaterFall) and unanimated bones.
        void Update() => RestoreAnimatorPose();

        void OnDisable() => RestoreAnimatorPose();

        void OnDestroy()
        {
            foreach (Material m in ownedMaterials) Destroy(m);
        }

        void RestoreAnimatorPose()
        {
            if (!overlayApplied) return;
            for (int i = 0; i < overlayBones.Length; i++)
                if (overlayBones[i] != null) overlayBones[i].localRotation = animatorRotations[i];
            overlayApplied = false;
        }

        void LateUpdate()
        {
            if (!ready || racer == null || !visual.gameObject.activeInHierarchy) return;
            for (int i = 0; i < overlayBones.Length; i++)
                if (overlayBones[i] != null) animatorRotations[i] = overlayBones[i].localRotation;
            overlayApplied = true;

            float dt = Time.deltaTime;
            float t = Time.time + seed * 10f;
            Racer.RacerState state = racer.State;
            Vector3 v = racer.MotionVelocity;
            float speed = v.magnitude;
            bool outOfRace = racer.IsEliminated;
            bool falling = racer.FallingTowardWater;
            bool locomotion = (state == Racer.RacerState.Running || state == Racer.RacerState.Finished) && !racer.IsWaiting && !falling;
            bool idle = state == Racer.RacerState.Idle || racer.IsWaiting || (state == Racer.RacerState.Finished && speed < 0.55f);
            float sink = racer.Submersion;
            float recoil = outOfRace ? Mathf.Clamp01((Time.time - racer.EliminatedTime) * 9f) : 0f;
            float fright = outOfRace || falling ? 1f : racer.SeesDanger ? (idle ? 0.3f : 0.52f) : 0f;
            runW = Damped(runW, locomotion ? Mathf.Clamp01(speed / 5.5f) : 0f, 11f, dt);
            idleW = Damped(idleW, idle ? 1f : 0f, 9f, dt);
            turnW = Damped(turnW, Mathf.Clamp(v.x / 3.4f, -1f, 1f), 9f, dt);
            frightW = Damped(frightW, fright, 13f, dt);
            phase += dt * speed * Mathf.Lerp(1.55f, 1.96f, seed);
            float stride = Mathf.Sin(phase);
            float land = Mathf.Cos(phase * 2f);
            float breath = Mathf.Sin(t * Mathf.Lerp(2.6f, 3.8f, seed));

            if (racer.LastHitTime > lastHit) { lastHit = racer.LastHitTime; squashVel -= 5.5f; headKick = Random.Range(-28f, 28f); }
            if (racer.LastBumpTime > lastBump + 0.25f) { lastBump = racer.LastBumpTime; squashVel -= 2.5f; headKick = Random.Range(-20f, 20f); bumpW = 1f; }
            // Substep the damped spring to keep deformation stable even at a low render frame rate.
            float remaining = Mathf.Min(dt, 0.1f);
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, 1f / 120f);
                squashVel += (-squash * 155f - squashVel * 11f) * step;
                squash = Mathf.Clamp(squash + squashVel * step, -0.3f, 0.3f);
                remaining -= step;
            }
            headKick = Mathf.MoveTowards(headKick, 0f, 70f * dt);
            bumpW = Damped(bumpW, 0f, 5.5f, dt);
            float stretch = Mathf.Clamp(squash - land * runW * 0.065f + breath * idleW * 0.022f
                + frightW * (0.068f - 0.225f * sink), -0.32f, 0.25f);
            float spread = 1f / Mathf.Sqrt(1f + stretch); // roughly preserve volume
            float vanish = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 1f, sink));
            visual.localScale = Vector3.Scale(baseScale, new Vector3(spread, 1f + stretch, spread)) * Mathf.Max(0.01f, vanish);
            float lift = (1f - land) * bounce * 0.65f * runW + breath * idleW * 0.013f;
            visual.localPosition = basePos + new Vector3(0f, lift, 0f);

            Vector3 f = visual.forward, r = visual.right, u = Vector3.up;
            // Layered weight shift, wind-up and counter-rotation (not a uniform tilt of the model).
            float wobble = Mathf.Sin(t * 17f) * frightW;
            Rotate(spine, r, leanAngle * runW + 2f * breath * idleW - 15f * frightW + 34f * sink);
            Rotate(spine, f, stride * 6f * runW - turnW * 11f + wobble * (outOfRace ? 9f : 3f));
            Rotate(chest, u, -stride * 10f * runW + breath * idleW * 3f + 6f * bumpW);
            Rotate(chest, r, 2.5f * idleW * Mathf.Sin(t * 3f + 0.6f) - recoil * 8f + 17f * sink);
            Rotate(neck, f, -stride * 3.5f * runW + turnW * 5f);

            if (idle && Time.time >= nextLook)
            {
                nextLook = Time.time + Random.Range(0.8f, 2.6f);
                lookYawTarget = Random.Range(-38f, 38f);
                lookPitchTarget = Random.Range(-9f, 12f);
            }
            lookYaw = Damped(lookYaw, idle ? lookYawTarget : 0f, 5f, dt);
            lookPitch = Damped(lookPitch, idle ? lookPitchTarget : 0f, 5f, dt);
            Rotate(head, u, lookYaw + headKick - stride * 4f * runW + 17f * wobble * (1f - sink));
            Rotate(head, r, -land * headBob * runW + lookPitch + frightW * 10f + sink * 28f);

            float swing = stride * armSwing * runW;
            Rotate(lArm, r, swing + 5f * breath * idleW);
            Rotate(rArm, r, -swing + 4f * Mathf.Sin(t * 2.4f) * idleW);
            Rotate(lArm, f, -12f * runW - 4f * turnW);
            Rotate(rArm, f, 12f * runW - 4f * turnW);
            Rotate(lFore, r, (stride + 1f) * 8f * runW + 6f * bumpW);
            Rotate(rFore, r, (1f - stride) * 8f * runW + 6f * bumpW);

            bool podium = racer.HasFinished && state == Racer.RacerState.Finished && racer.Place <= 3;
            celebrateW = Damped(celebrateW, podium && idle ? 1f : 0f, 6f, dt);
            if (celebrateW > 0.01f)
            {
                float wave = Mathf.Sin(t * 10f) * 0.32f;
                Rotate(chest, f, wave * 13f * celebrateW);
                AimArm(rArm, rFore, u + r * (0.44f + wave) + f * 0.25f, celebrateW);
                if (racer.IsCelebrating) AimArm(lArm, lFore, u - r * (0.44f - wave) + f * 0.25f, celebrateW);
            }
            float brace = Mathf.Max(frightW, bumpW * 0.72f);
            if (brace > 0.01f)
            {
                float flail = (1f - sink) * (outOfRace || falling ? 0.45f : 0.13f);
                float up = Mathf.Lerp(0.48f, 1.25f, Mathf.Max(recoil, falling ? 1f : 0f)) - sink * 1.8f;
                AimArm(lArm, lFore, u * up - r * (0.55f + flail * Mathf.Sin(t * 16f)) + f * (0.35f + flail * Mathf.Cos(t * 16f)), brace);
                AimArm(rArm, rFore, u * up + r * (0.55f + flail * Mathf.Sin(t * 19f + 1.3f)) + f * (0.35f + flail * Mathf.Cos(t * 19f)), brace);
            }

            if (eyes != null)
            {
                if (Time.time >= nextBlink)
                {
                    blinkUntil = Time.time + 0.12f;
                    nextBlink = Time.time + Random.Range(1.8f, 4.5f);
                }
                bool closed = state == Racer.RacerState.Knocked && Time.time - racer.LastHitTime < 0.65f
                    || Time.time < blinkUntil && frightW < 0.3f;
                float height = closed ? 0.12f : 1f + 0.32f * frightW - 0.78f * sink;
                eyes.localScale = new Vector3(1f + 0.1f * frightW, height, 1f);
            }

            if (stars != null)
            {
                bool dizzy = state == Racer.RacerState.Knocked && Time.time - racer.LastHitTime > 0.5f;
                if (stars.gameObject.activeSelf != dizzy) stars.gameObject.SetActive(dizzy);
                if (dizzy && head != null)
                {
                    stars.position = head.position + Vector3.up * 0.45f;
                    stars.rotation = Quaternion.Euler(0f, Time.time * 360f, 0f);
                }
            }
        }

        static float Damped(float value, float target, float rate, float dt) =>
            Mathf.Lerp(value, target, 1f - Mathf.Exp(-rate * dt));

        static void Rotate(Transform bone, Vector3 axis, float angle)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
        }

        static void AimArm(Transform upper, Transform lower, Vector3 direction, float weight)
        {
            if (upper == null || lower == null) return;
            Vector3 current = lower.position - upper.position;
            if (current.sqrMagnitude < 1e-6f) return;
            Quaternion delta = Quaternion.FromToRotation(current, direction);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight) * upper.rotation;
        }
    }
}
