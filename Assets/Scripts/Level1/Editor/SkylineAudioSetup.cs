using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FearExposure.Level2;

namespace FearExposure.Level1.EditorTools
{
    /// <summary>
    /// Level 1 > Skyline Audio > Apply To Level-01 + Level-01-pt2
    ///
    /// Puts the "real city" pass into both skyline scenes as saved GameObjects (Undo-able when the scene is open):
    ///  • bird calls off (no gulls / doves / owl-like coos), city traffic recordings instead
    ///  • Doppler helicopter + siren fly-bys at floor 75 and on the floor-100 rooftop (DopplerFlyby)
    ///  • floor-50 wind gust (WindGustBlast on Step2_Window)
    ///  • fall cinematic (FallCinematic) wired to FallDeath (Level-01) and SafetyHarnessSystem (pt2)
    ///  • magnetic zipline grips (ZiplineMagneticHands on Task3_Zipline)
    /// Scenes that are not open are opened additively, saved and closed again, so the scene you are
    /// working in stays as it is. Also runs when Temp/SkylineAudio.request exists (checked every 2 s).
    /// Log: Logs/SkylineAudio.log
    /// </summary>
    public static class SkylineAudioSetup
    {
        private const string Level01 = "Assets/Scenes/Level-01.unity";
        private const string Level01Pt2 = "Assets/Scenes/Level-01-pt2.unity";
        private const string AudioDir = "Assets/Audio/City/";
        private const string RequestFile = "Temp/SkylineAudio.request";

        private static StringBuilder _log;
        private static double _nextPoll;

        [MenuItem("Level 1/Skyline Audio/Apply To Level-01 + Level-01-pt2")]
        public static void RunFromMenu()
        {
            Run();
            EditorUtility.DisplayDialog("Skyline Audio", "Done. Details in Logs/SkylineAudio.log", "OK");
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 2.0;
            if (!File.Exists(RequestFile)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            File.Delete(RequestFile);
            Run();
        }

        public static void Run()
        {
            _log = new StringBuilder();
            _log.AppendLine("=== Skyline audio " + System.DateTime.Now + " ===");
            try
            {
                ImportSettings();
                ProcessScene(Level01, ApplyLevel01);
                ProcessScene(Level01Pt2, ApplyPt2);
            }
            catch (System.Exception e) { _log.AppendLine("FAILED: " + e); Debug.LogException(e); }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText("Logs/SkylineAudio.log", _log.ToString());
                Debug.Log("[SkylineAudio] " + _log);
            }
        }

