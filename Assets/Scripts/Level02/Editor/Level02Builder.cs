using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Level 02 > Build Scene: creates Assets/Scenes/Level02.unity ("Fear Of Confined Spaces") from the five exported
    /// Blender sections. Everything it makes is a normal scene object with normal components (nothing is generated at
    /// runtime), so after the build you can move, tweak and re-wire anything by hand.
    ///
    /// Inputs (all inside Assets/Env/ConfinedSpaces):
    ///   Models/S1..S5_*.fbx            one FBX per Blender section, shared world frame
    ///   Data/S*_unity.json             materials (PBR values + texture names) and lights from the .blend files
    ///   Textures/                      1K diffuse / normal (jpg) and metallic-smoothness (png) maps
    /// The build runs in an additive scene, so whatever scene you have open is not touched.
    /// Re-running it rebuilds Level02.unity from scratch (hand edits in that scene are lost: copy them first).
    /// </summary>
    public static partial class Level02Builder
    {
        public const string Root = "Assets/Env/ConfinedSpaces";
        public const string ScenePath = "Assets/Scenes/Level02.unity";
        public const string MatDir = Root + "/Materials";
        public const string AudioDir = "Assets/Audio/Confined";

        internal static readonly string[] SectionKeys =
            { "S1_NarrowingCorridor", "S2_TunnelNetwork", "S3_Bunker", "S4_DamagedTunnel", "S5_Exit" };

        internal static StringBuilder Log;

        // Blender (x, y, z-up) -> Unity mapping, measured from the AXIS_PROBE_1_2_3 empty exported at Blender (1,2,3).
        private static readonly int[] s_axis = { 0, 2, 1 };
        private static readonly float[] s_sign = { -1f, 1f, -1f };
        private static float s_scale = 1f;

        /// <summary>Blender world position -> Unity world position.</summary>
        internal static Vector3 U(float bx, float by, float bz)
        {
            float[] b = { bx, by, bz };
            return new Vector3(s_sign[0] * b[s_axis[0]], s_sign[1] * b[s_axis[1]], s_sign[2] * b[s_axis[2]]) * s_scale;
        }

        /// <summary>Blender direction -> Unity direction (no scale).</summary>
        internal static Vector3 UD(float bx, float by, float bz)
        {
            float[] b = { bx, by, bz };
            return new Vector3(s_sign[0] * b[s_axis[0]], s_sign[1] * b[s_axis[1]], s_sign[2] * b[s_axis[2]]);
        }

        /// <summary>Rotation that faces a Blender horizontal direction, Unity up.</summary>
        internal static Quaternion Face(float bx, float by)
        {
            Vector3 d = UD(bx, by, 0f);
            return Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        /// <summary>Unity box (center, size) from a Blender AABB.</summary>
        internal static void Box(float x0, float y0, float z0, float x1, float y1, float z1, out Vector3 center, out Vector3 size)
        {
            center = U((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            Vector3 s = UD(x1 - x0, y1 - y0, z1 - z0) * s_scale;
            size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Level 02/Build Scene (Fear Of Confined Spaces)", priority = 1)]
        public static void BuildFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Build Level02",
                    "This (re)creates " + ScenePath + " from the Confined Spaces models.\n\nThe scene you have open is not changed. " +
                    "If Level02.unity already exists it is replaced.", "Build", "Cancel")) return;
            Build();
        }

        /// <summary>Entry point (menu, or the one-shot request file below).</summary>
        public static void Build()
        {
            Log = new StringBuilder();
            Log.AppendLine("=== Level02 build " + DateTime.Now + " ===");
            Scene previousActive = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                EditorUtility.DisplayProgressBar("Level02", "Textures and materials", 0.05f);
                Dictionary<string, Material> mats = BuildMaterials();
                EditorUtility.DisplayProgressBar("Level02", "Model import settings", 0.15f);
                ConfigureModels(mats);

                if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                SetupRenderSettings();

                EditorUtility.DisplayProgressBar("Level02", "Placing the five sections", 0.3f);
                BuildContext ctx = new BuildContext();
                PlaceEnvironment(ctx);
                EditorUtility.DisplayProgressBar("Level02", "Lights", 0.5f);
                BuildLights(ctx);
                EditorUtility.DisplayProgressBar("Level02", "Player, systems and UI", 0.6f);
                BuildSystems(ctx);
                EditorUtility.DisplayProgressBar("Level02", "Gameplay", 0.75f);
                BuildGameplay(ctx);
                EditorUtility.DisplayProgressBar("Level02", "Saving", 0.95f);
                VRThemeTools.ThemeScene(scene);   // shared UI theme, so a rebuild keeps the look

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AddToBuildSettings();
                Log.AppendLine("Saved " + ScenePath);
            }
            catch (Exception e)
            {
                Log.AppendLine("BUILD FAILED: " + e);
                Debug.LogException(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (previousActive.IsValid()) SceneManager.SetActiveScene(previousActive);
                if (scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
                File.WriteAllText("Logs/Level02Build.log", Log.ToString());
                Debug.Log("[Level02Builder] " + Log.ToString());
            }
        }

        // ------------------------------------------------------------------ one-shot request (lets the build run without clicking the menu)

        [InitializeOnLoadMethod]
        private static void CheckRequest()
        {
            const string req = "Temp/Level02Build.request";
            if (!File.Exists(req)) return;
            File.Delete(req);
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                Build();
            };
        }

        // ------------------------------------------------------------------ render settings

        private static void SetupRenderSettings()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.045f, 0.045f, 0.05f);
            RenderSettings.fog = false;
            RenderSettings.skybox = SkyMaterial();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.25f;
            Lightmapping.lightingSettings = GetLightingSettings();
        }

        internal const string SkyTexturePath = Root + "/Sky/Sky_Morning_Pano.png";
        internal const string SkyMaterialPath = Root + "/Sky/M_Sky_Morning.mat";

        /// <summary>
        /// Morning sky for the outside parts (Section 5 forest and road): a 4096 x 2048 equirectangular panorama
        /// on Skybox/Panoramic. Ambient light stays flat and dark on purpose (the tunnels must stay dark).
        /// </summary>
        internal static Material SkyMaterial()
        {
            TextureImporter ti = AssetImporter.GetAtPath(SkyTexturePath) as TextureImporter;
            if (ti == null)
            {
                Log.AppendLine("Sky: " + SkyTexturePath + " missing, using the default skybox.");
                return AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            }
            bool changed = ti.textureType != TextureImporterType.Default || ti.mipmapEnabled || ti.maxTextureSize != 4096
                || ti.wrapModeU != TextureWrapMode.Repeat || ti.wrapModeV != TextureWrapMode.Clamp || ti.npotScale != TextureImporterNPOTScale.None;
            if (changed)
            {
                ti.textureType = TextureImporterType.Default;
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = false;          // no mip seam where the panorama wraps around
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 4096;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyTexturePath);
            Shader sh = Shader.Find("Skybox/Panoramic");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Mapping", 1f);            // Latitude Longitude Layout
            m.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
            m.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
            m.SetFloat("_ImageType", 0f);          // 360 degrees
            m.SetFloat("_MirrorOnBack", 0f);
            m.SetFloat("_Layout", 0f);
            m.SetFloat("_Exposure", 1.05f);
            m.SetFloat("_Rotation", 0f);
            m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            if (isNew) AssetDatabase.CreateAsset(m, SkyMaterialPath); else EditorUtility.SetDirty(m);
            Log.AppendLine("Sky: " + SkyMaterialPath + " (Skybox/Panoramic, morning panorama).");
            return m;
        }

        private static LightingSettings GetLightingSettings()
        {
            const string p = Root + "/Data/Level02_Lighting.lighting";
            LightingSettings ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(p);
            if (ls == null)
            {
                ls = new LightingSettings();
                ls.bakedGI = true;
                ls.realtimeGI = false;
                ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
                ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
                ls.lightmapResolution = 6f;
                ls.lightmapMaxSize = 1024;
                ls.directSampleCount = 16;
                ls.indirectSampleCount = 128;
                ls.maxBounces = 2;
                ls.lightmapCompression = LightmapCompression.NormalQuality;
                AssetDatabase.CreateAsset(ls, p);
            }
            return ls;
        }

        private static void AddToBuildSettings()
        {
            List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < list.Count; i++) if (list[i].path == ScenePath) return;
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Log.AppendLine("Added Level02 to Build Settings (index " + (list.Count - 1) + ").");
        }

        // ------------------------------------------------------------------ data

        [Serializable] internal class LightData { public string name; public string type; public float[] pos; public float[] dir; public float[] color; public float energy; public float spot_deg; public float radius; public string collection; }
        [Serializable] internal class MatData { public string name; public float[] @base; public float metallic; public float roughness; public float[] emission; public float emission_strength; public float alpha; public string albedo; public string normal; public string ms; public string emission_tex; public float[] tiling; }
        [Serializable] internal class ObjData { public string name; public string type; public string collection; public string parent; }
        [Serializable] internal class SectionData { public string section; public LightData[] lights; public MatData[] materials; public ObjData[] objects; }

        internal static SectionData LoadData(string key)
        {
            string p = Root + "/Data/" + key + "_unity.json";
            return JsonUtility.FromJson<SectionData>(File.ReadAllText(p));
        }

        // ------------------------------------------------------------------ materials

        private static Dictionary<string, Material> BuildMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Root, "Materials");
            Dictionary<string, Material> mats = new Dictionary<string, Material>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            int made = 0;

            // texture import settings first (normal maps, linear MS maps)
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string key in SectionKeys)
                {
                    foreach (MatData m in LoadData(key).materials)
                    {
                        PrepTexture(m.normal, TextureImporterType.NormalMap, false);
                        PrepTexture(m.ms, TextureImporterType.Default, false);
                        PrepTexture(m.albedo, TextureImporterType.Default, true);
                        PrepTexture(m.emission_tex, TextureImporterType.Default, true);
                    }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }

            foreach (string key in SectionKeys)
            {
                foreach (MatData m in LoadData(key).materials)
                {
                    if (mats.ContainsKey(m.name)) continue;
                    string path = MatDir + "/" + Safe(m.name) + ".mat";
                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    bool isNew = mat == null;
                    if (isNew) mat = new Material(lit);
                    else mat.shader = lit;
                    FillMaterial(mat, m);
                    if (isNew) { AssetDatabase.CreateAsset(mat, path); made++; }
                    else EditorUtility.SetDirty(mat);
                    mats[m.name] = mat;
                }
            }
            AssetDatabase.SaveAssets();
            Log.AppendLine("Materials: " + mats.Count + " (" + made + " new) in " + MatDir);
            return mats;
        }

        private static string Safe(string n)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        private static Texture2D FindTexture(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string[] exts = { ".jpg", ".png", ".jpeg", ".tga" };
            foreach (string e in exts)
            {
                Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + name + e);
                if (t != null) return t;
            }
            return null;
        }

        private static void PrepTexture(string name, TextureImporterType type, bool srgb)
        {
            Texture2D t = FindTexture(name);
            if (t == null) return;
            TextureImporter ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
            if (ti == null) return;
            bool changed = false;
            if (ti.textureType != type) { ti.textureType = type; changed = true; }
            if (type != TextureImporterType.NormalMap && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; changed = true; }
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; changed = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
            if (changed) ti.SaveAndReimport();
        }

        private static void FillMaterial(Material mat, MatData m)
        {
            Color baseCol = m.@base != null && m.@base.Length >= 3 ? new Color(m.@base[0], m.@base[1], m.@base[2], 1f) : Color.gray;
            Vector2 tiling = m.tiling != null && m.tiling.Length >= 2 && m.tiling[0] > 0f ? new Vector2(m.tiling[0], m.tiling[1]) : Vector2.one;
            mat.SetColor("_BaseColor", baseCol);
            Texture2D albedo = FindTexture(m.albedo);
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", tiling);
            if (albedo != null) mat.SetColor("_BaseColor", Color.white);

            Texture2D normal = FindTexture(m.normal);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1f);
            if (normal != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");

            Texture2D ms = FindTexture(m.ms);
            mat.SetTexture("_MetallicGlossMap", ms);
            if (ms != null)
            {
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Smoothness", 1f);
                mat.SetFloat("_Metallic", 1f);
            }
            else
            {
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", Mathf.Clamp01(m.metallic));
                mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - m.roughness));
            }

            Color em = m.emission != null && m.emission.Length >= 3 ? new Color(m.emission[0], m.emission[1], m.emission[2]) : Color.black;
            float strength = Mathf.Min(m.emission_strength, 8f);
            Texture2D emTex = FindTexture(m.emission_tex);
            if ((em.maxColorComponent * strength > 0.001f) || emTex != null)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", (emTex != null && em.maxColorComponent < 0.001f ? Color.white : em) * Mathf.Max(strength, 0.2f));
                mat.SetTexture("_EmissionMap", emTex);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }

            bool transparent = m.alpha > 0.001f && m.alpha < 0.99f;
            if (transparent)
            {
                Color c = mat.GetColor("_BaseColor"); c.a = m.alpha; mat.SetColor("_BaseColor", c);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
                mat.SetOverrideTag("RenderType", "Opaque");
            }
        }

        // ------------------------------------------------------------------ models

        private static void ConfigureModels(Dictionary<string, Material> mats)
        {
            for (int i = 0; i < SectionKeys.Length; i++)
            {
                string path = Root + "/Models/" + SectionKeys[i] + ".fbx";
                ModelImporter mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) { Log.AppendLine("MISSING model " + path); continue; }
                bool changed = false;
                if (mi.importCameras) { mi.importCameras = false; changed = true; }
                if (mi.importLights) { mi.importLights = false; changed = true; }
                if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
                if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; changed = true; }
                // Lightmap UVs for the indoor sections (S5 is mostly outdoor foliage: realtime sun, no lightmaps).
                bool uv2 = i < 4;
                if (mi.generateSecondaryUV != uv2) { mi.generateSecondaryUV = uv2; changed = true; }
                if (mi.materialImportMode == ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; changed = true; }
                if (mi.meshCompression != ModelImporterMeshCompression.Medium) { mi.meshCompression = ModelImporterMeshCompression.Medium; changed = true; }

                Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> existing = mi.GetExternalObjectMap();
                foreach (MatData md in LoadData(SectionKeys[i]).materials)
                {
                    if (!mats.TryGetValue(md.name, out Material mat)) continue;
                    AssetImporter.SourceAssetIdentifier id = new AssetImporter.SourceAssetIdentifier(typeof(Material), md.name);
                    if (existing.TryGetValue(id, out UnityEngine.Object cur) && cur == mat) continue;
                    mi.AddRemap(id, mat);
                    changed = true;
                }
                if (changed)
                {
                    EditorUtility.DisplayProgressBar("Level02", "Re-importing " + SectionKeys[i] + " (can take a minute)", 0.15f + i * 0.03f);
                    mi.SaveAndReimport();
                }
                Log.AppendLine("Model " + SectionKeys[i] + (changed ? " re-imported" : " up to date"));
            }
        }

        // ------------------------------------------------------------------ shared build state

        internal class BuildContext
        {
            public GameObject levelRoot;
            public Transform systems;
            public Transform sectionsRoot;
            public readonly GameObject[] env = new GameObject[5];
            public readonly Dictionary<string, Transform>[] objs = new Dictionary<string, Transform>[5];
            public readonly Dictionary<string, Light>[] lights = new Dictionary<string, Light>[5];
            public readonly List<Light>[] eventLights = new List<Light>[5];
            public readonly Transform[] gameplay = new Transform[5];
            public ConfinedAudioBank bank;
            public Material fadeMat, tintMat, uiMat, hintMat, medMat, panelMat, batteryMat, safeFloorMat, safeWallMat;
            public Transform head, leftHand, rightHand, xrOrigin;
            public FearExposure.Level1.FadeOverlay fade;
            public InstructionPanelRefs instructions;
            public ConfinedDialog dialog;
            public ConfinedWristHud hud;
            public ScreenTint tint;
            public ConfinedInventory inventory;
            public Transform safeRoomPoint;

            public Transform Find(int s, string name)
            {
                Transform t;
                if (objs[s] != null && objs[s].TryGetValue(name, out t)) return t;
                Log.AppendLine("  (not found in " + SectionKeys[s] + ": " + name + ")");
                return null;
            }

            public Light L(int s, string name)
            {
                Light l;
                if (lights[s] != null && lights[s].TryGetValue(name, out l)) return l;
                Log.AppendLine("  (light not found in " + SectionKeys[s] + ": " + name + ")");
                return null;
            }

            public List<Transform> StartsWith(int s, string prefix)
            {
                List<Transform> r = new List<Transform>();
                if (objs[s] == null) return r;
                foreach (KeyValuePair<string, Transform> kv in objs[s]) if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) r.Add(kv.Value);
                r.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                return r;
            }
        }

        internal class InstructionPanelRefs { public FearExposure.Level1.InstructionPanel panel; }

        // ------------------------------------------------------------------ environment

        // Objects that never collide (decals, text, foliage, glow, tiny clutter, crawl ceilings you would snag on).
        private static readonly string[] NoColliderPrefixes =
        {
            "Paper", "Puddle", "Scratch", "DragMark", "Stencil", "Label", "Writing", "Poster", "Clue_", "Cable", "TrayCable",
            "LooseCable", "Fix_", "Bulkhead_", "EntryYellow", "Lamp", "Glow", "LightLeak", "Crawl_SagSlab", "Crawl_Rubble",
            "Crawl_Rebar", "Crawl_TornSleeve", "Squeeze_Rock", "Squeeze_Writing", "Descent_Rock", "Descent_Rope", "grass", "Grass", "shrub", "Shrub",
            "Sapling", "Forest", "Tree", "tree", "dead_tree", "OutsideMist", "Water_", "FloodWater", "Road_Rut", "Road_Puddle",
            "Battery_", "Figure_", "Hold_", "Ladder_Rung", "Ladder_BrokenRung", "Fuse_", "Med_Syringe", "Med_BloodPool", "BloodDrip", "HandSmear",
            "Camp_Tally", "Spall", "Lip_Rebar", "CeilingHang", "Corridor_Scratch", "Corridor_Lamp", "Corridor_GuideStripe", "Wall_",
            "Feedback_", "Button", "Console_Title", "Console_FuseLabel", "Sign_Text", "ExitSign_Text", "ExitArrow_Text", "SignText",
            "_Text", "_Label", "_Hazard", "Hazard", "Arr_Lamp", "Pump_Hang", "Pump_Indicator", "Rubble", "FloatDebris", "flood_lights_cable",
            "AXIS_PROBE", "Crawl_Glowstick", "Gen_TornCable", "Med_Strap", "Med_IVBag", "Med_Curtain", "Indicator", "Lever_", "Bunker_Beacon",
            "Bunker_Hazard", "EntryShutter_Beacon", "DroppedFlashlight", "Boot", "HardHat", "TornGlove", "Duct_FarGlow"
        };

        // Objects that move / switch at runtime (never static).
        private static readonly string[] DynamicPrefixes =
        {
            "Bunker_Door", "Bunker_Wheel", "Bunker_Spoke", "Bunker_Stencil", "Bunker_Lever", "Bunker_Beacon", "Battery_", "Figure_",
            "Fuse_", "EntryShutter", "MovingWall", "Lever_", "Button", "Feedback_", "Indicator1", "Indicator2", "Indicator3",
            "Hold_Crumbled", "ExitDoor_Leaf", "ExitDoor_PushBar", "ExitDoor_Sign", "ExitDoor_LightLeak", "Med_Curtain", "Console_FeedbackScreen",
            "Gen_Status", "L_", "Light_"
        };

        private static bool HasPrefix(string name, string[] list)
        {
            for (int i = 0; i < list.Length; i++)
                if (name.StartsWith(list[i], StringComparison.Ordinal) || (list[i].StartsWith("_") && name.Contains(list[i]))) return true;
            return false;
        }

        private static void PlaceEnvironment(BuildContext ctx)
        {
            ctx.levelRoot = new GameObject("[Level02]");
            GameObject envRoot = new GameObject("Environment");
            bool axisDone = false;
            int colliders = 0, statics = 0;

            for (int i = 0; i < SectionKeys.Length; i++)
            {
                GameObject wrapper = new GameObject("Env_" + SectionKeys[i]);
                wrapper.transform.SetParent(envRoot.transform, false);
                ctx.env[i] = wrapper;
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/" + SectionKeys[i] + ".fbx");
                if (model == null) { Log.AppendLine("MISSING model " + SectionKeys[i]); continue; }
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model, wrapper.scene);
                inst.transform.SetParent(wrapper.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Model";

                Dictionary<string, Transform> map = new Dictionary<string, Transform>();
                foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
                    if (t != inst.transform && !map.ContainsKey(t.name)) map[t.name] = t;
                ctx.objs[i] = map;

                if (map.TryGetValue("AXIS_PROBE_1_2_3", out Transform probe))
                {
                    if (!axisDone) { DeriveAxes(probe.position); axisDone = true; }
                    UnityEngine.Object.DestroyImmediate(probe.gameObject);
                    map.Remove("AXIS_PROBE_1_2_3");
                }

                foreach (Transform t in map.Values)
                {
                    MeshRenderer mr = t.GetComponent<MeshRenderer>();
                    MeshFilter mf = t.GetComponent<MeshFilter>();
                    bool dynamic = HasPrefix(t.name, DynamicPrefixes);
                    if (mr != null)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        if (!dynamic)
                        {
                            StaticEditorFlags f = StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
                            if (i < 4) f |= StaticEditorFlags.ContributeGI;
                            GameObjectUtility.SetStaticEditorFlags(t.gameObject, f);
                            statics++;
                        }
                    }
                    if (mf != null && mf.sharedMesh != null && !HasPrefix(t.name, NoColliderPrefixes))
                    {
                        // Huge decimated foliage / far props in S5 never need collision.
                        if (i == 4 && mf.sharedMesh.triangles.Length / 3 > 5000 && !t.name.Contains("Shell") && !t.name.StartsWith("Ground")) continue;
                        t.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                        colliders++;
                    }
                }
                Log.AppendLine("Section " + SectionKeys[i] + ": " + map.Count + " objects");
            }
            Log.AppendLine("Environment: " + colliders + " mesh colliders, " + statics + " static renderers. Axis map: unity[x,y,z] = blender[" +
                           s_axis[0] + "," + s_axis[1] + "," + s_axis[2] + "] * (" + s_sign[0] + "," + s_sign[1] + "," + s_sign[2] + ") * " + s_scale);
        }

        private static void DeriveAxes(Vector3 p)
        {
            float scale = p.magnitude / Mathf.Sqrt(14f);
            if (scale < 0.0001f) return;
            for (int i = 0; i < 3; i++)
            {
                float v = p[i] / scale;
                int j = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(v)) - 1, 0, 2);
                s_axis[i] = j;
                s_sign[i] = Mathf.Sign(v);
            }
            s_scale = scale;
        }

        // ------------------------------------------------------------------ lights

        private static void BuildLights(BuildContext ctx)
        {
            int n = 0;
            for (int i = 0; i < SectionKeys.Length; i++)
            {
                ctx.lights[i] = new Dictionary<string, Light>();
                ctx.eventLights[i] = new List<Light>();
                if (ctx.env[i] == null) continue;
                GameObject lr = new GameObject("Lights");
                lr.transform.SetParent(ctx.env[i].transform, false);
                foreach (LightData d in LoadData(SectionKeys[i]).lights)
                {
                    GameObject go = new GameObject(d.name);
                    go.transform.SetParent(lr.transform, false);
                    go.transform.position = U(d.pos[0], d.pos[1], d.pos[2]);
                    Vector3 dir = UD(d.dir[0], d.dir[1], d.dir[2]);
                    if (dir.sqrMagnitude > 0.0001f) go.transform.rotation = Quaternion.LookRotation(dir.normalized, Mathf.Abs(dir.normalized.y) > 0.95f ? Vector3.forward : Vector3.up);
                    Light l = go.AddComponent<Light>();
                    l.color = new Color(d.color[0], d.color[1], d.color[2]);
                    l.shadows = LightShadows.None;
                    float w = Mathf.Max(0.5f, d.energy);
                    switch (d.type)
                    {
                        case "SUN":
                            l.type = LightType.Directional;
                            l.intensity = Mathf.Clamp(d.energy * 0.25f, 0.3f, 1.6f);
                            l.shadows = LightShadows.Hard;
                            break;
                        case "SPOT":
                            l.type = LightType.Spot;
                            l.spotAngle = Mathf.Clamp(d.spot_deg, 5f, 170f);
                            l.innerSpotAngle = l.spotAngle * 0.6f;
                            l.intensity = Mathf.Clamp(Mathf.Sqrt(w) / 3f, 0.3f, 8f);
                            l.range = Mathf.Clamp(1.4f * Mathf.Sqrt(w), 3f, 24f);
                            break;
                        default: // POINT, AREA
                            l.type = LightType.Point;
                            l.intensity = Mathf.Clamp(Mathf.Sqrt(w) / 3f, 0.25f, 6f);
                            l.range = Mathf.Clamp(1.2f * Mathf.Sqrt(w), 2f, 18f);
                            break;
                    }
                    l.lightmapBakeType = LightmapBakeType.Realtime;
                    l.renderMode = LightRenderMode.Auto;
                    ctx.lights[i][d.name] = l;
                    n++;
                }
            }
            Log.AppendLine("Lights: " + n + " (all realtime until you run Level 02 > Bake Lighting).");
        }

        // ------------------------------------------------------------------ small object helpers

        internal static GameObject Make(string name, Transform parent, Vector3 worldPos, Quaternion worldRot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            return go;
        }

        internal static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 worldPos, Quaternion worldRot, Vector3 scale, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (!keepCollider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        internal static Material SimpleMat(string file, Color c, bool unlit, float emission = 0f, bool transparent = false)
        {
            string path = MatDir + "/" + file + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.SetColor("_BaseColor", c);
            if (!unlit) m.SetFloat("_Smoothness", 0.35f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent + 100;
                m.SetOverrideTag("RenderType", "Transparent");
            }
            if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Make a new parent at pivot and move the given objects under it (world pose kept).</summary>
        internal static Transform Group(string name, Transform parent, Vector3 pivot, Quaternion rot, IEnumerable<Transform> children)
        {
            GameObject g = Make(name, parent, pivot, rot);
            foreach (Transform c in children) if (c != null) c.SetParent(g.transform, true);
            return g.transform;
        }

        internal static void ClearStatic(Transform t)
        {
            foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(c.gameObject, 0);
        }

        internal static Bounds RendererBounds(Transform t)
        {
            Renderer[] rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 0.1f);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        internal static void RemoveColliders(Transform t)
        {
            foreach (Collider c in t.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        }
    }
}
