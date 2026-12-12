using System.Collections.Generic;
using System.IO;
using System.Text;
using FearExposure.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Phobia VR > Apply VR Theme (all levels).
/// 1. Makes the shared theme assets once: Inter Regular / SemiBold dynamic SDF fonts and a 9-sliced rounded
///    rectangle sprite, referenced by Assets/UI/Theme/Resources/VRThemeAssets.asset (read by <see cref="VRTheme"/>).
/// 2. Restyles every UI canvas in the Start scene, Level-01, Level-01-pt2 and Level02 in place (objects, layout,
///    references and listeners stay), saves each scene, and renders a preview of every canvas to Logs/UIPreview.
/// Diegetic props (keypad, console screen, painted bunker labels) keep their own look on purpose.
/// Re-runnable. Backups of the four scenes go to Backups~/2026-12-05_before-uitheme the first time.
/// </summary>
public static class VRThemeTools
{
    private const string ThemeDir = "Assets/UI/Theme";
    private const string ResourcesDir = ThemeDir + "/Resources";
    private const string AssetsPath = ResourcesDir + "/VRThemeAssets.asset";
    private const string SpritePath = ThemeDir + "/UI_Rounded48.png";
    private const string RegularTtf = "Assets/Fonts/Ttf/Inter-Regular.ttf";
    private const string StrongTtf = "Assets/Fonts/Ttf/Inter-SemiBold.ttf";
    private const string BackupDir = "Backups~/2026-12-05_before-uitheme";
    private const string PreviewDir = "Logs/UIPreview";

    private static readonly string[] Scenes =
    {
        "Assets/Scenes/1 Start Scene.unity",
        "Assets/Scenes/Level-01.unity",
        "Assets/Scenes/Level-01-pt2.unity",
        "Assets/Scenes/Level02.unity",
    };

    // World props that are part of the set dressing, not interface: keep their own (period / device) look.
    private static readonly HashSet<string> Diegetic = new HashSet<string>
    {
        "ConsoleDisplay", "Keypad", "BayLabel", "GateLabel", "LeverLabel", "MedLabel", "Sign",
    };

    private static StringBuilder _log;
    private const int PreviewLayer = 31;

    // ------------------------------------------------------------------ menu + request file

