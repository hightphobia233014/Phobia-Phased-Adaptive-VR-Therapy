using System.Collections.Generic;
using System.IO;
using System.Text;
using FearExposure.Level1;
using FearExposure.Level2;
using FearExposure.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// UI > Build Panels Into Scenes.
/// Every panel that used to be created by code when you pressed Play now exists in the scene as real GameObjects
/// (Canvas, Image, TextMeshPro, Button), styled with VRTheme, hidden until the game shows it:
///   Level-01-pt2: task HUD, fear rating, bridge difficulty, task results, safe room (room, light and panel),
///                 lift cab panel and floor read-out, gaze reticle.
///   Level-01 / Level02 (and any scene with them): fall respawn menu, Level 1 completion card (final layout + pause button).
/// The scripts keep a fallback that builds a panel only if its scene objects are missing.
/// Re-runnable: each panel is replaced by a fresh copy. Backups go to Backups~/2026-12-05_before-panels the first time.
/// </summary>
public static class PanelBaker
{
    private static readonly string[] Scenes =
    {
        "Assets/Scenes/Level-01.unity",
        "Assets/Scenes/Level-01-pt2.unity",
        "Assets/Scenes/Level02.unity",
    };
    private const string BackupDir = "Backups~/2026-12-05_before-panels";
    private const string ThemeDir = "Assets/UI/Theme";
    private const string SafeRoomDir = "Assets/Env/SafeRoom";
    private const string PlayerDir = "Assets/Env/Player";

    private static StringBuilder _log;