        /// <summary>Long loops stay compressed in memory (Quest RAM); short one-shots decompress for instant start.</summary>
        private static void ImportSettings()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioDir.TrimEnd('/') }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                AudioImporter imp = AssetImporter.GetAtPath(p) as AudioImporter;
                if (imp == null) continue;
                bool longLoop = p.Contains("_Loop") || p.Contains("Siren");
                AudioImporterSampleSettings ss = imp.defaultSampleSettings;
                ss.loadType = longLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                ss.compressionFormat = AudioCompressionFormat.Vorbis;
                ss.quality = 0.6f;
                imp.defaultSampleSettings = ss;
                imp.loadInBackground = false;
                imp.SaveAndReimport();
            }
            _log.AppendLine("Audio import settings set for " + AudioDir);
        }

        private static void ProcessScene(string path, System.Action<Scene> apply)
        {
            _log.AppendLine("\n--- " + path);
            Scene s = SceneManager.GetSceneByPath(path);
            bool openedHere = false;
            if (!s.IsValid() || !s.isLoaded)
            {
                s = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                openedHere = true;
            }
            else if (s.isDirty)
            {
                _log.AppendLine("  SKIPPED: open with unsaved changes. Save it and run again.");
                return;
            }

            apply(s);
            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);
            _log.AppendLine("  saved.");
            if (openedHere) EditorSceneManager.CloseScene(s, true);
        }

        // ------------------------------------------------------------------ Level-01

        private static void ApplyLevel01(Scene s)
        {
            Transform systems = Find(s, "[Level1]/Systems");
            if (systems == null) { _log.AppendLine("  [Level1]/Systems not found."); return; }

            ApplyCommon(s, systems);

            // Ambience controller city bed: recorded traffic + tram instead of generated noise.
            Transform cityBed = Find(s, "[Level1]/Systems/Ambience/City_Bed");
            if (cityBed != null)
            {
                AudioSource src = cityBed.GetComponent<AudioSource>();
                if (src == null) src = Undo.AddComponent<AudioSource>(cityBed.gameObject);
                Undo.RecordObject(src, "City bed");
                src.clip = Clip("City_TrafficTram_Loop.ogg");
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _log.AppendLine("  Ambience/City_Bed -> City_TrafficTram_Loop");
            }

            // Fall cinematic on FallDeath.
            FallCinematic fall = EnsureFallCinematic(systems);
            FallDeath fd = FirstIn<FallDeath>(s);
            if (fd != null)
            {
                Undo.RecordObject(fd, "Fall cinematic");
                fd.EditorSetFallCinematic(fall);
                _log.AppendLine("  FallDeath -> FallCinematic");
            }

            // Doppler fly-bys: floor 75 (lift passes y 300) and the floor-100 rooftop (y 400).
            DopplerFlyby flyby = EnsureFlyby(systems, out AudioSource heliA, out AudioSource heliB, out AudioSource siren);
            Undo.RecordObject(flyby, "Flybys");
            flyby.EditorSetPasses(new List<DopplerFlyby.Pass>
            {
                new DopplerFlyby.Pass { label = "Floor 75 helicopter", source = heliA, triggerFeetY = 298f, delaySeconds = 0.5f, passDistance = 40f, heightOffset = 6f, speed = 62f, halfLength = 280f, volume = 1f },
                new DopplerFlyby.Pass { label = "Floor 75 siren below", source = siren, triggerFeetY = 296f, delaySeconds = 3f, passDistance = 60f, heightOffset = -60f, speed = 30f, halfLength = 240f, volume = 0.8f },
                new DopplerFlyby.Pass { label = "Rooftop helicopter", source = heliB, triggerFeetY = 398f, delaySeconds = 4f, passDistance = 24f, heightOffset = 9f, speed = 68f, halfLength = 300f, volume = 1f, repeatEverySeconds = new Vector2(45f, 80f) },
            });
            _log.AppendLine("  DopplerFlyby: floor 75 helicopter + siren, floor 100 rooftop helicopter (repeats)");

            // Floor-50 wind gust when stepping up to spot the first building.
            Transform step2 = Find(s, "[Level1]/Step2_Window");
            WindowObservationStep wos = step2 != null ? step2.GetComponent<WindowObservationStep>() : null;
            if (wos != null)
            {
                Transform g = EnsureChild(step2, "WindGust_Floor50");
                WindGustBlast gust = g.GetComponent<WindGustBlast>();
                if (gust == null) gust = Undo.AddComponent<WindGustBlast>(g.gameObject);
                Transform a = EnsureChild(g, "GustAudio");
                AudioSource src = EnsureSource(a, Clip("Wind_StrongGust.ogg"), false, 0.45f, 0f);
                src.minDistance = 6f;
                src.maxDistance = 120f;
                Undo.RecordObject(gust, "Wind gust");
                gust.EditorSetSource(src);
                Undo.RecordObject(wos, "Wind gust");
                wos.EditorSetWindGust(gust);
                _log.AppendLine("  Step2_Window -> WindGust_Floor50 (Wind_StrongGust, rumble, 0.3 m push)");
            }
            else _log.AppendLine("  Step2_Window / WindowObservationStep not found.");
        }

        // ------------------------------------------------------------------ Level-01-pt2

        private static void ApplyPt2(Scene s)
        {
            Transform root = Find(s, "[Level2]");
            if (root == null) { _log.AppendLine("  [Level2] not found."); return; }

            ApplyCommon(s, root);

            Transform bed = Find(s, "[Level2]/ImmersionAndBirds/BirdChatterBed");
            if (bed == null) bed = Find(s, "[Level2]/ImmersionAndBirds/CityTrafficBed");
            if (bed != null)
            {
                Undo.RecordObject(bed.gameObject, "City bed");
                bed.gameObject.name = "CityTrafficBed";
                AudioSource src = bed.GetComponent<AudioSource>();
                if (src != null)
                {
                    Undo.RecordObject(src, "City bed");
                    src.clip = Clip("City_TrafficTram_Loop.ogg");
                    src.volume = 0.32f;
                    src.loop = true;
                }
                _log.AppendLine("  BirdChatterBed (sparrows) -> CityTrafficBed (City_TrafficTram_Loop)");
            }

            FallCinematic fall = EnsureFallCinematic(root);
            SafetyHarnessSystem harness = FirstIn<SafetyHarnessSystem>(s);
            if (harness != null)
            {
                Undo.RecordObject(harness, "Fall cinematic");
                harness.EditorSetFallCinematic(fall);
                _log.AppendLine("  SafetyHarnessSystem -> FallCinematic (zipline let-go fall)");
            }

            Task3Zipline zip = FirstIn<Task3Zipline>(s);
            if (zip != null)
            {
                ZiplineMagneticHands hands = zip.GetComponent<ZiplineMagneticHands>();
                if (hands == null) hands = Undo.AddComponent<ZiplineMagneticHands>(zip.gameObject);
                Undo.RecordObject(zip, "Magnetic hands");
                zip.EditorSetMagneticHands(hands);
                _log.AppendLine("  Task3Zipline -> ZiplineMagneticHands");
            }

            DopplerFlyby flyby = EnsureFlyby(root, out AudioSource heliA, out AudioSource heliB, out AudioSource siren);
            Undo.RecordObject(flyby, "Flybys");
            flyby.EditorSetPasses(new List<DopplerFlyby.Pass>
            {
                new DopplerFlyby.Pass { label = "Rooftop helicopter", source = heliA, triggerFeetY = 390f, delaySeconds = 25f, passDistance = 30f, heightOffset = 10f, speed = 66f, halfLength = 300f, volume = 1f, repeatEverySeconds = new Vector2(60f, 110f) },
                new DopplerFlyby.Pass { label = "Rooftop helicopter 2", source = heliB, triggerFeetY = 390f, delaySeconds = 70f, passDistance = 45f, heightOffset = -12f, speed = 58f, halfLength = 300f, volume = 0.9f, repeatEverySeconds = new Vector2(80f, 140f) },
                new DopplerFlyby.Pass { label = "Siren far below", source = siren, triggerFeetY = 390f, delaySeconds = 12f, passDistance = 70f, heightOffset = -80f, speed = 30f, halfLength = 240f, volume = 0.75f, repeatEverySeconds = new Vector2(35f, 70f) },
            });
            _log.AppendLine("  DopplerFlyby: rooftop helicopters + siren (repeating)");
        }

        // ------------------------------------------------------------------ shared

        private static void ApplyCommon(Scene s, Transform parent)
        {
            ImmersionDirector imm = FirstIn<ImmersionDirector>(s);
            if (imm != null)
            {
                Undo.RecordObject(imm, "City clip");
                imm.EditorSetCityClip(Clip("City_StreetTraffic_Loop.ogg"));
                _log.AppendLine("  ImmersionDirector city bed -> City_StreetTraffic_Loop");
            }
            foreach (BirdFlock b in AllIn<BirdFlock>(s))
            {
                Undo.RecordObject(b, "No bird calls");
                b.EditorSilenceCalls();
                _log.AppendLine("  BirdFlock '" + b.name + "': gull / dove / owl-like calls removed");
            }
        }

        private static FallCinematic EnsureFallCinematic(Transform parent)
        {
            Transform t = EnsureChild(parent, "FallCinematic");
            FallCinematic fc = t.GetComponent<FallCinematic>();
            if (fc == null) fc = Undo.AddComponent<FallCinematic>(t.gameObject);

            AudioSource scream = EnsureSource(EnsureChild(t, "FallScream"), Clip("Scream_Fall.ogg"), false, 0.6f, 3.2f);
            scream.minDistance = 4f;
            scream.maxDistance = 250f;
            AudioSource wind = EnsureSource(EnsureChild(t, "FallWindRush"), Clip("Wind_FallRush_Loop.ogg"), true, 0f, 0f);
            AudioSource close = EnsureSource(EnsureChild(t, "FallScreamClose"), Clip("Scream_Fall.ogg"), false, 0f, 0f);
            AudioSource heart = EnsureSource(EnsureChild(t, "FallHeartbeat"), Clip("Heartbeat_Fast_Loop.ogg"), true, 0f, 0f);
            AudioSource impact = EnsureSource(EnsureChild(t, "FallImpact"), Clip("Fall_Impact.ogg"), false, 0f, 0f);
            Renderer vision = EnsureVisionQuad(t);
            ParticleSystem streaks = EnsureStreaks(t);
            Undo.RecordObject(fc, "Fall cinematic");
            fc.EditorSetSources(scream, wind);
            fc.EditorSetExtras(close, heart, impact, vision, streaks);
            _log.AppendLine("  FallCinematic: scream (Doppler + close), wind, heartbeat, impact, red vision quad, wind streaks");
            return fc;
        }

        private const string VisionMatPath = "Assets/Materials/Level1/FallVision.mat";
        private const string VignettePath = "Assets/Materials/Level1/FallVignette.png";

        /// <summary>Red heartbeat vignette: a quad (no collider) with a transparent unlit material using a radial alpha texture.</summary>
        private static Renderer EnsureVisionQuad(Transform parent)
        {
            TextureImporter ti = AssetImporter.GetAtPath(VignettePath) as TextureImporter;
            if (ti != null && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp || ti.mipmapEnabled))
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(VisionMatPath);
            if (mat == null && AssetDatabase.CopyAsset("Assets/Materials/Level1/M_Fade.mat", VisionMatPath))
                mat = AssetDatabase.LoadAssetAtPath<Material>(VisionMatPath);
            if (mat != null)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(VignettePath);
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.55f, 0f, 0f, 0f));
                mat.renderQueue = 3999;   // under the fade quad (4000)
                EditorUtility.SetDirty(mat);
            }

            Transform q = EnsureChild(parent, "FallVisionQuad");
            MeshFilter mf = q.GetComponent<MeshFilter>();
            if (mf == null) mf = Undo.AddComponent<MeshFilter>(q.gameObject);
            mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            MeshRenderer mr = q.GetComponent<MeshRenderer>();
            if (mr == null) mr = Undo.AddComponent<MeshRenderer>(q.gameObject);
            Undo.RecordObject(mr, "Vision quad");
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
            return mr;
        }

        /// <summary>Thin white streaks in world space; stretched by the camera's own speed, so they rush past while falling.</summary>
        private static ParticleSystem EnsureStreaks(Transform parent)
        {
            Transform s = EnsureChild(parent, "FallWindStreaks");
            ParticleSystem ps = s.GetComponent<ParticleSystem>();
            if (ps == null) ps = Undo.AddComponent<ParticleSystem>(s.gameObject);
            Undo.RecordObject(ps, "Streaks");
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = 0.9f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = new Color(1f, 1f, 1f, 0.35f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            var em = ps.emission;
            em.rateOverTime = 260f;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(7f, 8f, 7f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            ParticleSystemRenderer r = s.GetComponent<ParticleSystemRenderer>();
            Undo.RecordObject(r, "Streaks");
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.cameraVelocityScale = 0.06f;
            r.velocityScale = 0f;
            r.lengthScale = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Material pm = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
            if (pm != null) r.sharedMaterial = pm;
            else _log.AppendLine("  WARNING: URP ParticlesUnlit.mat not found for streaks");
            return ps;
        }

        private static DopplerFlyby EnsureFlyby(Transform parent, out AudioSource heliA, out AudioSource heliB, out AudioSource siren)
        {
            Transform t = EnsureChild(parent, "DopplerFlybys");
            DopplerFlyby f = t.GetComponent<DopplerFlyby>();
            if (f == null) f = Undo.AddComponent<DopplerFlyby>(t.gameObject);
            heliA = FlybySource(EnsureChild(t, "Flyby_Helicopter_A"), Clip("Helicopter_Loop.ogg"), 2.2f, 18f);
            heliB = FlybySource(EnsureChild(t, "Flyby_Helicopter_B"), Clip("Helicopter_Loop.ogg"), 2.2f, 18f);
            siren = FlybySource(EnsureChild(t, "Flyby_Siren"), Clip("City_Siren_Distant.ogg"), 1.8f, 35f);
            return f;
        }

        private static AudioSource FlybySource(Transform t, AudioClip clip, float doppler, float minDist)
        {
            AudioSource s = EnsureSource(t, clip, true, 1f, doppler);
            s.minDistance = minDist;
            s.maxDistance = 700f;
            s.spread = 40f;
            return s;
        }

        private static AudioSource EnsureSource(Transform t, AudioClip clip, bool loop, float spatialBlend, float doppler)
        {
            AudioSource s = t.GetComponent<AudioSource>();
            if (s == null) s = Undo.AddComponent<AudioSource>(t.gameObject);
            Undo.RecordObject(s, "Audio source");
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = spatialBlend;
            s.dopplerLevel = doppler;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.volume = 1f;
            if (clip == null) _log.AppendLine("  WARNING: clip missing for " + t.name);
            return s;
        }

        private static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + file);

        private static Transform EnsureChild(Transform parent, string name)
        {
            Transform c = parent.Find(name);
            if (c != null) return c;
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform Find(Scene s, string path)
        {
            string[] parts = path.Split('/');
            foreach (GameObject root in s.GetRootGameObjects())
            {
                if (root.name != parts[0]) continue;
                Transform t = root.transform;
                for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
                if (t != null) return t;
            }
            return null;
        }

        private static T FirstIn<T>(Scene s) where T : Component
        {
            foreach (GameObject root in s.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        private static List<T> AllIn<T>(Scene s) where T : Component
        {
            List<T> list = new List<T>();
            foreach (GameObject root in s.GetRootGameObjects()) list.AddRange(root.GetComponentsInChildren<T>(true));
            return list;
        }
    }
}
