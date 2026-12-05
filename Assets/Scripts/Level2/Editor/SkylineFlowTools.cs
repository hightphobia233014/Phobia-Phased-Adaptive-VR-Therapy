using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using FearExposure.Level1;
using L2 = FearExposure.Confined.EditorTools.Level02Builder;

namespace FearExposure.Level2.EditorTools
{
    /// <summary>
    /// Level 1 Part 2 > Add Completion Celebration + Flow Fixes.
    /// Builds the end-of-mission celebration in Level-01-pt2 as real scene objects (firework particle systems,
    /// fanfare source, results card, "show again" chip), wires it to Level2Director, and switches off stray cameras
    /// that would render over the headset. Re-runnable: the old Celebration object is replaced.
    /// </summary>
    public static class SkylineFlowTools
    {
        public const string PartTwoPath = "Assets/Scenes/Level-01-pt2.unity";
        private const string FireworkMatPath = "Assets/Materials/Level2/M_Firework.mat";
        private const string FanfarePath = "Assets/Audio/Celebration/celebrationFanfare.wav";
        private const string BurstPath = "Assets/Audio/Celebration/fireworkBurst.wav";

        private static readonly Color Gold = new Color(1f, 0.84f, 0.45f);
        private static readonly Color Emerald = new Color(0.25f, 0.85f, 0.55f);
        private static readonly Color Ink = new Color(0.96f, 0.95f, 0.92f);

        [MenuItem("Level 1 Part 2/Add Completion Celebration + Flow Fixes", priority = 1)]
        public static void ApplyFromMenu()
        {
            StringBuilder log = new StringBuilder();
            RunOnScene(PartTwoPath, ApplyPartTwo, log);
            File.WriteAllText("Logs/SkylinePart2Flow.log", log.ToString());
            Debug.Log("[SkylineFlowTools] " + log);
        }

