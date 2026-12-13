using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ObstacleRace.EditorTools
{
    /// <summary>Asset part of the builder: textures, materials, animator controller, physics material, racer prefab.</summary>
    public static partial class ObstacleRaceBuilder
    {
        const string Root = "Assets/project/Materials/Race";
        const string TexDir = Root + "/Textures";
        const string MatDir = Root;
        const string PrefabDir = "Assets/project/Prefabs";
        const string ControllerPath = "Assets/project/Characters/Controllers/RaceRacer.controller";
        const string RacerPrefabPath = PrefabDir + "/Racer.prefab";
        const string PhysicsMaterialPath = Root + "/RacerNoFriction.asset";
        const string VolumeProfilePath = Root + "/RaceVolumeProfile.asset";

        // GUIDs of the already imported Mixamo assets (paths are used as a fallback)
        const string XBotGuid = "d8bf30673dbede74697520e8e57f4afd";
        const string RunGuid = "258a5fd8b9652e44a8d9b56b6f7fbe1b";
        const string FallGuid = "6eec7835b8c3dce4a96a0357c0cc96a2";
        const string GetUpGuid = "fa8a913764650e0429f6ad9d0ef959f4";
        const string XBotPath = "Assets/project/Characters/Models/X Bot.fbx";
        const string RunPath = "Assets/project/Characters/Animations/X Bot@Running.fbx";
        const string FallPath = "Assets/project/Characters/Animations/XBot_Fall.fbx";
        const string GetUpPath = "Assets/project/Characters/Animations/XBot_GetUp.fbx";

        const float RacerHeight = 1.8f;
        const float MaxKnockedTime = 4.2f;

        static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();
        static Texture2D texTile, texStripes, texChecker, texNoise, texWater, texPanel;
        static Shader litShader;

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static string ResolvePath(string guid, string fallback)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(p) ? fallback : p;
        }

        // ------------------------------------------------------------------ textures

        static void CreateTextures()
        {
            EnsureFolder(TexDir);
            texTile = SaveTexture("Tile", 128, (x, y) =>
            {
                int b = Mathf.Min(Mathf.Min(x, y), Mathf.Min(127 - x, 127 - y));
                float v = b < 3 ? 0.62f : b < 7 ? 0.8f : 0.95f - 0.05f * Mathf.PerlinNoise(x * 0.08f, y * 0.08f);
                return new Color(v, v, v, 1f);
            });
            texStripes = SaveTexture("Stripes", 128, (x, y) =>
            {
                bool s = ((x + y) / 32) % 2 == 0;
                float v = s ? 1f : 0.12f;
                return new Color(v, v, v, 1f);
            });
            texChecker = SaveTexture("Checker", 128, (x, y) =>
            {
                bool s = ((x / 16) + (y / 16)) % 2 == 0;
                float v = s ? 1f : 0.06f;
                return new Color(v, v, v, 1f);
            });
            texNoise = SaveTexture("Noise", 128, (x, y) =>
            {
                float n = Mathf.PerlinNoise(x * 0.11f, y * 0.11f) * 0.6f + Mathf.PerlinNoise(x * 0.37f + 13f, y * 0.37f) * 0.4f;
                float v = 0.78f + 0.22f * n;
                return new Color(v, v, v, 1f);
            });
            texWater = SaveTexture("Water", 128, (x, y) =>
            {
                float a = Mathf.Sin((x + 6f * Mathf.Sin(y * 0.098f)) * 0.196f) * 0.5f + 0.5f;
                float v = 0.82f + 0.18f * a * a;
                return new Color(v, v, v, 1f);
            });
            texPanel = SaveTexture("Panel", 64, (x, y) =>
            {
                int b = Mathf.Min(Mathf.Min(x, y), Mathf.Min(63 - x, 63 - y));
                float v = b < 4 ? 1f : 0.88f;
                return new Color(v, v, v, 1f);
            });
        }

        delegate Color Pixel(int x, int y);

        static Texture2D SaveTexture(string name, int size, Pixel pixel)
        {
            string path = TexDir + "/" + name + ".png";
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, pixel(x, y));
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 4;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ materials

        static Material Mat(string name, Color color, float smoothness = 0.35f, float metallic = 0f, Texture2D tex = null,
            Vector2? tiling = null, Color? emission = null)
        {
            if (materialCache.TryGetValue(name, out Material cached)) return cached;
            EnsureFolder(MatDir);
            if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");

            string path = MatDir + "/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(litShader);
            else m.shader = litShader;

            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            Vector2 t = tiling ?? Vector2.one;
            m.SetTexture("_BaseMap", tex);
            m.SetTexture("_MainTex", tex);
            m.SetTextureScale("_BaseMap", t);
            m.SetTextureScale("_MainTex", t);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            m.enableInstancing = true;

            if (isNew) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            materialCache[name] = m;
            return m;
        }

        static Material UnlitMat(string name, string shaderName, Color color)
        {
            if (materialCache.TryGetValue(name, out Material cached)) return cached;
            EnsureFolder(MatDir);
            Shader shader = Shader.Find(shaderName);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            string path = MatDir + "/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(shader);
            else m.shader = shader;
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            if (isNew) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            materialCache[name] = m;
            return m;
        }

        static Material SkyboxMaterial()
        {
            string path = MatDir + "/RaceSky.mat";
            Shader shader = Shader.Find("Skybox/Procedural");
            if (shader == null) return null;
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(shader);
            m.SetColor("_SkyTint", new Color(0.42f, 0.62f, 1f));
            m.SetColor("_GroundColor", new Color(0.33f, 0.52f, 0.72f));
            m.SetFloat("_AtmosphereThickness", 0.75f);
            m.SetFloat("_Exposure", 1.25f);
            m.SetFloat("_SunSize", 0.045f);
            if (isNew) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ animation

        static void ConfigureOneShotClip(string path)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
            foreach (ModelImporterClipAnimation c in clips)
            {
                // Root motion is not used by racers: bake the root into the pose so a falling body
                // really lies on the ground instead of floating at standing height.
                if (c.loopTime || !c.lockRootRotation || !c.keepOriginalOrientation || !c.lockRootHeightY ||
                    !c.keepOriginalPositionY || !c.lockRootPositionXZ || !c.keepOriginalPositionXZ) changed = true;
                c.loopTime = false;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = true;
            }
            if (!changed) return;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        static AnimationClip LoadClip(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        struct AnimSetup
        {
            public RuntimeAnimatorController controller;
            public float fallDuration;
            public float getUpDuration;
        }

        static AnimSetup CreateAnimatorController()
        {
            string fallPath = ResolvePath(FallGuid, FallPath);
            string getUpPath = ResolvePath(GetUpGuid, GetUpPath);
            ConfigureOneShotClip(fallPath);
            ConfigureOneShotClip(getUpPath);

            AnimationClip run = LoadClip(ResolvePath(RunGuid, RunPath));
            AnimationClip fall = LoadClip(fallPath);
            AnimationClip getUp = LoadClip(getUpPath);
            if (run == null || fall == null || getUp == null)
                throw new System.Exception("Obstacle Race: Mixamo clips not found (Running / Fall / GetUp).");

            const float IdlePoseTime = 0.97f;
            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            EnsureParameter(ctrl, "hit", AnimatorControllerParameterType.Trigger);
            EnsureParameter(ctrl, "RunSpeed", AnimatorControllerParameterType.Float, 1f);
            EnsureParameter(ctrl, "Waiting", AnimatorControllerParameterType.Bool, defaultBool: true);
            EnsureParameter(ctrl, "IdlePose", AnimatorControllerParameterType.Float, IdlePoseTime);
            EnsureParameter(ctrl, "Waterborne", AnimatorControllerParameterType.Bool);

            const float fallExit = 0.92f;
            const float getUpExit = 0.9f;
            float natural = fall.length * fallExit + getUp.length * getUpExit;
            float speed = Mathf.Max(1f, natural / MaxKnockedTime);

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            AnimatorState runState = RaceState(sm, "Running", 300f, 0f);
            runState.motion = run;
            runState.speedParameter = "RunSpeed";
            runState.speedParameterActive = true;
            AnimatorState fallState = RaceState(sm, "Fall", 300f, 120f);
            fallState.motion = fall;
            fallState.speed = speed;
            AnimatorState upState = RaceState(sm, "GetUp", 560f, 120f);
            upState.motion = getUp;
            upState.speed = speed;
            AnimatorState idleState = RaceState(sm, "Idle", 40f, 0f);
            AnimatorState waterState = RaceState(sm, "WaterFall", 560f, -110f);
            // The final GetUp frame is only a neutral standing pose sampled at a constant time.
            // WaterFall has no exit and RacerStyle performs the actual fear, flail and submersion.
            foreach (AnimatorState pose in new[] { idleState, waterState })
            {
                pose.motion = getUp;
                pose.timeParameter = "IdlePose";
                pose.timeParameterActive = true;
            }
            sm.defaultState = idleState;

            // Reconcile only the generated graph; keep the controller GUID, motions and unrelated states.
            foreach (AnimatorStateTransition t in sm.anyStateTransitions)
                if (t.destinationState == fallState || t.destinationState == waterState) sm.RemoveAnyStateTransition(t);
            foreach (AnimatorStateTransition t in waterState.transitions) waterState.RemoveTransition(t);
            AnimatorStateTransition water = sm.AddAnyStateTransition(waterState);
            water.AddCondition(AnimatorConditionMode.If, 0f, "Waterborne");
            water.hasExitTime = false;
            water.duration = 0.06f;
            water.hasFixedDuration = true;
            water.canTransitionToSelf = false;
            AnimatorStateTransition hit = sm.AddAnyStateTransition(fallState);
            hit.AddCondition(AnimatorConditionMode.If, 0f, "hit");
            hit.AddCondition(AnimatorConditionMode.IfNot, 0f, "Waterborne");
            hit.hasExitTime = false;
            hit.duration = 0.08f;
            hit.hasFixedDuration = true;
            hit.canTransitionToSelf = false;

            RaceTransition(runState, idleState, 0.25f, null, AnimatorConditionMode.If);
            RaceTransition(idleState, runState, 0.2f, null, AnimatorConditionMode.IfNot);
            RaceTransition(fallState, upState, 0.15f, fallExit, null);
            RaceTransition(upState, idleState, 0.2f, getUpExit, AnimatorConditionMode.If);
            RaceTransition(upState, runState, 0.25f, getUpExit, AnimatorConditionMode.IfNot);

            EditorUtility.SetDirty(ctrl);
            return new AnimSetup
            {
                controller = ctrl,
                fallDuration = fall.length * fallExit / speed + 0.05f,
                getUpDuration = getUp.length * getUpExit / speed
            };
        }

        static void EnsureParameter(AnimatorController ctrl, string name, AnimatorControllerParameterType type,
            float defaultFloat = 0f, bool defaultBool = false)
        {
            AnimatorControllerParameter p = ctrl.parameters.FirstOrDefault(parameter => parameter.name == name);
            if (p == null) ctrl.AddParameter(name, type);
            else if (p.type != type) throw new System.InvalidOperationException("RaceRacer parameter type mismatch: " + name);
            AnimatorControllerParameter[] parameters = ctrl.parameters;
            p = parameters.First(parameter => parameter.name == name);
            p.defaultFloat = defaultFloat;
            p.defaultBool = defaultBool;
            ctrl.parameters = parameters;
        }

        static AnimatorState RaceState(AnimatorStateMachine sm, string name, float x, float y)
        {
            return sm.states.Select(child => child.state).FirstOrDefault(state => state.name == name)
                ?? sm.AddState(name, new Vector3(x, y, 0f));
        }

        static void RaceTransition(AnimatorState from, AnimatorState to, float duration, float? exitTime, AnimatorConditionMode? waiting)
        {
            foreach (AnimatorStateTransition t in from.transitions)
                if (t.destinationState == to) from.RemoveTransition(t);
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.hasExitTime = exitTime.HasValue;
            if (exitTime.HasValue) transition.exitTime = exitTime.Value;
            transition.duration = duration;
            transition.hasFixedDuration = true;
            transition.AddCondition(AnimatorConditionMode.IfNot, 0f, "Waterborne");
            if (waiting.HasValue) transition.AddCondition(waiting.Value, 0f, "Waiting");
        }

        // ------------------------------------------------------------------ racer prefab

        static PhysicsMaterial CreatePhysicsMaterial()
        {
            PhysicsMaterial pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsMaterialPath);
            bool isNew = pm == null;
            if (isNew) pm = new PhysicsMaterial("RacerNoFriction");
            pm.dynamicFriction = 0f;
            pm.staticFriction = 0f;
            pm.bounciness = 0f;
            pm.frictionCombine = PhysicsMaterialCombine.Minimum;
            pm.bounceCombine = PhysicsMaterialCombine.Minimum;
            if (isNew) AssetDatabase.CreateAsset(pm, PhysicsMaterialPath);
            else EditorUtility.SetDirty(pm);
            return pm;
        }

        static GameObject CreateRacerPrefab(AnimSetup anim, PhysicsMaterial physicsMaterial)
        {
            EnsureFolder(PrefabDir);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ResolvePath(XBotGuid, XBotPath));
            if (modelAsset == null) throw new System.Exception("Obstacle Race: X Bot model not found.");

            GameObject root = new GameObject("Racer");
            Rigidbody body = root.AddComponent<Rigidbody>();
            body.mass = 70f;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = RigidbodyConstraints.FreezeRotation;

            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, RacerHeight * 0.5f, 0f);
            capsule.height = RacerHeight;
            capsule.radius = 0.35f;
            capsule.direction = 1;
            capsule.sharedMaterial = physicsMaterial;

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            NormalizeModel(model);

            Animator animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            if (animator.avatar == null)
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(modelAsset)).OfType<Avatar>().FirstOrDefault();
            animator.runtimeAnimatorController = anim.controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            Racer racer = root.AddComponent<Racer>();
            racer.animator = animator;
            racer.visual = model.transform;
            racer.fallDuration = anim.fallDuration;
            racer.getUpDuration = anim.getUpDuration;
            racer.lookAhead = 8f;
            racer.maxWaitTime = 25f;
            racer.minRunAnimSpeed = 0.3f;

            root.AddComponent<RacerStyle>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, RacerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Scales the imported model to RacerHeight and puts its feet on the pivot.</summary>
        static void NormalizeModel(GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            if (b.size.y > 0.2f && Mathf.Abs(b.size.y - RacerHeight) > 0.05f)
            {
                model.transform.localScale *= RacerHeight / b.size.y;
                b = renderers[0].bounds;
                foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            }
            float footOffset = b.min.y - model.transform.parent.position.y;
            if (Mathf.Abs(footOffset) > 0.02f) model.transform.localPosition -= new Vector3(0f, footOffset, 0f);
        }

        static void PaintRacer(GameObject racer, Material surface, Material joints)
        {
            foreach (SkinnedMeshRenderer smr in racer.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Material[] mats = smr.sharedMaterials;
                bool isJoints = smr.name.ToLowerInvariant().Contains("joint");
                for (int i = 0; i < mats.Length; i++)
                {
                    string matName = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                    mats[i] = isJoints || matName.Contains("joint") ? joints : surface;
                }
                smr.sharedMaterials = mats;
                if (PrefabUtility.IsPartOfPrefabInstance(smr)) PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
            }
        }
    }
}
