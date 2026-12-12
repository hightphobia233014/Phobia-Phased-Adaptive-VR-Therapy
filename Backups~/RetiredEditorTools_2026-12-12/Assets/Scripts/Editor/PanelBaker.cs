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
            StartMenuStyler.Run();   // start menu: Continue + New session buttons
            _log.AppendLine("\n--- start menu restyled (Continue button): see Logs/StartMenuStyle.log");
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
        n += FixCrawlDuct(s);
        n += FixLevel02Passages(s);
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

    /// <summary>
    /// Level02 Section 1 crawl duct. (1) The crawl zone started only 0.2 m before the 0.9 m high hatch, so a
    /// standing player hit the hatch's top bar before their view (and body) lowered: stuck at the entrance.
    /// The zone now starts 1.2 m before the hatch. (2) Duct_Baffle was a full-height plate across half of
    /// the 0.9 m duct, leaving a gap narrower than the player's body. It now hangs from the duct ceiling
    /// (top 0.2 m), so you crawl under it.
    /// </summary>
    private static int FixCrawlDuct(Scene s)
    {
        int n = 0;
        foreach (FearExposure.Confined.CrouchZone z in Find<FearExposure.Confined.CrouchZone>(s))
        {
            if (z.name != "Crouch_CrawlDuct") continue;
            SerializedObject so = new SerializedObject(z);
            SerializedProperty c = so.FindProperty("center"), sz = so.FindProperty("size");
            Transform t = z.transform;
            Vector3 wc = t.TransformPoint(c.vector3Value);
            Vector3 half = Vector3.Scale(sz.vector3Value, t.lossyScale) * 0.5f;
            float nearZ = wc.z + half.z;   // corridor side (the duct runs toward -Z)
            float farZ = wc.z - half.z;
            Transform frame = FindIn(s, "CrawlFrame_Top");
            float wantNear = frame != null ? frame.GetComponent<Renderer>().bounds.max.z + 1.2f : nearZ;
            if (wantNear - nearZ < 0.05f) continue;
            Vector3 newCentreW = new Vector3(wc.x, wc.y, (wantNear + farZ) * 0.5f);
            c.vector3Value = t.InverseTransformPoint(newCentreW);
            Vector3 size = sz.vector3Value;
            size.z = (wantNear - farZ) / Mathf.Max(0.0001f, Mathf.Abs(t.lossyScale.z));
            sz.vector3Value = size;
            so.ApplyModifiedProperties();
            _log.AppendLine("  crawl zone now starts " + (wantNear - nearZ).ToString("F2") + " m earlier: " + PathOf(t));
            n++;
        }

        Transform baffle = FindIn(s, "Duct_Baffle");
        Transform shell = FindIn(s, "CrawlDuct_Shell");
        if (baffle != null && shell != null)
        {
            Renderer br = baffle.GetComponent<Renderer>();
            float ceiling = shell.GetComponent<Renderer>().bounds.max.y;
            float h = br.bounds.size.y;
            if (h > 0.13f)
            {
                Undo.RecordObject(baffle, "Hang duct baffle");
                Vector3 ls = baffle.localScale;
                ls.y *= 0.12f / h;
                baffle.localScale = ls;
                Bounds b = br.bounds;
                baffle.position += Vector3.up * (ceiling - 0.01f - b.max.y);
                EditorUtility.SetDirty(baffle);
                MeshCollider mc = baffle.GetComponent<MeshCollider>();
                if (mc != null) { mc.enabled = false; mc.enabled = true; }
                _log.AppendLine("  duct baffle now hangs from the ceiling: " + PathOf(baffle) + " bottom at " + br.bounds.min.y.ToString("F2") + " m");
                n++;
            }
        }
        return n;
    }

    private const string GeneratedMeshDir = "Assets/Env/ConfinedSpaces/Models/Generated";

    /// <summary>
    /// Level02 passages a player-sized body could not get through (found with a body-sized NavMesh test):
    /// - Bunker_Frame was a solid 2.6 x 2.6 m slab: with the bunker door open there was still a wall. Replaced by a
    ///   real frame mesh (asset) with the door-sized opening.
    /// - Bunker_Shell had a door-shaped plug (2 triangles) where Section 3 leads into Section 4. Replaced by a copy
    ///   of the shell mesh (asset) without the plug.
    /// - CrouchZones that started after the low obstacle (the view lowered too late, so the standing body hit it)
    ///   or did not follow the L-shaped crawl pipe (the view stood up inside the 1 m pipe).
    /// </summary>
    private static int FixLevel02Passages(Scene s)
    {
        int n = 0;
        Transform frame = FindIn(s, "Bunker_Frame");
        if (frame != null && frame.GetComponent<MeshFilter>() is MeshFilter ff && ff.sharedMesh != null
            && (ff.sharedMesh.name != "Bunker_Frame_Open" || frame.GetComponent<Renderer>().bounds.size.x < 2.95f))
        {
            // outer edge matches the 3 x 3 m end of the tunnel, so it closes the gap left by the removed tunnel cap
            Mesh m = BuildDoorFrame(frame, 6.0f, 9.0f, 0f, 3.0f, 6.55f, 8.45f, 2.3f, -91.1f, -91.39f);
            Unwrapping.GenerateSecondaryUVSet(m);   // lightmap UVs, like the imported meshes
            m = SaveMesh(m, "Bunker_Frame_Open");
            Undo.RecordObject(ff, "Open bunker frame"); ff.sharedMesh = m; EditorUtility.SetDirty(ff);
            MeshCollider mc = frame.GetComponent<MeshCollider>();
            if (mc != null) { Undo.RecordObject(mc, "Open bunker frame"); mc.sharedMesh = m; EditorUtility.SetDirty(mc); }
            _log.AppendLine("  bunker door frame now has its doorway open (was a solid slab): " + PathOf(frame));
            n++;
        }
        // door-shaped plugs left in the section shells: (shell, plane z, opening x range, max y)
        n += RestoreBunkerShell(s);
        n += RemovePlug(s, "Bunker_Shell", -148.4f, 9.0f, 11.0f, 2.5f, "between Section 3 and Section 4");
        n += RemovePlug(s, "Bunker_Shell", -91.4f, 6.1f, 8.9f, 2.7f, "behind the bunker door");
        n += StoreShelfClearDoor(s);
        // the store-room clue zone sat in the wall west of the room, where nobody can stand: it now covers the room
        n += SetZoneWorld(s, "Clue_Store", new Vector3(15.6f, 0f, -121.8f), new Vector3(21.5f, 3f, -117.5f));
        // the arrival end of the crawl duct is a second shell laid over the first one's last 1.2 m: its duplicate
        // floor, walls and ceiling made the body catch at the seam
        // the way from the bunk room to the store-room corridor runs between two bunks, 0.6 m apart: a slim-body
        // squeeze zone there (view stays up), and the painted handprints there stop having colliders
        n += AddBunkSqueeze(s);
        for (int h = 0; h < 3; h++) n += DisableCollider(s, "Bunk_Handprint" + h, "handprint decal no longer collides");
        n += HatchHelp(s);
        n += BoxDuct(s);
        n += HatchWallBoxes(s);
        n += HatchTallClearance(s);
        n += DisableCollider(s, "Duct_Baffle", "crawl duct baffle is a thin hanging flap: it no longer stops a crawling body");
        n += DisableCollider(s, "CrawlDuct_Arrival", "crawl duct: duplicate shell at the far end no longer collides (the duct itself still does)");
        n += RemovePlug(s, "TunnelNetwork_Shell", -91.4f, 5.9f, 9.1f, 3.1f, "at the end of the tunnel, behind the bunker door");
        // the crawl pipe's two flanges were solid discs, closing both ends of the pipe
        n += RingFlange(s, "Pipe_Flange");
        n += RingFlange(s, "Pipe_Flange_R1");
        // a 0.44 m beam is above the body's step height: the player steps over it for real, so the body must not stop on it
        n += DisableCollider(s, "Obst_Beam_StepOver", "step-over beam: you step over it, the body no longer stops on it");
        n += DisableCollider(s, "Obst_BentPipe", "bent pipe after the duck beam: it closed the tunnel (body pushed into the wall rubble), now looks only");
        n += DisableCollider(s, "Obst_FallenPanel", "fallen panel after the bent pipe: left a 44 cm gap, now looks only");
        n += MoveBattery2(s);

        n += SetZoneWorld(s, "Crawl_Pipe0", new Vector3(1.3f, -0.2f, -153.2f), new Vector3(10f, 1.2f, -151.6f));
        n += SetZoneWorld(s, "Crawl_Pipe2", new Vector3(1.3f, -0.2f, -153.2f), new Vector3(10f, 1.2f, -151.6f));
        n += SetZoneWorld(s, "Crawl_Pipe1", new Vector3(1f, -0.2f, -160.2f), new Vector3(3f, 1.2f, -151.6f));
        n += SetZoneWorld(s, "Crawl_Pipe3", new Vector3(1f, -0.2f, -160.2f), new Vector3(3f, 1.2f, -151.6f));
        n += SetZoneWorld(s, "Crawl_Crawlspace", new Vector3(4f, 3.3f, -165f), new Vector3(13.7f, 4.6f, -163.3f));
        {
            // the corridor end narrows under pipe brackets at 1.70 m: lower the view a little so a tall player's body fits
            Transform te = FindIn(s, "Tight_CorridorEnd");
            var tz = te != null ? te.GetComponent<FearExposure.Confined.CrouchZone>() : null;
            if (tz != null)
            {
                SerializedObject so = new SerializedObject(tz);
                SerializedProperty eye = so.FindProperty("maxEyeHeight");
                if (eye.floatValue > 1.5f) { eye.floatValue = 1.5f; so.ApplyModifiedProperties(); _log.AppendLine("  corridor end: view lowered to 1.5 m under the pipe brackets"); n++; }
            }
        }
        // duck beam (bottom 0.9 m) and the bent pipe after it (1.3 m at its high end): stay low through both
        n += SetZoneWorld(s, "Duck_Beam", new Vector3(9f, 0f, -190.4f), new Vector3(11f, 2f, -184.6f));
        n += SetZoneEye(s, "Duck_Beam", 0.65f);
        return n;
    }

    /// <summary>
    /// The crawl duct's mesh collider is four long, thin floor/wall/ceiling quads split on the diagonal: a crawling
    /// body caught on the seam half-way along. Four plain boxes collide the same and slide cleanly.
    /// </summary>
    private static int BoxDuct(Scene s)
    {
        Transform shell = FindIn(s, "CrawlDuct_Shell");
        MeshCollider mc = shell != null ? shell.GetComponent<MeshCollider>() : null;
        if (mc == null || !mc.enabled || FindIn(s, "CrawlDuct_Collision") != null) return 0;
        Bounds b = shell.GetComponent<Renderer>().bounds;
        var go = new GameObject("CrawlDuct_Collision");
        Undo.RegisterCreatedObjectUndo(go, "Duct boxes");
        go.transform.SetParent(shell.parent, false);
        go.transform.SetPositionAndRotation(b.center, Quaternion.identity);
        Vector3 ps = shell.parent != null ? shell.parent.lossyScale : Vector3.one;
        go.transform.localScale = new Vector3(1f / ps.x, 1f / ps.y, 1f / ps.z);
        go.isStatic = true;
        const float t = 0.1f;
        void Box(Vector3 c, Vector3 size) { var bc = go.AddComponent<BoxCollider>(); bc.center = c; bc.size = size; }
        Box(new Vector3(0f, -b.extents.y - t * 0.5f, 0f), new Vector3(b.size.x + 2f * t, t, b.size.z));   // floor
        Box(new Vector3(0f, b.extents.y + t * 0.5f, 0f), new Vector3(b.size.x + 2f * t, t, b.size.z));    // ceiling
        Box(new Vector3(-b.extents.x - t * 0.5f, 0f, 0f), new Vector3(t, b.size.y, b.size.z));            // walls
        Box(new Vector3(b.extents.x + t * 0.5f, 0f, 0f), new Vector3(t, b.size.y, b.size.z));
        Undo.RecordObject(mc, "Duct boxes"); mc.enabled = false; EditorUtility.SetDirty(mc);
        _log.AppendLine("  crawl duct now collides with four plain boxes (the mesh collider caught the body on a seam): " + PathOf(shell));
        return 1;
    }

    /// <summary>
    /// The hatch and the crawl duct block a standing body only visually: their colliders now start at 1.95 m and
    /// leave the full corridor width, so the player can never wedge there even if the view has not dropped yet.
    /// The view still drops to crawl height inside the duct (CrouchZone), so it looks the same.
    /// </summary>
    private static int HatchTallClearance(Scene s)
    {
        if (FindIn(s, "Hatch_TallClearance") != null) return 0;
        Transform wall = FindIn(s, "Hatch_Wall_Collision"), duct = FindIn(s, "CrawlDuct_Collision"), exitShell = FindIn(s, "TunnelNetwork_Shell");
        if (wall == null || duct == null || exitShell == null) return 0;   // not Level02
        const float top = 1.95f;
        var go = new GameObject("Hatch_TallClearance");
        Undo.RegisterCreatedObjectUndo(go, "Hatch clearance");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, s);
        go.isStatic = true;
        void Box(Vector3 min, Vector3 max) { var bc = go.AddComponent<BoxCollider>(); bc.center = (min + max) * 0.5f; bc.size = max - min; }
        // corridor end wall (z -45) around the hatch, opening as wide as the corridor
        Box(new Vector3(-1.3f, 0f, -45.15f), new Vector3(-0.5f, 3f, -45f));
        Box(new Vector3(0.5f, 0f, -45.15f), new Vector3(1.3f, 3f, -45f));
        Box(new Vector3(-0.5f, top, -45.15f), new Vector3(0.5f, 3f, -45f));
        // duct: walls flush with the corridor walls, ceiling high
        Box(new Vector3(-0.6f, -0.1f, -47.4f), new Vector3(-0.5f, top, -45f));
        Box(new Vector3(0.5f, -0.1f, -47.4f), new Vector3(0.6f, top, -45f));
        Box(new Vector3(-0.6f, top, -47.4f), new Vector3(0.6f, top + 0.1f, -45f));
        Box(new Vector3(-0.6f, -0.1f, -47.4f), new Vector3(0.6f, 0f, -45f));
        // tunnel side of the duct exit (z -47.4)
        Box(new Vector3(-0.5f, top, -47.55f), new Vector3(0.5f, 3f, -47.4f));
        Undo.RecordObject(wall.gameObject, "Hatch clearance"); wall.gameObject.SetActive(false);
        Undo.RecordObject(duct.gameObject, "Hatch clearance"); duct.gameObject.SetActive(false);
        foreach (string n in new[] { "CrawlFrame_L", "CrawlFrame_R", "CrawlFrame_Top", "CrawlFrame_Sill" }) DisableCollider(s, n, "hatch frame: collision handled by the clearance boxes");

        MeshCollider mc = exitShell.GetComponent<MeshCollider>();
        if (mc != null && mc.sharedMesh != null)
        {
            Mesh src = mc.sharedMesh; Vector3[] v = src.vertices;
            var keepPer = new List<List<int>>(); int removed = 0;
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                int[] tr = src.GetTriangles(sm); var keep = new List<int>(tr.Length);
                for (int i = 0; i < tr.Length; i += 3)
                {
                    Vector3 a = exitShell.TransformPoint(v[tr[i]]), b = exitShell.TransformPoint(v[tr[i + 1]]), c = exitShell.TransformPoint(v[tr[i + 2]]);
                    bool lintel = Mathf.Abs(a.z + 47.4f) < 0.03f && Mathf.Abs(b.z + 47.4f) < 0.03f && Mathf.Abs(c.z + 47.4f) < 0.03f
                                  && Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > -0.52f && Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < 0.52f
                                  && Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > 0.85f;
                    if (lintel) { removed++; continue; }
                    keep.Add(tr[i]); keep.Add(tr[i + 1]); keep.Add(tr[i + 2]);
                }
                keepPer.Add(keep);
            }
            if (removed > 0 && removed <= 4)
            {
                Mesh m = Object.Instantiate(src); m.name = "TunnelNetwork_Shell_Collider";
                for (int sm = 0; sm < keepPer.Count; sm++) m.SetTriangles(keepPer[sm], sm);
                m.RecalculateBounds();
                m = SaveMesh(m, "TunnelNetwork_Shell_Collider");
                Undo.RecordObject(mc, "Hatch clearance"); mc.sharedMesh = m; EditorUtility.SetDirty(mc);
            }
            else _log.AppendLine("  WARNING hatch clearance: " + removed + " lintel triangles at the duct exit, collider not changed");
        }
        _log.AppendLine("  hatch + crawl duct: collision now 1.0 m wide and 1.95 m high (view still drops inside), frame colliders off");
        return 1;
    }

    /// <summary>
    /// The corridor end wall around the crawl hatch (z -45) caught the player body on its mesh edges, so the body
    /// stopped at the hatch. The shell keeps its look; its collider uses a copy without that end wall, and three
    /// plain boxes stand in for the wall around the 0.9 x 0.86 m opening.
    /// </summary>
    private static int HatchWallBoxes(Scene s)
    {
        Transform shell = FindIn(s, "Corridor_Shell");
        MeshCollider mc = shell != null ? shell.GetComponent<MeshCollider>() : null;
        if (mc == null || mc.sharedMesh == null || FindIn(s, "Hatch_Wall_Collision") != null) return 0;
        Mesh src = mc.sharedMesh;
        Vector3[] v = src.vertices;
        var keepPer = new List<List<int>>();
        int removed = 0;
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            int[] tr = src.GetTriangles(sm);
            var keep = new List<int>(tr.Length);
            for (int i = 0; i < tr.Length; i += 3)
            {
                Vector3 a = shell.TransformPoint(v[tr[i]]), b = shell.TransformPoint(v[tr[i + 1]]), c = shell.TransformPoint(v[tr[i + 2]]);
                if (Mathf.Abs(a.z + 45f) < 0.05f && Mathf.Abs(b.z + 45f) < 0.05f && Mathf.Abs(c.z + 45f) < 0.05f) { removed++; continue; }
                keep.Add(tr[i]); keep.Add(tr[i + 1]); keep.Add(tr[i + 2]);
            }
            keepPer.Add(keep);
        }
        if (removed == 0) return 0;
        Mesh m = Object.Instantiate(src);
        m.name = "Corridor_Shell_Collider";
        for (int sm = 0; sm < keepPer.Count; sm++) m.SetTriangles(keepPer[sm], sm);
        m.RecalculateBounds();
        m = SaveMesh(m, "Corridor_Shell_Collider");
        Undo.RecordObject(mc, "Hatch wall"); mc.sharedMesh = m; EditorUtility.SetDirty(mc);

        var go = new GameObject("Hatch_Wall_Collision");
        Undo.RegisterCreatedObjectUndo(go, "Hatch wall");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, s);
        go.isStatic = true;
        void Box(Vector3 min, Vector3 max) { var bc = go.AddComponent<BoxCollider>(); bc.center = (min + max) * 0.5f; bc.size = max - min; }
        Box(new Vector3(-1.3f, 0f, -45.15f), new Vector3(-0.46f, 3f, -45f));   // left of the hatch
        Box(new Vector3(0.46f, 0f, -45.15f), new Vector3(1.3f, 3f, -45f));     // right of the hatch
        Box(new Vector3(-0.46f, 0.87f, -45.15f), new Vector3(0.46f, 3f, -45f)); // above the hatch
        _log.AppendLine("  hatch end wall: collider without " + removed + " wall triangles, three plain boxes around the opening instead");
        return 1;
    }

    /// <summary>
    /// An earlier bake removed a real wall piece (east of the store-room door) from the bunker shell. If that piece is
    /// missing, go back to the imported shell mesh; the door plugs are then removed again from a clean copy.
    /// </summary>
    private static int RestoreBunkerShell(Scene s)
    {
        Transform shell = FindIn(s, "Bunker_Shell");
        MeshFilter mf = shell != null ? shell.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != "Bunker_Shell_Open") return 0;
        Vector3[] v = mf.sharedMesh.vertices; int[] tr = mf.sharedMesh.triangles;
        for (int i = 0; i < tr.Length; i += 3)
        {
            Vector3 a = shell.TransformPoint(v[tr[i]]), b = shell.TransformPoint(v[tr[i + 1]]), c = shell.TransformPoint(v[tr[i + 2]]);
            if (Mathf.Abs(a.z + 117.4f) < 0.03f && Mathf.Abs(b.z + 117.4f) < 0.03f && Mathf.Abs(c.z + 117.4f) < 0.03f
                && Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > 19.4f && Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < 21.6f) return 0;   // wall is there
        }
        Mesh original = null;
        foreach (string guid in AssetDatabase.FindAssets("Bunker_Shell"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(GeneratedMeshDir)) continue;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is Mesh m && m.name == "Bunker_Shell") { original = m; break; }
            if (original != null) break;
        }
        if (original == null) { _log.AppendLine("  WARNING Bunker_Shell: imported mesh not found, wall east of the store door still missing"); return 0; }
        Undo.RecordObject(mf, "Restore shell"); mf.sharedMesh = original; EditorUtility.SetDirty(mf);
        MeshCollider mc = shell.GetComponent<MeshCollider>();
        if (mc != null) { Undo.RecordObject(mc, "Restore shell"); mc.sharedMesh = original; EditorUtility.SetDirty(mc); }
        _log.AppendLine("  Bunker_Shell back to the imported mesh (restores the wall east of the store-room door)");
        return 1;
    }

    /// <summary>
    /// The store room's north shelving (St_*0) ran the full width of the room, straight across the doorway from the
    /// corridor (door x 18.3..19.5). The shelf now ends at x 18.2; the crates from the cut-off bay go onto the floor
    /// beside the door and onto the remaining bay.
    /// </summary>
    private static int StoreShelfClearDoor(Scene s)
    {
        Transform board = FindIn(s, "St_Shelf0_0.7");
        if (board == null || board.GetComponent<Renderer>().bounds.max.x < 18.25f) return 0;
        const float newMaxX = 18.2f;
        foreach (string h in new[] { "0.05", "0.7", "1.35", "2.0" })
        {
            Transform b = FindIn(s, "St_Shelf0_" + h);
            if (b == null) continue;
            Renderer r = b.GetComponent<Renderer>();
            Bounds bb = r.bounds;
            Vector3 lx = b.InverseTransformDirection(Vector3.right);
            int ax = Mathf.Abs(lx.x) >= Mathf.Abs(lx.y) && Mathf.Abs(lx.x) >= Mathf.Abs(lx.z) ? 0 : (Mathf.Abs(lx.y) >= Mathf.Abs(lx.z) ? 1 : 2);
            Undo.RecordObject(b, "Shorten shelf");
            Vector3 ls = b.localScale; ls[ax] *= (newMaxX - bb.min.x) / bb.size.x; b.localScale = ls;
            Bounds nb = r.bounds;
            b.position += Vector3.right * (bb.min.x - nb.min.x);
            EditorUtility.SetDirty(b);
            ResyncCollider(b);
        }
        void Move(string name, Vector3 delta)
        {
            Transform t = FindIn(s, name); if (t == null) return;
            Undo.RecordObject(t, "Store shelf"); t.position += delta; EditorUtility.SetDirty(t); ResyncCollider(t);
        }
        void SetActive(string name, bool on)
        {
            Transform t = FindIn(s, name); if (t == null) return;
            Undo.RecordObject(t.gameObject, "Store shelf"); t.gameObject.SetActive(on); EditorUtility.SetDirty(t.gameObject);
        }
        Move("St_Post0_-11", new Vector3(newMaxX - 0.02f - 18.5f, 0f, 0f));      // end post moves to the new shelf end
        SetActive("St_Post0_-13.7", false);                                     // far post of the removed bay
        Move("St_Crate0_1", new Vector3(-0.25f, 0f, 0f));                       // was overhanging the new end
        Move("St_Crate0_8", new Vector3(-0.85f, 0f, 0f));                       // stays on the 0.7 m board
        Move("St_Crate0_5", new Vector3(-2.15f, 0f, 0f));                       // stays on the top board
        Move("St_Crate0_6", new Vector3(0f, -0.06f, 0f));                       // floor crates: the bottom board is gone under them
        Move("St_Crate0_7", new Vector3(0f, -0.06f, 0f));
        Move("St_Crate0_3", new Vector3(0.54f, -1.41f, 0f));                    // onto the floor by the east wall
        Move("St_Crate0_2", new Vector3(0.36f, 0.31f - 1.40f, 0f));             // stacked on crate 6
        _log.AppendLine("  store room: north shelf no longer blocks the doorway (now ends at x " + newMaxX + "), its crates moved beside the door");
        return 1;
    }

    private static void ResyncCollider(Transform t)
    {
        foreach (Collider c in t.GetComponentsInChildren<Collider>(true)) { c.enabled = !c.enabled; c.enabled = !c.enabled; }
    }

    private const string S1Objective =
        "Walk along the amber strip on the floor to the end of the corridor. At the end there is a small hatch at floor level: " +
        "walk straight into it. Your view drops to crawl height by itself, keep pushing forward through the short duct.";
    private const string HatchToast = "Crawl hatch ahead: walk straight into it. Your view drops to crawl height by itself.";

    /// <summary>
    /// Section 1's hatch: the crawl zone starts 2 m before the hatch (was 1.2 m) and the view drops twice as fast, so the
    /// body is already low when it reaches the 0.9 m opening; the section text and a prompt at the corridor end say plainly
    /// what to do.
    /// </summary>
    private static int HatchHelp(Scene s)
    {
        int n = SetZoneWorld(s, "Crouch_CrawlDuct", new Vector3(-0.55f, 0f, -47.8f), new Vector3(0.55f, 1.3f, -42.6f));
        foreach (FearExposure.Confined.CrouchController cc in Find<FearExposure.Confined.CrouchController>(s))
        {
            SerializedObject so = new SerializedObject(cc);
            SerializedProperty sp = so.FindProperty("lowerSpeed");
            if (sp != null && sp.floatValue < 3f) { sp.floatValue = 3f; so.ApplyModifiedProperties(); _log.AppendLine("  crouch: view now drops at 3 m/s (was 1.6)"); n++; }
        }
        foreach (FearExposure.Confined.ConfinedSection sec in Find<FearExposure.Confined.ConfinedSection>(s))
        {
            SerializedObject so = new SerializedObject(sec);
            if (so.FindProperty("id").enumValueIndex != 0) continue;
            SerializedProperty obj = so.FindProperty("startObjective");
            if (obj.stringValue != S1Objective) { obj.stringValue = S1Objective; so.ApplyModifiedProperties(); _log.AppendLine("  Section 1 instructions rewritten (hatch spelled out)"); n++; }
        }
        Transform knock = FindIn(s, "Scare_KnockInDuct");
        var se = knock != null ? knock.GetComponent<FearExposure.Confined.ScareEvent>() : null;
        if (se != null)
        {
            SerializedObject so = new SerializedObject(se);
            SerializedProperty t = so.FindProperty("toast");
            if (t.stringValue != HatchToast) { t.stringValue = HatchToast; so.ApplyModifiedProperties(); _log.AppendLine("  prompt at the corridor end: how to take the hatch"); n++; }
        }
        return n;
    }

    private static int AddBunkSqueeze(Scene s)
    {
        if (FindIn(s, "Squeeze_Bunks") != null) return 0;
        Transform clue = FindIn(s, "Clue_Bunk");
        if (clue == null) return 0;
        var go = new GameObject("Squeeze_Bunks");
        Undo.RegisterCreatedObjectUndo(go, "Bunk squeeze zone");
        go.transform.SetParent(clue.parent, false);
        Vector3 min = new Vector3(9.2f, 0f, -106.6f), max = new Vector3(11.4f, 2.4f, -105.0f);
        go.transform.position = (min + max) * 0.5f;
        go.AddComponent<FearExposure.Confined.CrouchZone>().EditorConfigure(FearExposure.Confined.TightSpaceKind.Squeeze, Vector3.zero, max - min, 1.9f, 0f, 0.7f, 0.4f);
        EditorUtility.SetDirty(go);
        _log.AppendLine("  added Squeeze_Bunks: slim body between the two bunks on the way to the store-room corridor");
        return 1;
    }

    private static int SetZoneEye(Scene s, string name, float eyeHeight)
    {
        Transform t = FindIn(s, name);
        var z = t != null ? t.GetComponent<FearExposure.Confined.CrouchZone>() : null;
        if (z == null) return 0;
        SerializedObject so = new SerializedObject(z);
        SerializedProperty eye = so.FindProperty("maxEyeHeight");
        if (Mathf.Abs(eye.floatValue - eyeHeight) < 0.005f) return 0;
        eye.floatValue = eyeHeight; so.ApplyModifiedProperties();
        _log.AppendLine("  tight zone " + name + ": view now " + eyeHeight.ToString("F2") + " m");
        return 1;
    }

    private static int DisableCollider(Scene s, string name, string why)
    {
        Transform t = FindIn(s, name);
        Collider c = t != null ? t.GetComponent<Collider>() : null;
        if (c == null || !c.enabled) return 0;
        Undo.RecordObject(c, "Disable collider"); c.enabled = false; EditorUtility.SetDirty(c);
        _log.AppendLine("  " + why + ": " + PathOf(t));
        return 1;
    }

    /// <summary>Battery 2 lay on the floor inside the rubble pile, out of reach: it now sits on top of the nearest rock.</summary>
    private static int MoveBattery2(Scene s)
    {
        Transform bat = FindIn(s, "Battery_02");
        if (bat == null) return 0;
        Renderer[] rs = bat.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return 0;
        Bounds bb = rs[0].bounds; foreach (Renderer r in rs) bb.Encapsulate(r.bounds);
        Vector2 target = new Vector2(13.07f, -58.11f);   // top of Collapse47, 0.5 m from where the player can stand
        if (Vector2.Distance(new Vector2(bb.center.x, bb.center.z), target) < 0.25f) return 0;
        Physics.SyncTransforms();
        float top = float.NegativeInfinity;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(target.x, 2.8f, target.y), Vector3.down, 3.5f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.transform.IsChildOf(bat) && h.point.y > top && h.point.y < 2.0f) top = h.point.y;
        if (float.IsNegativeInfinity(top)) { _log.AppendLine("  WARNING battery 2: no rubble top found"); return 0; }
        Vector3 delta = new Vector3(target.x - bb.center.x, top + 0.01f - bb.min.y, target.y - bb.center.z);
        Undo.RecordObject(bat, "Move battery 2"); bat.position += delta; EditorUtility.SetDirty(bat);
        Transform l = FindIn(s, "L_Battery_02");
        if (l != null) { Undo.RecordObject(l, "Move battery 2"); l.position += delta; EditorUtility.SetDirty(l); }
        _log.AppendLine("  battery 2 moved out of the rubble onto a rock top at " + bat.position.ToString("F2"));
        return 1;
    }

    /// <summary>Replaces a solid flange disc with a ring the same size, open to the pipe's inside.</summary>
    private static int RingFlange(Scene s, string name)
    {
        Transform t = FindIn(s, name);
        MeshFilter mf = t != null ? t.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name == name + "_Ring") return 0;
        Bounds b = t.GetComponent<Renderer>().bounds;
        Vector3 axis = (b.size.x <= b.size.y && b.size.x <= b.size.z) ? Vector3.right : (b.size.z <= b.size.y ? Vector3.forward : Vector3.up);
        float half = Vector3.Dot(b.size, axis) * 0.5f;
        Vector3 rest = b.size - Vector3.Scale(b.size, axis);
        float outer = Mathf.Max(rest.x, rest.y, rest.z) * 0.5f;
        Vector3 u = axis == Vector3.up ? Vector3.forward : Vector3.up;
        Vector3 w = Vector3.Cross(axis, u).normalized;
        Vector3 c = b.center;

        // inner radius: the pipe's own inside, measured from 0.3 m into the pipe (either side of the flange)
        float inner = 0f;
        Physics.SyncTransforms();
        foreach (float side in new[] { 1f, -1f })
        {
            Vector3 o = c + axis * side * (half + 0.3f);
            bool prev = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            bool hit = Physics.Raycast(o, -u, out RaycastHit h, outer, ~0, QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces = prev;
            if (hit && h.collider.name == "CrawlPipe" && h.distance > 0.3f) inner = Mathf.Max(inner, h.distance);
        }
        if (inner <= 0f) inner = outer - 0.12f;
        inner = Mathf.Min(inner, outer - 0.04f);

        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n0, Vector3 n1, Vector3 n2, Vector3 n3, float v0, float v1)
        {
            int i = verts.Count;
            foreach (Vector3 p in new[] { p0, p1, p2, p3 }) verts.Add(t.InverseTransformPoint(p));
            foreach (Vector3 n in new[] { n0, n1, n2, n3 }) norms.Add(t.InverseTransformDirection(n).normalized);
            uvs.Add(new Vector2(v0, 0f)); uvs.Add(new Vector2(v1, 0f)); uvs.Add(new Vector2(v1, 1f)); uvs.Add(new Vector2(v0, 1f));
            Vector3 avg = n0 + n1 + n2 + n3;
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), avg) >= 0f) { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
            else { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
        }
        const int seg = 40;
        for (int k = 0; k < seg; k++)
        {
            float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
            Vector3 r0 = u * Mathf.Cos(a0) + w * Mathf.Sin(a0), r1 = u * Mathf.Cos(a1) + w * Mathf.Sin(a1);
            Vector3 f = axis * half, bk = -axis * half;
            float t0 = (float)k / seg, t1 = (float)(k + 1) / seg;
            Quad(c + f + r0 * inner, c + f + r1 * inner, c + f + r1 * outer, c + f + r0 * outer, axis, axis, axis, axis, t0, t1);        // front face
            Quad(c + bk + r0 * inner, c + bk + r1 * inner, c + bk + r1 * outer, c + bk + r0 * outer, -axis, -axis, -axis, -axis, t0, t1); // back face
            Quad(c + bk + r0 * outer, c + bk + r1 * outer, c + f + r1 * outer, c + f + r0 * outer, r0, r1, r1, r0, t0, t1);              // outer rim
            Quad(c + bk + r0 * inner, c + bk + r1 * inner, c + f + r1 * inner, c + f + r0 * inner, -r0, -r1, -r1, -r0, t0, t1);          // inside
        }
        var mesh = new Mesh { name = name + "_Ring" };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        Unwrapping.GenerateSecondaryUVSet(mesh);
        mesh = SaveMesh(mesh, name + "_Ring");
        Undo.RecordObject(mf, "Open pipe flange"); mf.sharedMesh = mesh; EditorUtility.SetDirty(mf);
        MeshRenderer mr = t.GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterials.Length > 1) { Undo.RecordObject(mr, "Open pipe flange"); mr.sharedMaterials = new[] { mr.sharedMaterials[0] }; EditorUtility.SetDirty(mr); }
        MeshCollider mc = t.GetComponent<MeshCollider>();
        if (mc != null) { Undo.RecordObject(mc, "Open pipe flange"); mc.sharedMesh = mesh; EditorUtility.SetDirty(mc); }
        _log.AppendLine("  " + name + " is now a ring (was a solid disc closing the crawl pipe), opening " + (inner * 2f).ToString("F2") + " m: " + PathOf(t));
        return 1;
    }

    private static int RemovePlug(Scene s, string shellName, float planeZ, float xMin, float xMax, float yMax, string where)
    {
        Transform shell = FindIn(s, shellName);
        MeshFilter sf = shell != null ? shell.GetComponent<MeshFilter>() : null;
        if (sf == null || sf.sharedMesh == null) return 0;
        Mesh src = sf.sharedMesh;
        Vector3[] v = src.vertices;
        var keepPer = new List<List<int>>();
        int removed = 0;
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            int[] tr = src.GetTriangles(sm);
            var keep = new List<int>(tr.Length);
            for (int i = 0; i < tr.Length; i += 3)
            {
                Vector3 a = shell.TransformPoint(v[tr[i]]), b = shell.TransformPoint(v[tr[i + 1]]), c = shell.TransformPoint(v[tr[i + 2]]);
                bool plug = Mathf.Abs(a.z - planeZ) < 0.03f && Mathf.Abs(b.z - planeZ) < 0.03f && Mathf.Abs(c.z - planeZ) < 0.03f
                            && Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > xMin && Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < xMax
                            && Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < yMax;
                if (plug) { removed++; continue; }
                keep.Add(tr[i]); keep.Add(tr[i + 1]); keep.Add(tr[i + 2]);
            }
            keepPer.Add(keep);
        }
        if (removed == 0) return 0;
        if (removed > 6) { _log.AppendLine("  WARNING " + shellName + ": " + removed + " triangles in the doorway " + where + ", not touched"); return 0; }
        string assetName = shellName + "_Open";
        Mesh m = Object.Instantiate(src);
        m.name = assetName;
        for (int sm = 0; sm < keepPer.Count; sm++) m.SetTriangles(keepPer[sm], sm);
        m.RecalculateBounds();
        m = SaveMesh(m, assetName);
        Undo.RecordObject(sf, "Open doorway"); sf.sharedMesh = m; EditorUtility.SetDirty(sf);
        MeshCollider mc = shell.GetComponent<MeshCollider>();
        if (mc != null) { Undo.RecordObject(mc, "Open doorway"); mc.sharedMesh = m; EditorUtility.SetDirty(mc); }
        _log.AppendLine("  removed a wall plug " + where + " (" + removed + " triangles of " + shellName + ")");
        return 1;
    }

    private static int SetZoneWorld(Scene s, string name, Vector3 min, Vector3 max)
    {
        Transform t = FindIn(s, name);
        MonoBehaviour z = null;
        if (t != null) { z = t.GetComponent<FearExposure.Confined.CrouchZone>(); if (z == null) z = t.GetComponent<FearExposure.Level1.ZoneVolume>(); }
        if (z == null) return 0;
        SerializedObject so = new SerializedObject(z);
        SerializedProperty c = so.FindProperty("center"), sz = so.FindProperty("size");
        Vector3 wantC = t.InverseTransformPoint((min + max) * 0.5f);
        Vector3 ls = t.lossyScale;
        Vector3 wantS = new Vector3((max.x - min.x) / Mathf.Abs(ls.x), (max.y - min.y) / Mathf.Abs(ls.y), (max.z - min.z) / Mathf.Abs(ls.z));
        if ((c.vector3Value - wantC).sqrMagnitude < 1e-4f && (sz.vector3Value - wantS).sqrMagnitude < 1e-4f) return 0;
        c.vector3Value = wantC; sz.vector3Value = wantS;
        so.ApplyModifiedProperties();
        _log.AppendLine("  tight zone " + name + " now covers x " + min.x + ".." + max.x + ", z " + min.z + ".." + max.z);
        return 1;
    }

    private static Mesh SaveMesh(Mesh m, string name)
    {
        if (!AssetDatabase.IsValidFolder(GeneratedMeshDir)) AssetDatabase.CreateFolder("Assets/Env/ConfinedSpaces/Models", "Generated");
        string path = GeneratedMeshDir + "/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) { EditorUtility.CopySerialized(m, existing); existing.name = name; EditorUtility.SetDirty(existing); AssetDatabase.SaveAssets(); return existing; }
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        return m;
    }

    /// <summary>A door frame (posts + lintel, front, back and inner faces) in the transform's local space.</summary>
    private static Mesh BuildDoorFrame(Transform t, float ox0, float ox1, float oy0, float oy1, float ix0, float ix1, float iy1, float zFront, float zBack)
    {
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            Vector3 la = t.InverseTransformPoint(a), lb = t.InverseTransformPoint(b), lc = t.InverseTransformPoint(c), ld = t.InverseTransformPoint(d);
            Vector3 ln = t.InverseTransformDirection(normal).normalized;
            int i = verts.Count;
            verts.Add(la); verts.Add(lb); verts.Add(lc); verts.Add(ld);
            for (int k = 0; k < 4; k++) norms.Add(ln);
            Vector3 u = (b - a), w = (d - a);
            uvs.Add(Vector2.zero); uvs.Add(new Vector2(u.magnitude, 0f)); uvs.Add(new Vector2(u.magnitude, w.magnitude)); uvs.Add(new Vector2(0f, w.magnitude));
            if (Vector3.Dot(Vector3.Cross(lb - la, lc - la), ln) >= 0f) { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
            else { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
        }
        foreach (var (z, nz) in new[] { (zFront, Mathf.Sign(zFront - zBack)), (zBack, Mathf.Sign(zBack - zFront)) })
        {
            Vector3 n = new Vector3(0f, 0f, nz);
            Quad(new Vector3(ox0, oy0, z), new Vector3(ix0, oy0, z), new Vector3(ix0, oy1, z), new Vector3(ox0, oy1, z), n);   // left post
            Quad(new Vector3(ix1, oy0, z), new Vector3(ox1, oy0, z), new Vector3(ox1, oy1, z), new Vector3(ix1, oy1, z), n);   // right post
            Quad(new Vector3(ix0, iy1, z), new Vector3(ix1, iy1, z), new Vector3(ix1, oy1, z), new Vector3(ix0, oy1, z), n);   // lintel
        }
        Quad(new Vector3(ix0, oy0, zFront), new Vector3(ix0, oy0, zBack), new Vector3(ix0, iy1, zBack), new Vector3(ix0, iy1, zFront), Vector3.right);  // left jamb
        Quad(new Vector3(ix1, oy0, zBack), new Vector3(ix1, oy0, zFront), new Vector3(ix1, iy1, zFront), new Vector3(ix1, iy1, zBack), Vector3.left);   // right jamb
        Quad(new Vector3(ix0, iy1, zFront), new Vector3(ix1, iy1, zFront), new Vector3(ix1, iy1, zBack), new Vector3(ix0, iy1, zBack), Vector3.down);   // soffit
        Quad(new Vector3(ox0, oy1, zFront), new Vector3(ox1, oy1, zFront), new Vector3(ox1, oy1, zBack), new Vector3(ox0, oy1, zBack), Vector3.up);     // top
        var mesh = new Mesh { name = "Bunker_Frame_Open" };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    private static Transform FindIn(Scene s, string name)
    {
        foreach (GameObject root in s.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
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