    [MenuItem("UI/Build Panels Into Scenes", priority = 3)]
    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Run();
        EditorUtility.DisplayDialog("Panels", "Done. Details: Logs/PanelBake.log, previews in Logs/UIPreview.", "OK");
    }

    // Temp/PanelBake.request is picked up whenever Unity is idle (not compiling, importing or in Play mode),
    // checked every 2 s, so it also works without a recompile and waits out Play mode.
    private const string RequestFile = "Temp/PanelBake.request";
    private static double _nextPoll;

    [InitializeOnLoadMethod]
    private static void CheckRequest()
    {
        EditorApplication.update -= PollRequest;
        EditorApplication.update += PollRequest;
    }

    private static void PollRequest()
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
        _log.AppendLine("=== Panel bake " + System.DateTime.Now + " ===");
        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                {
                    _log.AppendLine("SKIPPED: " + SceneManager.GetSceneAt(i).path + " has unsaved changes. Save it and run again.");
                    return;
                }
            if (VRTheme.Assets == null) VRThemeTools.EnsureAssets();
            Backup();
            Directory.CreateDirectory("Logs/UIPreview");

            foreach (string path in Scenes)
            {
                if (!File.Exists(path)) continue;
                Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                _log.AppendLine("\n--- " + path);
                int n = BakeScene(s);
                if (n == 0) { _log.AppendLine("  nothing built in code here."); continue; }
                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
                _log.AppendLine("  Saved (" + n + " panels).");
                VRThemeTools.PreviewScene(s, Path.GetFileNameWithoutExtension(path));
            }
        }
        catch (System.Exception e) { _log.AppendLine("FAILED: " + e); Debug.LogException(e); }
        finally
        {
            try { if (setup != null && setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup); }
            catch (System.Exception e) { _log.AppendLine("Could not restore the open scenes: " + e.Message); }
            File.WriteAllText("Logs/PanelBake.log", _log.ToString());
            Debug.Log("[PanelBaker] " + _log);
        }
    }

    private static int BakeScene(Scene s)
    {
        int n = 0;
        bool isPart2 = s.path.EndsWith("Level-01-pt2.unity");

        if (isPart2)
        {
            Transform uiRoot = PanelRoot(s);
            n += Bake<TaskHudPanel>(s, uiRoot, "TaskHudPanel", p => p.EditorBake());
            n += Bake<FearRatingPanel>(s, uiRoot, "FearRatingPanel", p => p.EditorBake());
            n += Bake<DifficultySelectorPanel>(s, uiRoot, "DifficultySelectorPanel", p => p.EditorBake());
            n += Bake<TaskResultsPanel>(s, uiRoot, "TaskResultsPanel", p => p.EditorBake());
        }

        foreach (SafeRoomButton sr in Find<SafeRoomButton>(s))
        {
            Material wall = Mat("M_SafeRoom_Wall", new Color(0.20f, 0.24f, 0.30f));
            Material floor = Mat("M_SafeRoom_Floor", new Color(0.14f, 0.17f, 0.22f));
            sr.EditorBake(wall, floor);
            Done(sr, "safe room: calm room, warm light and panel (SafeRoom_Sanctuary)");
            n++;
        }
        foreach (ElevatorShaftSync es in Find<ElevatorShaftSync>(s))
        {
            es.EditorBake();
            Done(es, "lift: in-cab panel and floor read-out");
            n++;
        }
        foreach (GazeReticle gr in Find<GazeReticle>(s))
        {
            gr.EditorBake(CircleSprite("Reticle_Dot", false), CircleSprite("Reticle_Ring", true), OnTopMaterial());
            Done(gr, "gaze reticle (dot, progress ring, timer)");
            n++;
        }
        foreach (FallDeath fd in Find<FallDeath>(s))
        {
            fd.EditorBake();
            Done(fd, "fall respawn menu (hidden until a fall)");
            n++;
        }
        if (Find<PlayerRig>(s).Count > 0)
        {
            List<VRFeet> feet = Find<VRFeet>(s);
            VRFeet vf = feet.Count > 0 ? feet[0] : null;
            if (vf == null)
            {
                GameObject go = new GameObject("PlayerFeet Controller");
                SceneManager.MoveGameObjectToScene(go, s);
                Transform sys = SystemsRoot(s);
                if (sys != null) go.transform.SetParent(sys, false);
                vf = go.AddComponent<VRFeet>();
            }
            vf.EditorBake(Mat("M_Player_Shoe", new Color(0.13f, 0.13f, 0.15f), PlayerDir),
                          Mat("M_Player_Sole", new Color(0.85f, 0.85f, 0.82f), PlayerDir),
                          Mat("M_Player_Trousers", new Color(0.16f, 0.2f, 0.3f), PlayerDir));
            Done(vf, "player feet (shoes + lower legs under the XR Origin)");
            n++;
        }
        foreach (BirdFlock bf in Find<BirdFlock>(s))
        {
            BakeBirdSounds(bf, isPart2);
            Done(bf, "bird sounds: recorded calls" + (isPart2 ? " + sparrow chatter bed" : ""));
            n++;
        }
        n += FitWalkwayBoxes(s);
        List<CrumblingSlat> slats = Find<CrumblingSlat>(s);
        if (slats.Count > 0)
        {
            foreach (CrumblingSlat sl in slats) { sl.EditorFitColliders(); EditorUtility.SetDirty(sl.gameObject); foreach (Collider c in sl.GetComponents<Collider>()) EditorUtility.SetDirty(c); }
            _log.AppendLine("  fixed: " + slats.Count + " bridge slat colliders (fitted to each plank)");
            n++;
        }
        foreach (InstructionPanel ip in Find<InstructionPanel>(s))
        {
            ip.EditorBake();
            Done(ip, "guide card: instruction, timer bar, courage toast above it");
            n++;
        }
        foreach (CompletionScreen cs in Find<CompletionScreen>(s))
        {
            cs.EditorBake();
            Done(cs, "Level 1 completion card: final layout and pause button");
            n++;
        }
        return n;
    }

    // ------------------------------------------------------------------ helpers

    private static int Bake<T>(Scene s, Transform parent, string name, System.Action<T> bake) where T : MonoBehaviour
    {
        List<T> found = Find<T>(s);
        T panel = found.Count > 0 ? found[0] : null;
        if (panel == null)
        {
            GameObject go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, s);
            if (parent != null) go.transform.SetParent(parent, false);
            panel = go.AddComponent<T>();
            Undo.RegisterCreatedObjectUndo(go, "Build " + name);
        }
        bake(panel);
        Done(panel, name);
        return 1;
    }

    /// <summary>"[Level2]/UI Panels" (or a root "UI Panels" if the level root is not there).</summary>
    private static Transform PanelRoot(Scene s)
    {
        Transform levelRoot = null;
        foreach (GameObject r in s.GetRootGameObjects()) if (r.name == "[Level2]") levelRoot = r.transform;
        Transform existing = levelRoot != null ? levelRoot.Find("UI Panels") : null;
        if (existing != null) return existing;
        GameObject go = new GameObject("UI Panels");
        SceneManager.MoveGameObjectToScene(go, s);
        if (levelRoot != null) go.transform.SetParent(levelRoot, false);
        return go.transform;
    }

    private static void Done(Component c, string what)
    {
        foreach (Component comp in c.GetComponentsInChildren<Component>(true))
        {
            if (comp == null) continue;
            if (PrefabUtility.IsPartOfPrefabInstance(comp)) PrefabUtility.RecordPrefabInstancePropertyModifications(comp);
            EditorUtility.SetDirty(comp);
        }
        EditorUtility.SetDirty(c);
        int canvases = c.GetComponentsInChildren<Canvas>(true).Length;
        _log.AppendLine("  built: " + what + "  [" + PathOf(c.transform) + ", " + canvases + " canvas, "
                        + c.GetComponentsInChildren<Button>(true).Length + " buttons, "
                        + c.GetComponentsInChildren<TMPro.TMP_Text>(true).Length + " texts, scale " + c.transform.lossyScale.x.ToString("0.###") + "]");
    }

    private static List<T> Find<T>(Scene s) where T : Component
    {
        List<T> list = new List<T>();
        foreach (GameObject root in s.GetRootGameObjects()) list.AddRange(root.GetComponentsInChildren<T>(true));
        return list;
    }

    private static string PathOf(Transform t)
    {
        string p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    private static void Backup()
    {
        if (Directory.Exists(BackupDir)) return;
        Directory.CreateDirectory(BackupDir);
        foreach (string sc in Scenes)
            if (File.Exists(sc)) File.Copy(sc, System.IO.Path.Combine(BackupDir, System.IO.Path.GetFileName(sc)), true);
        _log.AppendLine("Backed up the scenes to " + BackupDir);
    }

    /// <summary>
    /// Solid box colliders that stick out above or beside their visible mesh by more than 0.2 m
    /// (e.g. a plank whose box was left at the default 1 m) make you walk on air or block a step.
    /// Fits them to the mesh. Triggers and slats are left alone.
    /// </summary>
    private static int FitWalkwayBoxes(Scene s)
    {
        int fixedN = 0;
        foreach (BoxCollider box in Find<BoxCollider>(s))
        {
            if (box.isTrigger || box.GetComponent<CrumblingSlat>() != null) continue;
            if (box.name.IndexOf("Plank", System.StringComparison.OrdinalIgnoreCase) < 0) continue; // railings may be tall on purpose
            MeshFilter mf = box.GetComponent<MeshFilter>();
            Renderer r = box.GetComponent<Renderer>();
            if (mf == null || mf.sharedMesh == null || r == null) continue;
            Bounds cb = box.bounds, rb = r.bounds;
            bool tooTall = cb.max.y - rb.max.y > 0.2f;
            bool tooWide = cb.size.x - rb.size.x > 0.2f || cb.size.z - rb.size.z > 0.2f;
            if (!tooTall && !tooWide) continue;
            Undo.RecordObject(box, "Fit box to mesh");
            box.center = mf.sharedMesh.bounds.center;
            box.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.0001f); // meshes can be modelled at 1/100 scale
            EditorUtility.SetDirty(box);
            _log.AppendLine("  fitted collider to its mesh: " + PathOf(box.transform) + " (was " + cb.size.ToString("F2") + ", now " + box.bounds.size.ToString("F2") + ")");
            fixedN++;
        }
        return fixedN;
    }

    private const string AmbienceDir = "Assets/Audio/Ambience";

    /// <summary>Recorded bird calls replace the synth chirps; pt2 (open rooftops) also gets a quiet sparrow bed.</summary>
    private static void BakeBirdSounds(BirdFlock bf, bool withBed)
    {
        List<AudioClip> calls = new List<AudioClip>();
        AudioClip flyBy = null;
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AmbienceDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            bool loop = file.StartsWith("Ambience_");
            AudioImporter ai = (AudioImporter)AssetImporter.GetAtPath(path);
            AudioImporterSampleSettings ss = ai.defaultSampleSettings;
            ss.compressionFormat = AudioCompressionFormat.Vorbis;
            ss.quality = loop ? 0.4f : 0.5f;
            ss.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            ss.preloadAudioData = true;
            ai.defaultSampleSettings = ss;
            ai.forceToMono = true;
            ai.loadInBackground = loop;
            ai.SaveAndReimport();
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (file == "Bird_Hawk_FlyBy") flyBy = clip;
            else if (file.StartsWith("Bird_")) calls.Add(clip);
        }
        if (calls.Count == 0) { _log.AppendLine("  (no bird clips in " + AmbienceDir + ")"); return; }
        bf.EditorSetCalls(calls.ToArray(), flyBy);

        Transform old = bf.transform.Find("BirdChatterBed");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        if (!withBed) return;
        AudioClip bed = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbienceDir + "/Ambience_SparrowChatter_Loop.ogg");
        if (bed == null) return;
        GameObject go = new GameObject("BirdChatterBed");
        go.transform.SetParent(bf.transform, false);
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = bed;
        src.loop = true;
        src.playOnAwake = true;
        src.volume = 0.16f;
        src.spatialBlend = 0f;
        src.priority = 200;
    }

    /// <summary>"[Level...]/Systems" if the scene has one.</summary>
    private static Transform SystemsRoot(Scene s)
    {
        foreach (GameObject r in s.GetRootGameObjects())
        {
            if (!r.name.StartsWith("[Level")) continue;
            Transform sys = r.transform.Find("Systems");
            if (sys != null) return sys;
        }
        return null;
    }

    private static Material Mat(string name, Color c, string dir = SafeRoomDir)
    {
        Directory.CreateDirectory(dir);
        string path = dir + "/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(sh) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Sprite CircleSprite(string name, bool ring)
    {
        string path = ThemeDir + "/" + name + ".png";
        Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sp != null) return sp;
        Texture2D t = GazeReticle.EditorCircle(ring);
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>UI material that ignores depth, so the reticle is never hidden inside geometry.</summary>
    private static Material OnTopMaterial()
    {
        string path = ThemeDir + "/M_UI_OnTop.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Graphic.defaultGraphicMaterial) { name = "M_UI_OnTop" };
        if (m.HasProperty("unity_GUIZTestMode")) m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