        /// <summary>Opens the scene additively if needed, runs the work with it active, saves it, and closes it again.</summary>
        internal static void RunOnScene(string path, Action<Scene, StringBuilder> work, StringBuilder log)
        {
            Scene s = SceneManager.GetSceneByPath(path);
            bool opened = false;
            if (!s.IsValid() || !s.isLoaded)
            {
                s = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                opened = true;
            }
            bool wasDirty = !opened && s.isDirty;
            Scene prev = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(s);
            try
            {
                work(s, log);
                VRThemeTools.ThemeScene(s);
                EditorSceneManager.MarkSceneDirty(s);
                if (wasDirty) log.AppendLine("NOTE: " + path + " had unsaved changes, so it was left open and unsaved. Save it yourself (Ctrl+S).");
                else
                {
                    EditorSceneManager.SaveScene(s);
                    log.AppendLine("Saved " + path);
                }
            }
            catch (Exception e)
            {
                log.AppendLine("FAILED: " + e);
                Debug.LogException(e);
            }
            finally
            {
                if (prev.IsValid() && prev.isLoaded) SceneManager.SetActiveScene(prev);
                if (opened && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(s, true);
            }
        }

        private static void ApplyPartTwo(Scene scene, StringBuilder log)
        {
            log.AppendLine("=== Skyline Part 2 flow pass " + DateTime.Now + " ===");
            Level2Director director = null;
            foreach (GameObject sceneRoot in scene.GetRootGameObjects())
            {
                director = sceneRoot.GetComponentInChildren<Level2Director>(true);
                if (director != null) break;
            }
            if (director == null) { log.AppendLine("ERROR: no Level2Director in " + scene.path); return; }

            DisableStrayCameras(scene, log);

            Transform old = director.transform.Find("Celebration");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            GameObject root = new GameObject("Celebration");
            root.transform.SetParent(director.transform, false);

            Vector3 landing = FindLandingPoint(scene, director.transform.position, log);
            root.transform.position = landing;

            // ---- fireworks: a ring of emitters around the finish deck so some are always in view
            Material fwMat = FireworkMaterial();
            Transform fxRoot = new GameObject("Fireworks").transform;
            fxRoot.SetParent(root.transform, false);
            Color[] palette =
            {
                new Color(1f, 0.78f, 0.3f), new Color(0.35f, 0.85f, 1f), new Color(1f, 0.4f, 0.55f),
                new Color(0.55f, 1f, 0.5f), new Color(0.8f, 0.55f, 1f), new Color(1f, 0.95f, 0.85f)
            };
            List<ParticleSystem> fx = new List<ParticleSystem>();
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f + 15f;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Vector3 pos = landing + dir * (75f + 12f * (i % 2)) + Vector3.up * (32f + 9f * (i % 3));
                fx.Add(Firework("Firework_" + (i + 1), fxRoot, pos, palette[i], palette[(i + 2) % palette.Length], fwMat));
            }

            // ---- sound
            AudioClip fan = AssetDatabase.LoadAssetAtPath<AudioClip>(FanfarePath);
            AudioClip burst = AssetDatabase.LoadAssetAtPath<AudioClip>(BurstPath);
            AudioSource fanSrc = root.AddComponent<AudioSource>();
            fanSrc.playOnAwake = false; fanSrc.spatialBlend = 0f; fanSrc.volume = 0.9f;
            GameObject fxAudio = new GameObject("FireworkAudio");
            fxAudio.transform.SetParent(root.transform, false);
            AudioSource fxSrc = fxAudio.AddComponent<AudioSource>();
            fxSrc.playOnAwake = false; fxSrc.spatialBlend = 0.85f; fxSrc.minDistance = 40f; fxSrc.maxDistance = 400f;
            fxSrc.rolloffMode = AudioRolloffMode.Linear; fxSrc.dopplerLevel = 0f;
            if (fan == null || burst == null) log.AppendLine("WARN: celebration clips missing in Assets/Audio/Celebration.");

            // ---- results card
            Canvas card = L2.WorldCanvas("CelebrationCard", root.transform, new Vector2(1200f, 880f), 0.001f, true);
            card.sortingOrder = 20;
            CanvasGroup group = card.gameObject.AddComponent<CanvasGroup>();
            Image bg = L2.Panel(card.transform, "Background", new Color(0.035f, 0.04f, 0.05f, 0.95f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            L2.Panel(bg.transform, "AccentTop", Gold, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -10f), Vector2.zero);
            L2.Panel(bg.transform, "AccentBottom", Emerald, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 6f));
            TextMeshProUGUI title = L2.Text(bg.transform, "Title", "Skyline complete", 64f, TextAlignmentOptions.Center, Gold,
                new Vector2(0f, 0.85f), Vector2.one, new Vector2(40f, 0f), new Vector2(-40f, -22f), FontStyles.Bold);
            TextMeshProUGUI sub = L2.Text(bg.transform, "Subtitle", "", 32f, TextAlignmentOptions.Center, Ink,
                new Vector2(0f, 0.7f), new Vector2(1f, 0.85f), new Vector2(60f, 0f), new Vector2(-60f, 0f));
            TextMeshProUGUI stats = L2.Text(bg.transform, "Stats", "", 34f, TextAlignmentOptions.Center, new Color(0.85f, 0.92f, 1f),
                new Vector2(0f, 0.5f), new Vector2(1f, 0.7f), new Vector2(60f, 0f), new Vector2(-60f, 0f));
            TextMeshProUGUI badges = L2.Text(bg.transform, "Badges", "", 32f, TextAlignmentOptions.Center, Emerald,
                new Vector2(0f, 0.42f), new Vector2(1f, 0.5f), new Vector2(60f, 0f), new Vector2(-60f, 0f), FontStyles.Bold);
            TextMeshProUGUI next = L2.Text(bg.transform, "Next", "", 30f, TextAlignmentOptions.Center, Ink,
                new Vector2(0f, 0.24f), new Vector2(1f, 0.42f), new Vector2(70f, 0f), new Vector2(-70f, 0f));
            Button cont = L2.UIButton(bg.transform, "ContinueButton", "Continue to Level 2", new Vector2(0.05f, 0.05f), new Vector2(0.6f, 0.2f),
                Vector2.zero, Vector2.zero, 40f, out _);
            Tint(cont, new Color(0.12f, 0.45f, 0.28f), Emerald);
            Button stay = L2.UIButton(bg.transform, "StayButton", "Enjoy the view", new Vector2(0.64f, 0.05f), new Vector2(0.95f, 0.2f),
                Vector2.zero, Vector2.zero, 34f, out _);
            FollowPanel follow = AddFollow(card.gameObject, 1.7f, -0.15f);

            // ---- "show again" chip (visible only while the card is hidden for the view)
            Canvas chip = L2.WorldCanvas("ShowResultsChip", root.transform, new Vector2(420f, 130f), 0.001f, true);
            chip.sortingOrder = 20;
            Image chipBg = L2.Panel(chip.transform, "Background", new Color(0.035f, 0.04f, 0.05f, 0.85f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Button chipBtn = L2.UIButton(chipBg.transform, "ShowResults", "Show results", new Vector2(0.04f, 0.1f), new Vector2(0.96f, 0.9f),
                Vector2.zero, Vector2.zero, 34f, out _);
            AddFollow(chip.gameObject, 1.6f, -0.55f);

            SkylineCompletionCelebration cel = root.AddComponent<SkylineCompletionCelebration>();
            cel.EditorConfigure(card, group, follow, title, sub, stats, badges, next, cont, stay, chip, chipBtn, fx.ToArray(), fanSrc, fxSrc, fan, burst);

            SerializedObject so = new SerializedObject(director);
            SerializedProperty p = so.FindProperty("celebration");
            if (p != null) { p.objectReferenceValue = cel; so.ApplyModifiedPropertiesWithoutUndo(); }
            log.AppendLine("Celebration built at " + landing + " (6 fireworks, fanfare, results card, show-again chip) and wired to Level2Director.");
        }

        private static Vector3 FindLandingPoint(Scene scene, Vector3 fallback, StringBuilder log)
        {
            string[] names = { "StandPlane_T3_LandingDeck", "T3_LandingDeck", "T3_EndMark", "T3_Paint_Finish_Label" };
            foreach (string n in names)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name != n) continue;
                        Collider c = t.GetComponent<Collider>();
                        if (c != null) return new Vector3(c.bounds.center.x, c.bounds.max.y, c.bounds.center.z);
                        Renderer r = t.GetComponent<Renderer>();
                        if (r != null) return new Vector3(r.bounds.center.x, r.bounds.max.y, r.bounds.center.z);
                        return t.position;
                    }
                }
            }
            log.AppendLine("WARN: T3 landing deck not found, celebration placed at the director.");
            return fallback;
        }

        private static void DisableStrayCameras(Scene scene, StringBuilder log)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
                {
                    if (!cam.enabled || cam.targetTexture != null) continue;
                    if (cam.GetComponentInParent<XROrigin>(true) != null) continue;
                    cam.enabled = false;
                    AudioListener al = cam.GetComponent<AudioListener>();
                    if (al != null) al.enabled = false;
                    log.AppendLine("Disabled stray camera '" + cam.name + "' (it would render over the headset view).");
                }
            }
        }

        private static ParticleSystem Firework(string name, Transform parent, Vector3 pos, Color a, Color b, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 2.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(13f, 21f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = 0.35f;
            main.maxParticles = 220;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 160), new ParticleSystem.Burst(0.12f, 40) });
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.5f;
            ParticleSystem.LimitVelocityOverLifetimeModule lv = ps.limitVelocityOverLifetime;
            lv.enabled = true; lv.limit = 6f; lv.dampen = 0.08f;
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.6f), new GradientColorKey(new Color(1f, 0.6f, 0.3f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.25f));
            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static Material FireworkMaterial()
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(FireworkMatPath);
            if (m != null) return m;
            Directory.CreateDirectory(Path.GetDirectoryName(FireworkMatPath));
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            m = new Material(s) { name = "M_Firework" };
            Texture2D tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            if (tex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            // URP particles: transparent + additive
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, FireworkMatPath);
            return m;
        }

        private static void Tint(Button b, Color normal, Color highlight)
        {
            ColorBlock cb = b.colors;
            cb.normalColor = normal; cb.selectedColor = normal; cb.highlightedColor = highlight;
            cb.pressedColor = Color.Lerp(highlight, Color.white, 0.4f);
            b.colors = cb;
            Image img = b.GetComponent<Image>();
            if (img != null) img.color = Color.white;
        }

        private static FollowPanel AddFollow(GameObject go, float distance, float heightOffset)
        {
            FollowPanel f = go.AddComponent<FollowPanel>();
            SerializedObject so = new SerializedObject(f);
            so.FindProperty("distance").floatValue = distance;
            so.FindProperty("heightOffset").floatValue = heightOffset;
            so.ApplyModifiedPropertiesWithoutUndo();
            return f;
        }
    }
}
