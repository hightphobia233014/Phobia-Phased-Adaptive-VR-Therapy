using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Level02 horror pass: builds every horror / polish feature into Assets/Scenes/Level02.unity as real saved
    /// GameObjects and components (nothing is created at Play time):
    /// sounds + audio bank, section music and shrinking time limits, blackout veil, section clock HUD, blackouts,
    /// wake-up blur, tutorial room dressing, the mysterious man (S2 wander, S3 generator run, S4 wall watch + stair
    /// run), S2 pull lever, S3 computer monitor + doors closing behind, S4 quakes / falling rocks / pipe water /
    /// falling ladder / player body / wall shimmy / parkour. Re-running replaces what it made last time.
    /// One Undo step (Edit > Undo). Menu: Tools > Level02 > Horror Pass. Also runs from Temp/HorrorPass.apply.
    /// Log: Logs/HorrorPass.log.
    /// </summary>
    public static partial class Level02HorrorPass
    {
        private const string ScenePath = "Assets/Scenes/Level02.unity";
        private const string LogPath = "Logs/HorrorPass.log";
        private const string AudioDir = "Assets/Audio/Confined/Horror";
        private const string GenDir = "Assets/Env/ConfinedSpaces/Horror";
        private const string RootName = "Horror";

        private static StringBuilder _log;
        private static double _nextPoll;
        private static Dictionary<string, Transform> _byName;
        private static Transform _root;
        private static Transform _level;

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
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists("Temp/HorrorPass.apply")) { File.Delete("Temp/HorrorPass.apply"); Apply(); }
        }

        [MenuItem("Tools/Level02/Horror Pass")]
        public static void Apply()
        {
            _log = new StringBuilder("=== HorrorPass " + System.DateTime.Now + " ===\n");
            try
            {
                Scene s = SceneManager.GetActiveScene();
                if (s.path != ScenePath) { _log.AppendLine("SKIPPED: open " + ScenePath + " first (active: " + s.path + ")."); return; }
                if (s.isDirty) { _log.AppendLine("SKIPPED: Level02 has unsaved changes. Save it and run again."); return; }

                Directory.CreateDirectory(GenDir);
                AssetDatabase.Refresh();
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Level02 Horror Pass");

                Index(s);
                _level = Need("[Level02]");
                Transform old = _level.Find(RootName);
                if (old != null) { _log.AppendLine("Replacing previous Horror root."); Undo.DestroyObjectImmediate(old.gameObject); Index(s); }
                _root = Make(RootName, _level, Vector3.zero, Quaternion.identity).transform;

                HorrorAudioBank bank = BuildAudio();
                SetupSections(bank);
                HorrorFX fx = BuildFX(bank);
                BuildClock(bank);
                RuntimeAnimatorController ctrl = BuildAnimator();

                FixHotProbes();
                BuildTutorialDressing();
                BuildSection1();
                StalkerNPC n2 = BuildNpc("NPC_S2", SectionId.TunnelNetwork, StalkerNPC.Behaviour.Wander, new Vector3(-14.5f, 0f, -65.4f), ctrl);
                BuildSection2(n2);
                StalkerNPC n3 = BuildNpc("NPC_S3", SectionId.Bunker, StalkerNPC.Behaviour.Scripted, new Vector3(-9.9f, 0f, -115.9f), ctrl);
                BuildSection3(n3);
                StalkerNPC n4 = BuildNpc("NPC_S4", SectionId.DamagedTunnel, StalkerNPC.Behaviour.Scripted, new Vector3(2.8f, 0.14f, -160.2f), ctrl);
                BuildSection4(n4);
                BuildPlayerBody(ctrl);
                BuildTweaks();

                Undo.CollapseUndoOperations(group);
                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
                AssetDatabase.SaveAssets();
                _log.AppendLine("\nSaved " + ScenePath + ".");
            }
            catch (System.Exception e)
            {
                _log.AppendLine("ERROR: " + e);
            }
            finally
            {
                File.WriteAllText(LogPath, _log.ToString());
                Debug.Log("[HorrorPass] done, see " + LogPath);
            }
        }

        // ================================================================== audio

        private static AudioClip Clip(string name)
        {
            string p = AudioDir + "/" + name + ".ogg";
            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            if (c == null) _log.AppendLine("  missing clip " + p);
            return c;
        }

        private static AudioClip[] Clips(params string[] names) { return names.Select(Clip).Where(c => c != null).ToArray(); }

        private static HorrorAudioBank BuildAudio()
        {
            _log.AppendLine("\n--- audio");
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                bool longBed = file.StartsWith("music_") || file.StartsWith("drone_");
                AudioImporterSampleSettings ss = imp.defaultSampleSettings;
                ss.loadType = longBed ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
                ss.compressionFormat = AudioCompressionFormat.Vorbis;
                ss.quality = longBed ? 0.45f : 0.6f;
                imp.defaultSampleSettings = ss;
                imp.forceToMono = !longBed && !file.StartsWith("stinger_");
                imp.loadInBackground = longBed;
                imp.SaveAndReimport();
            }

            string bankPath = AudioDir + "/HorrorAudioBank.asset";
            HorrorAudioBank b = AssetDatabase.LoadAssetAtPath<HorrorAudioBank>(bankPath);
            if (b == null) { b = ScriptableObject.CreateInstance<HorrorAudioBank>(); AssetDatabase.CreateAsset(b, bankPath); }
            b.laughs = Clips("laugh_01", "laugh_02", "laugh_03", "laugh_04", "laugh_05");
            b.whispers = Clips("whisper_GhostBreath");
            b.runSteps = Clip("npc_RunSteps");
            b.blackoutMusic = Clip("music_Blackout");
            b.stingers = Clips("stinger_HorrorHit", "stinger_Dark1", "stinger_Dark2", "stinger_Dark3", "stinger_Dark4", "stinger_Dark5");
            b.horrorDrone = Clip("drone_HorrorAmbient");
            b.anybodyHome = Clip("drone_AnybodyHome");
            b.heartbeatFast = Clip("heartbeat_Fast");
            b.clockTick = Clip("clock_Ticking");
            b.powerDown = Clip("power_Down");
            b.powerUp = Clip("power_Up");
            b.quakeShake = Clip("quake_Shake");
            b.quakeRumbleLoop = Clip("quake_RumbleLoop");
            b.caveIn = Clip("collapse_CaveIn");
            b.rockFalls = Clips("rock_Fall01", "rock_Fall02", "rock_Fall03", "rock_Fall04", "rock_Fall05");
            b.ladderFall = Clip("ladder_Fall");
            b.pipeCracks = Clips("pipe_Crack01", "pipe_Crack02", "pipe_Crack03", "pipe_Crack04", "pipe_Crack05");
            b.waterRushLoop = Clip("water_RushLoop");
            b.leverPull = Clip("lever_Pull");
            b.leverClank = Clip("lever_Clank");
            EditorUtility.SetDirty(b);
            _log.AppendLine("  HorrorAudioBank: " + b.laughs.Length + " laughs, " + b.stingers.Length + " stingers, " + b.pipeCracks.Length + " pipe cracks");
            return b;
        }

        // ================================================================== sections: music + time

        private static void SetupSections(HorrorAudioBank bank)
        {
            _log.AppendLine("\n--- sections");
            // shorter every section ("time decreases fast after each level"); Calm mode still x1.5
            Section("S1_NarrowingCorridor", 330f, Clip("music_S1_Corridor"));
            Section("S2_TunnelNetwork", 300f, Clip("music_S2_Tunnels"));
            Section("S3_Bunker", 240f, Clip("music_S3_Bunker"));
            Section("S4_DamagedTunnel", 180f, Clip("music_S4_Collapse"));
        }

        private static void Section(string name, float seconds, AudioClip music)
        {
            Transform t = Need(name);
            ConfinedSection cs = t.GetComponent<ConfinedSection>();
            var so = new SerializedObject(cs);
            so.FindProperty("timeLimitSeconds").floatValue = seconds;
            if (music != null) so.FindProperty("music").objectReferenceValue = music;
            so.ApplyModifiedProperties();
            _log.AppendLine("  " + name + ": " + seconds + " s, music " + (music != null ? music.name : "(kept)"));
        }

        // ================================================================== shared FX

        private static HorrorFX BuildFX(HorrorAudioBank bank)
        {
            _log.AppendLine("\n--- HorrorFX");
            GameObject go = Make("HorrorFX", _root, Vector3.zero, Quaternion.identity);
            AudioSource music = Source(go.transform, "HorrorMusic", null, false, 0f, false);
            AudioSource shot = Source(go.transform, "HorrorOneShot2D", null, false, 0f, false);

            // black veil: a copy of the white tint quad in front of the eyes
            ScreenTint white = Object.FindObjectsByType<ScreenTint>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Whiteout");
            ScreenTint veil = null;
            if (white != null)
            {
                Transform existing = white.transform.parent.Find("BlackVeil");
                if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
                GameObject v = Object.Instantiate(white.gameObject, white.transform.parent);
                v.name = "BlackVeil";
                Undo.RegisterCreatedObjectUndo(v, "veil");
                v.transform.localPosition = white.transform.localPosition + Vector3.back * 0.01f;
                veil = v.GetComponent<ScreenTint>();
                var so = new SerializedObject(veil);
                so.FindProperty("color").colorValue = Color.black;
                so.ApplyModifiedProperties();
                Renderer r = v.GetComponent<Renderer>();
                if (r != null) { r.enabled = false; r.sortingOrder = 50; }
                _log.AppendLine("  BlackVeil under " + white.transform.parent.name);
            }
            else _log.AppendLine("  WARNING: no Whiteout tint found - blackouts will only dim lights");

            HorrorFX fx = go.AddComponent<HorrorFX>();
            fx.EditorConfigure(bank, veil, music, shot);
            return fx;
        }

        // ================================================================== clock HUD

        private static void BuildClock(HorrorAudioBank bank)
        {
            _log.AppendLine("\n--- ClockHud");
            GameObject go = Make("ClockHud", _root, new Vector3(0f, 1.2f, 0f), Quaternion.identity);
            Canvas c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            c.sortingOrder = 40;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            CanvasGroup g = go.AddComponent<CanvasGroup>();
            g.alpha = 0f; g.interactable = false; g.blocksRaycasts = false;
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(240f, 300f);
            go.transform.localScale = Vector3.one * 0.00075f;

            Material uiTop = OverlayUIMaterial();
            Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            Image panel = Img(go.transform, "Panel", new Vector2(0f, 0f), new Vector2(240f, 300f), null, new Color(0.03f, 0.03f, 0.035f, 0.78f), uiTop);
            Img(go.transform, "Rim", new Vector2(0f, 30f), new Vector2(210f, 210f), knob, new Color(0.65f, 0.55f, 0.35f, 1f), uiTop);
            Img(go.transform, "Face", new Vector2(0f, 30f), new Vector2(196f, 196f), knob, new Color(0.08f, 0.07f, 0.06f, 1f), uiTop);
            Image fill = Img(go.transform, "Remaining", new Vector2(0f, 30f), new Vector2(184f, 184f), knob, new Color(0.95f, 0.8f, 0.35f, 0.85f), uiTop);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Radial360; fill.fillOrigin = (int)Image.Origin360.Top; fill.fillClockwise = false; fill.fillAmount = 1f;
            Img(go.transform, "Inner", new Vector2(0f, 30f), new Vector2(120f, 120f), knob, new Color(0.05f, 0.045f, 0.04f, 1f), uiTop);
            for (int i = 0; i < 12; i++)
            {
                Image tickMark = Img(go.transform, "Tick" + i, new Vector2(0f, 30f), new Vector2(5f, i % 3 == 0 ? 22f : 12f), null, new Color(0.9f, 0.85f, 0.7f, 1f), uiTop);
                RectTransform tr = tickMark.rectTransform;
                tr.pivot = new Vector2(0.5f, -3.6f * (i % 3 == 0 ? 0.9f : 1.6f));
                tr.anchoredPosition = new Vector2(0f, 30f);
                tr.localRotation = Quaternion.Euler(0f, 0f, -30f * i);
            }
            Image hand = Img(go.transform, "Hand", new Vector2(0f, 30f), new Vector2(7f, 86f), null, new Color(1f, 0.25f, 0.15f, 1f), uiTop);
            hand.rectTransform.pivot = new Vector2(0.5f, 0.06f);
            hand.rectTransform.anchoredPosition = new Vector2(0f, 30f);
            Img(go.transform, "Pin", new Vector2(0f, 30f), new Vector2(18f, 18f), knob, new Color(0.9f, 0.85f, 0.7f, 1f), uiTop);
            TMP_Text digits = Txt(go.transform, "Digits", new Vector2(0f, -112f), new Vector2(230f, 60f), "5:00", 52f, FontStyles.Bold);
            TMP_Text label = Txt(go.transform, "Label", new Vector2(0f, 136f), new Vector2(230f, 30f), "SECTION 1", 22f, FontStyles.Normal);
            label.color = new Color(0.8f, 0.75f, 0.6f);

            AudioSource tick = Source(go.transform, "Tick", bank.clockTick, true, 0f, false);
            tick.volume = 0.3f;
            ClockHud hud = go.AddComponent<ClockHud>();
            hud.EditorConfigure(g, fill, hand.rectTransform, digits, label, tick);
            panel.raycastTarget = false;
            _log.AppendLine("  analog + digital clock, ticking source (" + (bank.clockTick != null ? bank.clockTick.name : "none") + ")");
        }

        private static Material OverlayUIMaterial()
        {
            string p = GenDir + "/UI_AlwaysOnTop.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("UI/Default")); AssetDatabase.CreateAsset(m, p); }
            m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material OverlayTextMaterial(TMP_FontAsset font)
        {
            string p = GenDir + "/TMP_AlwaysOnTop.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null && font != null) { m = new Material(font.material); AssetDatabase.CreateAsset(m, p); }
            if (m == null) return null;
            if (m.HasProperty("unity_GUIZTestMode")) m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            if (m.HasProperty("_ZTestMode")) m.SetInt("_ZTestMode", (int)CompareFunction.Always);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Image Img(Transform parent, string name, Vector2 pos, Vector2 size, Sprite sprite, Color color, Material mat)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            Undo.RegisterCreatedObjectUndo(go, name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            Image i = go.GetComponent<Image>();
            i.sprite = sprite; i.color = color; i.raycastTarget = false;
            if (mat != null) i.material = mat;
            RectTransform rt = i.rectTransform;
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            return i;
        }

        private static TMP_Text Txt(Transform parent, string name, Vector2 pos, Vector2 size, string text, float fontSize, FontStyles style)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(go, name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = fontSize; t.fontStyle = style; t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false; t.color = Color.white; t.enableWordWrapping = true;
            Material top = OverlayTextMaterial(t.font != null ? t.font : TMP_Settings.defaultFontAsset);
            if (top != null) t.fontSharedMaterial = top;
            RectTransform rt = t.rectTransform;
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            return t;
        }

        // ================================================================== helpers

        private static void Index(Scene s)
        {
            _byName = new Dictionary<string, Transform>();
            foreach (GameObject r in s.GetRootGameObjects())
                foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                    if (!_byName.ContainsKey(t.name)) _byName[t.name] = t;
        }

        private static Transform Find(string name) { return _byName != null && _byName.TryGetValue(name, out Transform t) ? t : null; }

        private static Transform Need(string name)
        {
            Transform t = Find(name);
            if (t == null) throw new System.Exception("Scene object not found: " + name);
            return t;
        }

        private static IEnumerable<Transform> StartsWith(string prefix) { return _byName.Where(kv => kv.Key.StartsWith(prefix)).Select(kv => kv.Value).OrderBy(t => t.name); }

        private static GameObject Make(string name, Transform parent, Vector3 pos, Quaternion rot)
        {
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            return go;
        }

        private static Transform Group(string name) { return Make(name, _root, Vector3.zero, Quaternion.identity).transform; }

        /// <summary>A player zone standing on the floor at 'floor' (centre of its footprint), size in metres.</summary>
        private static ZoneVolume Zone(Transform parent, string name, Vector3 floor, Vector3 size)
        {
            GameObject go = Make(name, parent, floor, Quaternion.identity);
            ZoneVolume z = go.AddComponent<ZoneVolume>();
            z.ConfigureZone(new Vector3(0f, size.y * 0.5f, 0f), size);
            EditorUtility.SetDirty(z);
            return z;
        }

        private static Transform Point(Transform parent, string name, Vector3 pos, float yaw = 0f)
        {
            return Make(name, parent, pos, Quaternion.Euler(0f, yaw, 0f)).transform;
        }

        private static AudioSource Source(Transform parent, string name, AudioClip clip, bool loop, float spatial, bool playOnAwake)
        {
            GameObject go = Make(name, parent, parent.position, Quaternion.identity);
            AudioSource a = go.AddComponent<AudioSource>();
            a.clip = clip; a.loop = loop; a.playOnAwake = playOnAwake; a.spatialBlend = spatial;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1f; a.maxDistance = 12f; a.dopplerLevel = 0f;
            return a;
        }

        private static float FloorAt(Vector3 p, float fallback)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out RaycastHit h, 4f, ~0, QueryTriggerInteraction.Ignore)) return h.point.y;
            return fallback;
        }

        private static float CeilingAt(Vector3 p, float fallback)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.up, out RaycastHit h, 6f, ~0, QueryTriggerInteraction.Ignore)) return h.point.y;
            return fallback;
        }

        private static Material LitMaterial(string name, Color color, float smooth, Texture main = null, Texture normal = null, Color? emission = null)
        {
            string p = GenDir + "/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            if (main != null) m.SetTexture("_BaseMap", main);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private static void StripLightsAndStatic(GameObject go)
        {
            foreach (Light l in go.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        private static void RemoveColliders(GameObject go)
        {
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        }
    }
}