    [MenuItem("Phobia VR/Apply VR Theme (all levels)", priority = 1)]
    public static void ApplyAllFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        ApplyAll();
        EditorUtility.DisplayDialog("VR Theme", "Done. Details: Logs/VRTheme.log, previews in Logs/UIPreview.", "OK");
    }

    [MenuItem("Phobia VR/Apply VR Theme (open scene only)", priority = 2)]
    public static void ApplyOpenSceneFromMenu()
    {
        EnsureAssets();
        _log = new StringBuilder();
        ThemeScene(SceneManager.GetActiveScene());
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[VRTheme] " + _log);
    }

    [InitializeOnLoadMethod]
    private static void CheckRequest()
    {
        const string req = "Temp/VRTheme.request";
        if (!File.Exists(req)) return;
        File.Delete(req);
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            ApplyAll();
        };
    }

    // ------------------------------------------------------------------ all scenes

    public static void ApplyAll()
    {
        _log = new StringBuilder();
        _log.AppendLine("=== VR theme " + System.DateTime.Now + " ===");
        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                {
                    _log.AppendLine("SKIPPED: " + SceneManager.GetSceneAt(i).path + " has unsaved changes. Save it and run again.");
                    return;
                }

            EnsureAssets();
            Backup();
            Directory.CreateDirectory(PreviewDir);
            foreach (string f in Directory.GetFiles(PreviewDir, "*.png")) File.Delete(f);

            foreach (string path in Scenes)
            {
                if (!File.Exists(path)) { _log.AppendLine("Missing scene " + path); continue; }
                Scene s = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                _log.AppendLine("\n--- " + path);
                if (path.Contains("Start Scene"))
                {
                    StartMenuStyler.Run();   // its own layout pass, now built on the same theme
                    s = SceneManager.GetSceneByPath(path);
                    _log.AppendLine("Start menu restyled by StartMenuStyler (see Logs/StartMenuStyle.log).");
                    PreviewScene(s, "Start");
                    continue;
                }
                ThemeScene(s);
                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
                _log.AppendLine("Saved.");
                PreviewScene(s, Path.GetFileNameWithoutExtension(path));
            }
        }
        catch (System.Exception e) { _log.AppendLine("FAILED: " + e); Debug.LogException(e); }
        finally
        {
            try { if (setup != null && setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup); }
            catch (System.Exception e) { _log.AppendLine("Could not restore the open scenes: " + e.Message); }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/VRTheme.log", _log.ToString());
            Debug.Log("[VRTheme] " + _log);
        }
    }

    /// <summary>Themes every UI canvas in a scene (not the start menu card, not diegetic props). Builders call this too.</summary>
    public static void ThemeScene(Scene s)
    {
        if (_log == null) _log = new StringBuilder();
        if (VRTheme.Assets == null) EnsureAssets();
        foreach (Canvas c in RootCanvases(s))
        {
            if (Diegetic.Contains(c.name) || IsXrWidget(c)) { _log.AppendLine("  kept (prop): " + c.name); continue; }
            if (c.GetComponentInChildren<GameStartMenu>(true) != null) continue; // StartMenuStyler owns it
            if (OwnedByPanelScript(c)) { _log.AppendLine("  built by its own script (already themed): " + c.name); continue; }
            ThemeCanvas(c);
        }
    }

    private static void ThemeCanvas(Canvas c)
    {
        if (c.renderMode == RenderMode.WorldSpace)
        {
            CanvasScaler scaler = c.GetComponent<CanvasScaler>();
            if (scaler != null && scaler.enabled) scaler.enabled = false; // world-space size comes from scale, not screen
        }
        foreach (Transform t in c.GetComponentsInChildren<Transform>(true))
            if (t.name == "TopAccentBar" || t.name == "Styled_AccentBar") t.gameObject.SetActive(false);

        VRTheme.ApplyToCanvas(c);

        int small = 0;
        foreach (TMP_Text t in c.GetComponentsInChildren<TMP_Text>(true))
            if (!t.enableAutoSizing && t.fontSize < VRTheme.MinReadableSize) small++;
        foreach (Component comp in c.GetComponentsInChildren<Component>(true))
        {
            if (comp == null) continue;
            if (PrefabUtility.IsPartOfPrefabInstance(comp)) PrefabUtility.RecordPrefabInstancePropertyModifications(comp);
            EditorUtility.SetDirty(comp);
        }
        _log.AppendLine("  themed: " + PathOf(c.transform) + "  (" + c.GetComponentsInChildren<Selectable>(true).Length + " controls, "
                        + c.GetComponentsInChildren<TMP_Text>(true).Length + " texts" + (small > 0 ? ", " + small + " small texts kept: wrist-size canvas" : "") + ")");
    }

    /// <summary>Panels made by PanelBaker from their own scripts: already on the theme, and their selection states are deliberate.</summary>
    private static bool OwnedByPanelScript(Canvas c)
    {
        for (Transform t = c.transform; t != null; t = t.parent)
        {
            if (t.name == "SafeRoom_Sanctuary") return true;
            if (t.GetComponent<FearExposure.Level1.InstructionPanel>()) return true;
            if (t.GetComponent<FearExposure.Level2.TaskHudPanel>() || t.GetComponent<FearExposure.Level2.FearRatingPanel>()
                || t.GetComponent<FearExposure.Level2.DifficultySelectorPanel>() || t.GetComponent<FearExposure.Level2.TaskResultsPanel>()
                || t.GetComponent<FearExposure.Level2.ElevatorShaftSync>() || t.GetComponent<FearExposure.Level1.FallDeath>()
                || t.GetComponent<FearExposure.Level1.GazeReticle>())
                return true;
        }
        return false;
    }

    /// <summary>XR Interaction Toolkit widgets (teleport anchors etc.) keep their own icons.</summary>
    private static bool IsXrWidget(Canvas c)
    {
        for (Transform t = c.transform; t != null; t = t.parent)
            if (t.name.Contains("Teleport")) return true;
        return false;
    }

    private static List<Canvas> RootCanvases(Scene s)
    {
        List<Canvas> list = new List<Canvas>();
        foreach (GameObject root in s.GetRootGameObjects())
            foreach (Canvas c in root.GetComponentsInChildren<Canvas>(true))
            {
                Transform p = c.transform.parent;
                if (p != null && p.GetComponentInParent<Canvas>(true) != null) continue; // nested canvas: themed with its root
                list.Add(c);
            }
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
        _log.AppendLine("Backed up the four scenes to " + BackupDir);
    }

    // ------------------------------------------------------------------ assets

    public static VRThemeAssets EnsureAssets()
    {
        if (_log == null) _log = new StringBuilder();
        Directory.CreateDirectory(ResourcesDir);
        AssetDatabase.Refresh();

        VRThemeAssets a = AssetDatabase.LoadAssetAtPath<VRThemeAssets>(AssetsPath);
        if (a == null)
        {
            a = ScriptableObject.CreateInstance<VRThemeAssets>();
            AssetDatabase.CreateAsset(a, AssetsPath);
        }
        if (a.rounded == null) a.rounded = MakeRoundedSprite();
        if (a.regular == null) a.regular = MakeFont(RegularTtf, "Inter-Regular SDF (Dynamic)");
        if (a.strong == null) a.strong = MakeFont(StrongTtf, "Inter-SemiBold SDF (Dynamic)");
        EditorUtility.SetDirty(a);
        AssetDatabase.SaveAssets();
        _log.AppendLine("Theme assets: sprite " + (a.rounded != null) + ", regular " + Describe(a.regular) + ", strong " + Describe(a.strong));
        return a;
    }

    private static string Describe(TMP_FontAsset f)
    {
        if (f == null) return "MISSING";
        Texture2D t = f.atlasTexture;
        return f.name + " (" + f.characterTable.Count + " glyphs, atlas " + (t != null ? t.width + "x" + t.height : "none") + ")";
    }

    private static Sprite MakeRoundedSprite()
    {
        const int size = 128;
        const float radius = 48f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // distance from the pixel centre to the rounded rectangle edge, 1 px anti-aliasing
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                float alpha = Mathf.Clamp01(radius - d + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(SpritePath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceSynchronousImport);

        TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = 100f;
        ti.spriteBorder = new Vector4(radius, radius, radius, radius);
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Bilinear;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
        _log.AppendLine("Made " + SpritePath + " (128 px, 48 px corners, 9-sliced).");
        return sp;
    }

    private static TMP_FontAsset MakeFont(string ttfPath, string assetName)
    {
        string path = ThemeDir + "/" + assetName + ".asset";
        TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;
        Font src = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
        if (src == null) { _log.AppendLine("Missing font file " + ttfPath); return null; }

        // Dynamic SDF: crisp at every size, and any character the text needs is added on demand.
        TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(src, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        if (fa == null) { _log.AppendLine("Could not create a font asset from " + ttfPath); return null; }
        fa.name = assetName;
        AssetDatabase.CreateAsset(fa, path);
        if (fa.atlasTextures != null)
            for (int i = 0; i < fa.atlasTextures.Length; i++)
                if (fa.atlasTextures[i] != null)
                {
                    fa.atlasTextures[i].name = assetName + " Atlas" + (i > 0 ? " " + i : "");
                    AssetDatabase.AddObjectToAsset(fa.atlasTextures[i], fa);
                }
        if (fa.material != null)
        {
            fa.material.name = assetName + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
        }
        // Pre-fill the common characters so the atlas is ready before the first frame.
        StringBuilder chars = new StringBuilder();
        for (char ch = ' '; ch <= '~'; ch++) chars.Append(ch);
        chars.Append("·—–…’‘“”•×°→←↑↓✓");
        fa.TryAddCharacters(chars.ToString(), out string missing);
        if (!string.IsNullOrEmpty(missing)) _log.AppendLine(assetName + ": no glyph for \"" + missing + "\"");
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        _log.AppendLine("Made " + path);
        return fa;
    }

    // ------------------------------------------------------------------ previews

    /// <summary>One PNG per UI canvas, rendered straight on, each canvas shown on its own (others hidden).</summary>
    internal static void PreviewScene(Scene s, string prefix)
    {
        if (_log == null) _log = new StringBuilder();
        List<Canvas> canvases = RootCanvases(s);
        GameObject camGo = new GameObject("UIPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
        Camera cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.36f, 0.4f, 0.44f, 1f); // mid grey: shows the card edge and its transparency
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 0.6f;
        cam.cullingMask = 1 << PreviewLayer;   // the canvas alone: no walls, lamps or tutorial highlights in front
        const int W = 1200, H = 800;
        RenderTexture rtex = new RenderTexture(W, H, 24);
        cam.targetTexture = rtex;

        Dictionary<GameObject, bool> state = new Dictionary<GameObject, bool>();
        try
        {
            foreach (Canvas c in canvases)
            {
                if (Diegetic.Contains(c.name) || IsXrWidget(c)) continue;
                // show only this canvas, with every parent active
                foreach (Canvas o in canvases) Remember(state, o.gameObject, o == c);
                for (Transform p = c.transform; p != null; p = p.parent) Remember(state, p.gameObject, true);
                Dictionary<GameObject, int> layers = new Dictionary<GameObject, int>();
                foreach (Transform t in c.GetComponentsInChildren<Transform>(true)) { layers[t.gameObject] = t.gameObject.layer; t.gameObject.layer = PreviewLayer; }
                CanvasGroup g = c.GetComponent<CanvasGroup>();
                float galpha = g != null ? g.alpha : 1f;
                if (g != null) g.alpha = 1f;

                RectTransform rt = (RectTransform)c.transform;
                Vector3 size = Vector3.Scale(new Vector3(rt.rect.width, rt.rect.height, 0f), c.transform.lossyScale);
                if (c.renderMode != RenderMode.WorldSpace || size.x <= 0.0001f || size.x > 20f)
                {
                    if (g != null) g.alpha = galpha;
                    foreach (KeyValuePair<GameObject, int> kv in layers) kv.Key.layer = kv.Value;
                    continue;
                }
                cam.transform.position = c.transform.position - c.transform.forward * 0.3f;
                cam.transform.rotation = Quaternion.LookRotation(c.transform.forward, c.transform.up);
                cam.orthographicSize = Mathf.Max(size.y * 0.5f, size.x * 0.5f * H / W) * 1.08f;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rtex;
                Texture2D tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                File.WriteAllBytes(PreviewDir + "/" + prefix + "_" + c.name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                if (g != null) g.alpha = galpha;
                foreach (KeyValuePair<GameObject, int> kv in layers) kv.Key.layer = kv.Value;
            }
        }
        catch (System.Exception e) { _log.AppendLine("Preview failed: " + e.Message); }
        finally
        {
            foreach (KeyValuePair<GameObject, bool> kv in state) if (kv.Key != null) kv.Key.SetActive(kv.Value);
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rtex);
            Object.DestroyImmediate(camGo);
            // the preview only toggled objects and restored them: nothing to save
        }
        _log.AppendLine("Previews: " + PreviewDir + "/" + prefix + "_*.png");
    }

    private static void Remember(Dictionary<GameObject, bool> state, GameObject go, bool active)
    {
        if (!state.ContainsKey(go)) state[go] = go.activeSelf;
        go.SetActive(active);
    }
}
