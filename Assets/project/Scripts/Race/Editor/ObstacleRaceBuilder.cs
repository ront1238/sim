using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ObstacleRace.EditorTools
{
    /// <summary>
    /// Builds the playable demo scene Assets/project/Scenes/ObstacleRace.unity from the project's own assets
    /// (Mixamo X Bot + Running/Fall/GetUp, URP Lit). Menu: Tools > Obstacle Race > Build Race Scene.
    /// Batch mode: -executeMethod ObstacleRace.EditorTools.ObstacleRaceBuilder.BuildBatch
    /// Re-running the builder regenerates the scene and the generated assets (Assets/project/Materials/Race, Assets/project/Prefabs/Racer.prefab).
    /// </summary>
    public static partial class ObstacleRaceBuilder
    {
        public const string ScenePath = "Assets/project/Scenes/ObstacleRace.unity";

        const float HalfWidth = 6.25f;
        const float FinishZ = 214f;
        const float EndZ = 230f;
        const float TopY = 1f; // height of the final platform after the ramp

        static readonly float[] Lanes = { -4.5f, -3f, -1.5f, 0f, 1.5f, 3f, 4.5f };

        struct RacerDef
        {
            public string name;
            public Color color;
            public Color color2;
            public RacerStyle.Accessory accessory;
            public float speed;
            public float x;
            public float z;
        }

        // 8 racers on a two-row grid; every racer has its own colours, accessory and pace.
        static readonly RacerDef[] RacerDefs =
        {
            new RacerDef { name = "BLAZE", color = new Color(0.96f, 0.25f, 0.2f), color2 = new Color(1f, 0.8f, 0.15f), accessory = RacerStyle.Accessory.Mohawk, speed = 5.35f, x = -4.5f, z = -6f },
            new RacerDef { name = "FROST", color = new Color(0.25f, 0.6f, 1f), color2 = Color.white, accessory = RacerStyle.Accessory.Beanie, speed = 5.45f, x = -1.5f, z = -6f },
            new RacerDef { name = "BOLT", color = new Color(1f, 0.82f, 0.1f), color2 = new Color(0.15f, 0.15f, 0.2f), accessory = RacerStyle.Accessory.Antenna, speed = 5.6f, x = 1.5f, z = -6f },
            new RacerDef { name = "MINTY", color = new Color(0.3f, 0.9f, 0.55f), color2 = new Color(1f, 0.45f, 0.65f), accessory = RacerStyle.Accessory.Sprout, speed = 5.3f, x = 4.5f, z = -6f },
            new RacerDef { name = "ZIGZAG", color = new Color(0.62f, 0.35f, 1f), color2 = new Color(0.3f, 1f, 0.9f), accessory = RacerStyle.Accessory.WizardHat, speed = 5.5f, x = -3.75f, z = -8.5f },
            new RacerDef { name = "PEACHES", color = new Color(1f, 0.55f, 0.75f), color2 = Color.white, accessory = RacerStyle.Accessory.BunnyEars, speed = 5.4f, x = -1.25f, z = -8.5f },
            new RacerDef { name = "COCO", color = new Color(1f, 0.55f, 0.15f), color2 = new Color(0.35f, 0.2f, 0.12f), accessory = RacerStyle.Accessory.TopHat, speed = 5.55f, x = 1.25f, z = -8.5f },
            new RacerDef { name = "NOVA", color = new Color(0.1f, 0.85f, 0.95f), color2 = new Color(1f, 0.85f, 0.2f), accessory = RacerStyle.Accessory.Crown, speed = 5.25f, x = 3.75f, z = -8.5f },
        };

        static Transform track, obstacles, decor;
        static Font font;
        static System.Random rng;

        // materials used by the scene
        static Material mWhite, mDark, mMetal, mHazard, mHazardRed, mRail, mRailTop, mChecker, mWater, mGrass, mDirt,
            mTrunk, mLeaves, mPlatform, mGlow, mPadPink, mPadCyan, mPadLime, mPadOrange, mBanner, mBannerBlue, mStand;

        [MenuItem("Tools/Obstacle Race/Build Race Scene", priority = 0)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Obstacle Race", "ObstacleRace.unity already exists and will be regenerated. Continue?", "Rebuild", "Cancel"))
                return;
            Build();
            EditorUtility.DisplayDialog("Obstacle Race", "Scene built: " + ScenePath + "\nPress Play to start the race.", "OK");
        }

        [MenuItem("Tools/Obstacle Race/Open Race Scene", priority = 1)]
        public static void OpenScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) Build();
            else EditorSceneManager.OpenScene(ScenePath);
        }

        public static void BuildBatch()
        {
            Build();
            AssetDatabase.SaveAssets();
        }

        public static void Build()
        {
            materialCache.Clear();
            rng = new System.Random(20261201);
            try
            {
                EditorUtility.DisplayProgressBar("Obstacle Race", "Assets", 0.1f);
                EnsureFolder(Root);
                var managed = ReadManagedRoster();
                CreateTextures();
                CreatePalette();
                AnimSetup anim = CreateAnimatorController();
                PhysicsMaterial physicsMaterial = CreatePhysicsMaterial();
                GameObject racerPrefab = CreateRacerPrefab(anim, physicsMaterial);
                AssetDatabase.SaveAssets();

                EditorUtility.DisplayProgressBar("Obstacle Race", "Scene", 0.5f);
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                track = new GameObject("Track").transform;
                obstacles = new GameObject("Obstacles").transform;
                decor = new GameObject("Environment").transform;

                Light sun = BuildLighting();
                BuildTrack();
                StartGate gate = BuildStart();
                ParticleSystem[] confetti = BuildFinish();
                BuildObstacles();
                BuildCheckpoints();
                BuildEnvironment();
                List<Racer> racers = SpawnRacers(racerPrefab,managed);
                Camera cam = BuildCamera();
                BuildRaceSystems(racers, gate, confetti, cam);
                RenderSettings.sun = sun;

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AddSceneToBuildSettings();
                PlayerSettings.defaultScreenWidth = 1920;
                PlayerSettings.defaultScreenHeight = 1080;
                AssetDatabase.SaveAssets();
                Debug.Log("Obstacle Race: scene built at " + ScenePath);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void AddSceneToBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void CreatePalette()
        {
            mWhite = Mat("White", new Color(0.93f, 0.93f, 0.95f), 0.45f);
            mDark = Mat("DarkFrame", new Color(0.17f, 0.19f, 0.25f), 0.45f, 0.35f);
            mMetal = Mat("Metal", new Color(0.78f, 0.8f, 0.84f), 0.78f, 0.85f);
            mHazard = Mat("HazardStripes", new Color(1f, 0.78f, 0.08f), 0.55f, 0f, texStripes, new Vector2(2f, 2f));
            mHazardRed = Mat("HazardRed", new Color(0.95f, 0.18f, 0.2f), 0.65f);
            mRail = Mat("RailCushion", new Color(0.2f, 0.42f, 0.95f), 0.35f, 0f, texPanel, new Vector2(1f, 20f));
            mRailTop = Mat("RailTop", new Color(1f, 1f, 1f), 0.6f);
            mChecker = Mat("Checker", Color.white, 0.4f, 0f, texChecker, new Vector2(6f, 1f));
            mWater = Mat("Water", new Color(0.12f, 0.5f, 0.82f), 0.93f, 0f, texWater, new Vector2(80f, 80f));
            mGrass = Mat("Grass", new Color(0.38f, 0.78f, 0.3f), 0.15f, 0f, texNoise, new Vector2(2f, 2f));
            mDirt = Mat("Dirt", new Color(0.6f, 0.42f, 0.27f), 0.1f, 0f, texNoise, new Vector2(2f, 1f));
            mTrunk = Mat("Trunk", new Color(0.45f, 0.3f, 0.18f), 0.1f);
            mLeaves = Mat("Leaves", new Color(0.24f, 0.64f, 0.26f), 0.2f, 0f, texNoise);
            mPlatform = Mat("MovingPlatform", new Color(0.25f, 0.88f, 0.95f), 0.55f, 0f, texPanel, new Vector2(3f, 3f));
            mGlow = Mat("GlowStrip", new Color(1f, 0.92f, 0.45f), 0.5f, 0f, null, null, new Color(2.2f, 1.7f, 0.5f));
            mPadPink = Mat("PadPink", new Color(1f, 0.35f, 0.62f), 0.4f, 0f, texPanel, new Vector2(2f, 1f));
            mPadCyan = Mat("PadCyan", new Color(0.2f, 0.85f, 0.9f), 0.4f, 0f, texPanel, new Vector2(2f, 1f));
            mPadLime = Mat("PadLime", new Color(0.55f, 0.92f, 0.25f), 0.4f, 0f, texPanel, new Vector2(2f, 1f));
            mPadOrange = Mat("PadOrange", new Color(1f, 0.55f, 0.15f), 0.4f, 0f, texPanel, new Vector2(2f, 1f));
            mBanner = Mat("BannerRed", new Color(0.9f, 0.15f, 0.2f), 0.4f);
            mBannerBlue = Mat("BannerBlue", new Color(0.12f, 0.25f, 0.65f), 0.4f);
            mStand = Mat("Stand", new Color(0.82f, 0.84f, 0.9f), 0.3f, 0f, texTile, new Vector2(4f, 8f));
        }

        // ------------------------------------------------------------------ primitives

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale,
            Material material, bool collider = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material m, bool collider = true, Quaternion? rotation = null)
        {
            return Prim(PrimitiveType.Cube, name, parent, center, rotation ?? Quaternion.identity, size, m, collider);
        }

        /// <summary>Cylinder along its local Y axis (rotate it to change the axis).</summary>
        static GameObject Cyl(string name, Transform parent, Vector3 center, float radius, float height, Material m, bool collider = true, Quaternion? rotation = null)
        {
            return Prim(PrimitiveType.Cylinder, name, parent, center, rotation ?? Quaternion.identity, new Vector3(radius * 2f, height * 0.5f, radius * 2f), m, collider);
        }

        static GameObject Ball(string name, Transform parent, Vector3 center, float radius, Material m, bool collider = true)
        {
            return Prim(PrimitiveType.Sphere, name, parent, center, Quaternion.identity, Vector3.one * radius * 2f, m, collider);
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            return go.transform;
        }

        static Quaternion AlongX => Quaternion.Euler(0f, 0f, 90f);
        static Quaternion AlongZ => Quaternion.Euler(90f, 0f, 0f);

        static float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        static void Label(string text, Transform parent, Vector3 position, float yaw, float characterSize, Color color)
        {
            GameObject go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = font;
            tm.fontSize = 96;
            tm.characterSize = characterSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            if (font != null) mr.sharedMaterial = font.material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Text readable from both directions on a banner centered at position.</summary>
        static void DoubleLabel(string text, Transform parent, Vector3 position, float halfDepth, float characterSize, Color color)
        {
            Label(text, parent, position + Vector3.back * (halfDepth + 0.02f), 0f, characterSize, color);
            Label(text, parent, position + Vector3.forward * (halfDepth + 0.02f), 180f, characterSize, color);
        }

        // ------------------------------------------------------------------ lighting & camera

        static Light BuildLighting()
        {
            GameObject sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;

            Material sky = SkyboxMaterial();
            if (sky != null) RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.64f, 0.74f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.62f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.33f, 0.36f, 0.32f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.6f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.83f, 0.95f);
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 340f;

            // post-processing (URP volume)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null) AssetDatabase.DeleteAsset(VolumeProfilePath);
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.55f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.6f);
            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);
            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(14f);
            color.contrast.Override(8f);
            color.postExposure.Override(0.1f);
            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            foreach (VolumeComponent component in profile.components)
            {
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            GameObject volumeGo = new GameObject("PostProcessVolume");
            Volume volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            return sun;
        }

        static Camera BuildCamera()
        {
            GameObject go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            go.transform.SetPositionAndRotation(new Vector3(0f, 4f, -17f), Quaternion.Euler(12f, 0f, 0f));
            Camera cam = go.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.Skybox;
            go.AddComponent<AudioListener>();
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            go.AddComponent<RaceCameraDirector>();
            return cam;
        }

        static void BuildRaceSystems(List<Racer> racers, StartGate gate, ParticleSystem[] confetti, Camera cam)
        {
            GameObject go = new GameObject("RaceManager");
            RaceManager manager = go.AddComponent<RaceManager>();
            manager.lanes = (float[])Lanes.Clone();
            manager.startZ = -6f;
            manager.finishZ = FinishZ;
            manager.killY = -6f;
            manager.racers = racers;
            manager.startGate = gate;
            manager.finishEffects = confetti;

            GameObject hudGo = new GameObject("RaceHUD");
            RaceHUD hud = hudGo.AddComponent<RaceHUD>();
            hud.worldCamera = cam;
        }

        // ------------------------------------------------------------------ racers

        // Use only the saved lineup, never orphaned prefabs from cancelled imports.
        static Dictionary<string,GameObject> ReadManagedRoster()
        {
            var roster=new Dictionary<string,GameObject>();
            if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) return roster;
            var scene=SceneManager.GetSceneByPath(ScenePath);
            bool temporary=!scene.isLoaded;
            if(temporary) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            try
            {
                foreach(var manager in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<RaceManager>(true)))
                    foreach(var racer in manager.racers)
                    {
                        if(!racer || string.IsNullOrEmpty(racer.characterSlot)) continue;
                        var asset=PrefabUtility.GetCorrespondingObjectFromSource(racer.gameObject);
                        if(!asset) throw new System.InvalidOperationException("Missing managed prefab: "+racer.displayName);
                        roster.Add(racer.characterSlot,asset);
                    }
                return roster;
            }
            finally { if(temporary) EditorSceneManager.CloseScene(scene,true); }
        }

        static List<Racer> SpawnRacers(GameObject prefab,Dictionary<string,GameObject> managed)
        {
            Transform parent = new GameObject("Racers").transform;
            Material joints = Mat("Racer_Joints", new Color(0.12f, 0.12f, 0.15f), 0.6f, 0.4f);
            List<Racer> list = new List<Racer>();
            foreach (RacerDef def in RacerDefs)
            {
                if(managed.TryGetValue(def.name,out var personal))
                {
                    list.Add(((GameObject)PrefabUtility.InstantiatePrefab(personal,parent)).GetComponent<Racer>());
                    managed.Remove(def.name);
                    continue;
                }
                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.name = "Racer_" + def.name;
                go.transform.SetPositionAndRotation(new Vector3(def.x, 0.02f, def.z), Quaternion.identity);
                Racer racer = go.GetComponent<Racer>();
                racer.displayName = def.name;
                racer.color = def.color;
                racer.baseSpeed = def.speed;
                racer.speedVariance = 0.1f;
                Material accent = Mat("Racer_" + def.name + "_Accent", def.color2, 0.6f, 0.1f);
                PaintRacer(go, Mat("Racer_" + def.name, def.color, 0.65f, 0f, null, null, def.color * 0.08f), accent);
                RacerStyle style = go.GetComponent<RacerStyle>();
                if (style == null) style = go.AddComponent<RacerStyle>();
                style.primary = def.color;
                style.secondary = def.color2;
                style.accessory = def.accessory;
                PrefabUtility.RecordPrefabInstancePropertyModifications(style);
                PrefabUtility.RecordPrefabInstancePropertyModifications(racer);
                list.Add(racer);
            }
            foreach(var extra in managed.Values)
                list.Add(((GameObject)PrefabUtility.InstantiatePrefab(extra,parent)).GetComponent<Racer>());
            return list;
        }

        // ------------------------------------------------------------------ track

        static void Floor(string name, float z0, float z1, float top, Color color)
        {
            float len = z1 - z0;
            Material m = Mat("Floor_" + name, color, 0.25f, 0f, texTile, new Vector2(HalfWidth * 2f / 2.5f, len / 2.5f));
            Box("Floor_" + name, track, new Vector3(0f, top - 0.75f, (z0 + z1) * 0.5f), new Vector3(HalfWidth * 2f, 1.5f, len), m);
            // glowing edge strips
            Box("Edge_" + name + "_L", track, new Vector3(-HalfWidth + 0.05f, top + 0.005f, (z0 + z1) * 0.5f), new Vector3(0.1f, 0.02f, len), mGlow, false);
            Box("Edge_" + name + "_R", track, new Vector3(HalfWidth - 0.05f, top + 0.005f, (z0 + z1) * 0.5f), new Vector3(0.1f, 0.02f, len), mGlow, false);
            Supports(z0, z1, top - 1.5f);
        }

        static void Supports(float z0, float z1, float bottom)
        {
            for (float z = z0 + 3f; z < z1 - 1f; z += 10f)
            {
                foreach (float x in new[] { -4.5f, 4.5f })
                {
                    float h = bottom + 4f;
                    Cyl("Support", decor, new Vector3(x, bottom - h * 0.5f, z), 0.55f, h, mDark, false);
                }
            }
        }

        static void Rail(float side, float z0, float z1, float baseY)
        {
            float len = z1 - z0;
            float x = side * (HalfWidth + 0.25f);
            float mid = (z0 + z1) * 0.5f;
            Box("Rail", track, new Vector3(x, baseY + 0.45f, mid), new Vector3(0.5f, 0.9f, len), mRail);
            Cyl("RailTop", track, new Vector3(x, baseY + 0.9f, mid), 0.27f, len, mRailTop, false, AlongZ);
        }

        static void BuildTrack()
        {
            Floor("Start", -16f, 4f, 0f, new Color(0.3f, 0.55f, 0.95f));
            Floor("Sweeper", 4f, 20f, 0f, new Color(0.6f, 0.4f, 0.9f));
            Floor("Pendulums", 20f, 46f, 0f, new Color(0.2f, 0.72f, 0.68f));
            Floor("Slalom", 62f, 86f, 0f, new Color(1f, 0.6f, 0.25f));
            Floor("Windmills", 86f, 110f, 0f, new Color(0.95f, 0.4f, 0.6f));
            Floor("Final", 118f, 134f, TopY, new Color(0.3f, 0.55f, 0.95f));
            // 134 -> 160: narrow bridges over the water (built in BuildBridges), 160 -> 182: conveyor belts
            Floor("Doors", 182f, EndZ, TopY, new Color(0.98f, 0.75f, 0.2f));

            // ramp 110 -> 118 rising to TopY
            float rampLen = 8f;
            float angle = Mathf.Atan2(TopY, rampLen) * Mathf.Rad2Deg;
            Quaternion rampRot = Quaternion.Euler(-angle, 0f, 0f);
            float slopeLen = Mathf.Sqrt(rampLen * rampLen + TopY * TopY);
            Vector3 topCenter = new Vector3(0f, TopY * 0.5f, 114f);
            Material rampMat = Mat("Floor_Ramp", new Color(1f, 0.82f, 0.25f), 0.25f, 0f, texTile, new Vector2(5f, 3.2f));
            Box("Ramp", track, topCenter - rampRot * Vector3.up * 0.4f, new Vector3(HalfWidth * 2f, 0.8f, slopeLen + 0.1f), rampMat, true, rampRot);
            Box("RampBase", track, new Vector3(0f, -0.9f, 114f), new Vector3(HalfWidth * 2f, 1.2f, rampLen), mDark);

            // rails (gaps where the side pistons come out)
            foreach (float side in new[] { -1f, 1f })
            {
                Rail(side, -16f, 46f, 0f);
                Rail(side, 46f, 62f, 0f);
                if (side < 0f)
                {
                    Rail(side, 62f, 75f, 0f);
                    Rail(side, 77f, 110f, 0f);
                }
                else
                {
                    Rail(side, 62f, 69f, 0f);
                    Rail(side, 71f, 110f, 0f);
                }
                // ramp rail
                Quaternion r = rampRot;
                Vector3 c = new Vector3(side * (HalfWidth + 0.25f), TopY * 0.5f + 0.45f, 114f);
                Box("RampRail", track, c, new Vector3(0.5f, 0.9f, slopeLen), mRail, true, r);
                Rail(side, 118f, 134f, TopY);
                Rail(side, 160f, EndZ, TopY);
            }
            // pit rails stand on posts
            for (float z = 48f; z < 62f; z += 4f)
            {
                Cyl("PitPost", decor, new Vector3(-(HalfWidth + 0.25f), -1.6f, z), 0.2f, 3.2f, mMetal, false);
                Cyl("PitPost", decor, new Vector3(HalfWidth + 0.25f, -1.6f, z), 0.2f, 3.2f, mMetal, false);
            }
            // end wall
            Box("EndWall", track, new Vector3(0f, TopY + 1f, EndZ + 0.3f), new Vector3(HalfWidth * 2f + 1f, 2f, 0.6f), mRail);

            // water and kill zone
            GameObject water = Prim(PrimitiveType.Plane, "Water", decor, new Vector3(0f, -3.2f, 70f), Quaternion.identity, new Vector3(90f, 1f, 90f), mWater, false);
            water.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            GameObject kill = new GameObject("KillZone_Water");
            kill.transform.SetParent(track, false);
            kill.transform.position = new Vector3(0f, -2.6f, 105f);
            BoxCollider kc = kill.AddComponent<BoxCollider>();
            kc.isTrigger = true;
            kc.size = new Vector3(60f, 1f, 340f);
            KillZone waterTrigger = kill.AddComponent<KillZone>();
            waterTrigger.surfaceY = water.transform.position.y;
            waterTrigger.splashMaterial = UnlitMat("Confetti", "Universal Render Pipeline/Particles/Unlit", Color.white);
        }

        static StartGate BuildStart()
        {
            Transform start = Node("Start", track, Vector3.zero);
            // start gate
            GameObject gateGo = Box("StartGate", start, new Vector3(0f, 0.6f, -3f), new Vector3(HalfWidth * 2f - 0.1f, 1.2f, 0.4f), mHazard);
            Rigidbody rb = gateGo.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            StartGate gate = gateGo.AddComponent<StartGate>();
            gate.dropDistance = 1.7f;

            // start line and grid boxes
            Box("StartLine", start, new Vector3(0f, 0.01f, -2.5f), new Vector3(HalfWidth * 2f, 0.02f, 0.3f), mWhite, false);
            foreach (RacerDef def in RacerDefs)
            {
                Material m = Mat("Grid_" + def.name, def.color, 0.4f, 0f, null, null, def.color * 0.6f);
                Box("GridMark_" + def.name, start, new Vector3(def.x, 0.012f, def.z), new Vector3(1.2f, 0.02f, 1.2f), m, false);
            }

            Arch("StartArch", start, -1f, 0f, mBannerBlue, "START", Color.white);
            return gate;
        }

        static void Arch(string name, Transform parent, float z, float baseY, Material banner, string text, Color textColor)
        {
            Transform arch = Node(name, parent, new Vector3(0f, baseY, z));
            float h = 6.2f;
            foreach (float side in new[] { -1f, 1f })
            {
                Cyl("Pillar", arch, new Vector3(side * 7.2f, baseY + h * 0.5f, z), 0.45f, h, mWhite);
                Ball("PillarCap", arch, new Vector3(side * 7.2f, baseY + h + 0.2f, z), 0.6f, mGlow, false);
                Cyl("PillarRing", arch, new Vector3(side * 7.2f, baseY + 1.2f, z), 0.55f, 0.3f, banner, false);
            }
            Box("Beam", arch, new Vector3(0f, baseY + h - 0.4f, z), new Vector3(15f, 0.5f, 0.5f), mWhite, false);
            Box("Banner", arch, new Vector3(0f, baseY + h - 1.3f, z), new Vector3(10f, 1.5f, 0.3f), banner, false);
            Box("BannerTrimTop", arch, new Vector3(0f, baseY + h - 0.5f, z), new Vector3(10.2f, 0.12f, 0.36f), mChecker, false);
            Box("BannerTrimBottom", arch, new Vector3(0f, baseY + h - 2.07f, z), new Vector3(10.2f, 0.12f, 0.36f), mChecker, false);
            DoubleLabel(text, arch, new Vector3(0f, baseY + h - 1.3f, z), 0.15f, 0.11f, textColor);
        }

        static ParticleSystem[] BuildFinish()
        {
            Transform finish = Node("Finish", track, new Vector3(0f, TopY, FinishZ));
            Box("FinishLine", finish, new Vector3(0f, TopY + 0.012f, FinishZ), new Vector3(HalfWidth * 2f, 0.02f, 1.2f), mChecker, false);
            Arch("FinishArch", finish, FinishZ, TopY, mBanner, "FINISH", Color.white);

            GameObject trigger = new GameObject("FinishTrigger");
            trigger.transform.SetParent(finish, false);
            trigger.transform.position = new Vector3(0f, TopY, FinishZ);
            BoxCollider bc = trigger.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(0f, 2f, 0f);
            bc.size = new Vector3(HalfWidth * 2f, 4f, 0.6f);
            trigger.AddComponent<FinishLine>();

            // podium (decorative)
            Transform podium = Node("Podium", finish, new Vector3(0f, TopY, 226f));
            Box("Podium_1", podium, new Vector3(0f, TopY + 0.45f, 226f), new Vector3(2.2f, 0.9f, 2f), Mat("Gold", new Color(1f, 0.8f, 0.2f), 0.8f, 0.9f));
            Box("Podium_2", podium, new Vector3(-2.3f, TopY + 0.3f, 226f), new Vector3(2.2f, 0.6f, 2f), Mat("Silver", new Color(0.8f, 0.82f, 0.86f), 0.8f, 0.9f));
            Box("Podium_3", podium, new Vector3(2.3f, TopY + 0.2f, 226f), new Vector3(2.2f, 0.4f, 2f), Mat("Bronze", new Color(0.8f, 0.5f, 0.25f), 0.7f, 0.9f));
            Label("1", podium, new Vector3(0f, TopY + 0.45f, 224.98f), 0f, 0.07f, Color.white);
            Label("2", podium, new Vector3(-2.3f, TopY + 0.3f, 224.98f), 0f, 0.05f, Color.white);
            Label("3", podium, new Vector3(2.3f, TopY + 0.2f, 224.98f), 0f, 0.04f, Color.white);

            List<ParticleSystem> fx = new List<ParticleSystem>();
            fx.Add(Confetti("Confetti_L", finish, new Vector3(-6.2f, TopY + 0.5f, FinishZ + 1f), Quaternion.Euler(-70f, 25f, 0f)));
            fx.Add(Confetti("Confetti_R", finish, new Vector3(6.2f, TopY + 0.5f, FinishZ + 1f), Quaternion.Euler(-70f, -25f, 0f)));
            fx.Add(Confetti("Confetti_Top", finish, new Vector3(0f, TopY + 6f, FinishZ), Quaternion.Euler(-90f, 0f, 0f)));
            return fx.ToArray();
        }

        static ParticleSystem Confetti(string name, Transform parent, Vector3 position, Quaternion rotation)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 2f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.45f;
            main.maxParticles = 800;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.25f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.15f), 0.25f),
                    new GradientColorKey(new Color(0.25f, 0.9f, 0.4f), 0.5f), new GradientColorKey(new Color(0.25f, 0.6f, 1f), 0.75f),
                    new GradientColorKey(new Color(0.9f, 0.35f, 1f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            ParticleSystem.MinMaxGradient colors = new ParticleSystem.MinMaxGradient(g);
            colors.mode = ParticleSystemGradientMode.RandomColor;
            main.startColor = colors;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 220), new ParticleSystem.Burst(0.5f, 140), new ParticleSystem.Burst(1.1f, 100) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.4f;

            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
            rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = new ParticleSystem.MinMaxCurve(3.5f);
            limit.dampen = 0.08f;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            renderer.sharedMaterial = UnlitMat("Confetti", "Universal Render Pipeline/Particles/Unlit", Color.white);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        static void BuildCheckpoints()
        {
            Transform parent = Node("Checkpoints", track, Vector3.zero);
            float[] zs = { 20f, 42f, 64f, 87f, 108.5f, 121f, 162f, 184f, 202f };
            for (int i = 0; i < zs.Length; i++)
            {
                float y = zs[i] > 118f ? TopY : 0f;
                GameObject go = new GameObject("Checkpoint_" + i);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(0f, y, zs[i]);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.center = new Vector3(0f, 2f, 0f);
                bc.size = new Vector3(HalfWidth * 2f, 4f, 0.5f);
                go.AddComponent<Checkpoint>().index = i;
                // small flags marking the checkpoint
                foreach (float side in new[] { -1f, 1f })
                {
                    Cyl("CheckpointPole", go.transform, new Vector3(side * 6.95f, y + 1.4f, zs[i]), 0.06f, 2.8f, mMetal, false);
                    Box("CheckpointFlag", go.transform, new Vector3(side * 6.95f + side * -0.4f, y + 2.5f, zs[i]), new Vector3(0.8f, 0.5f, 0.04f), mPadLime, false);
                }
            }
        }
    }
}
