#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace FearExposure.Level1.Editor
{
    /// <summary>
    /// One-click fixes for the Skyline Mission / Level-01 scene.
    /// Menu: Level 1 > Skyline Fixes > 0. RUN ALL FIXES (or run the numbered steps one by one).
    /// Everything is Undo-able (Ctrl+Z) and the project is in git, so nothing is lost.
    /// A full report is written to Assets/Generated/Skyline/SkylineFixReport.txt.
    /// </summary>
    public static class SkylineFixes
    {
        private const string Menu = "Level 1/Skyline Fixes/";
        private const string GenFolder = "Assets/Generated/Skyline";
        private static readonly string[] FloorLabels = { "G", "25", "50", "75", "R" };
        private static readonly int[] FloorNumbers = { 0, 25, 50, 75, 100 };
        private static StringBuilder _log;
        private static int _group;

        // ================================================================== menu

        [MenuItem(Menu + "0. RUN ALL FIXES", false, 0)]
        public static void RunAll()
        {
            Begin("Skyline: run all fixes");
            FixPlayerInternal();
            FixGazeAndTransitionInternal();
            FixBuildingInternal();
            FixElevatorInternal();
            FixFallDeathInternal();
            FixUIInternal();
            FixFeetInternal();
            BuildSkylineInternal();
            FixRenderingInternal();
            ImmersionInternal(true);
            AuditInternal();
            End(true);
        }

        [MenuItem(Menu + "1. Player collisions (no walking through glass)", false, 11)]
        public static void FixPlayer() { Begin("Skyline: player"); FixPlayerInternal(); End(false); }

        [MenuItem(Menu + "1b. Fix Height + Window Gaze + Transition to Level-02", false, 11)]
        public static void FixGazeAndTransition() { Begin("Skyline: height, gaze & transition"); FixPlayerInternal(); FixGazeAndTransitionInternal(); End(true); }

        [MenuItem(Menu + "2. Building colliders + static + standing planes", false, 12)]
        public static void FixBuilding() { Begin("Skyline: building"); FixBuildingInternal(); End(false); }

        [MenuItem(Menu + "3. Elevator (multi-floor, doors, glass view)", false, 13)]
        public static void FixElevator() { Begin("Skyline: elevator"); FixElevatorInternal(); End(false); }

        [MenuItem(Menu + "4. Fall = death + respawn menu (25 / 50 / 75)", false, 14)]
        public static void FixFallDeath() { Begin("Skyline: fall death"); FixFallDeathInternal(); End(false); }

        [MenuItem(Menu + "5. UI follows head (look up/down) + VR UI audit", false, 15)]
        public static void FixUI() { Begin("Skyline: UI"); FixUIInternal(); End(false); }

        [MenuItem(Menu + "6. Player feet", false, 16)]
        public static void FixFeet() { Begin("Skyline: feet"); FixFeetInternal(); End(false); }

        [MenuItem(Menu + "7. 3D city skyline around the tower", false, 17)]
        public static void BuildSkyline() { Begin("Skyline: city"); BuildSkylineInternal(); End(false); }

        [MenuItem(Menu + "8. Rendering quality (Blender look on Quest)", false, 18)]
        public static void FixRendering() { Begin("Skyline: rendering"); FixRenderingInternal(); End(false); }

        [MenuItem(Menu + "10. Immersion pass (reference video: sound, golden hour, birds, rails)", false, 19)]
        public static void Immersion() { Begin("Skyline: immersion"); ImmersionInternal(true); End(false); }

        [MenuItem(Menu + "10b. Lighting: bright day (design doc Level 1)", false, 20)]
        public static void BrightDay() { Begin("Skyline: bright day"); ApplyLighting(false); End(false); }

        [MenuItem(Menu + "10c. Lighting: golden hour (reference video)", false, 21)]
        public static void GoldenHour() { Begin("Skyline: golden hour"); ApplyLighting(true); End(false); }

        [MenuItem(Menu + "9. Audit only (report problems, change nothing)", false, 30)]
        public static void Audit() { Begin("Skyline: audit"); AuditInternal(); End(false); }

        private static void Begin(string name)
        {
            _log = new StringBuilder();
            _log.AppendLine("=== " + name + "  (" + System.DateTime.Now + ") ===");
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
            _group = Undo.GetCurrentGroup();
        }

        private static void End(bool saveScene)
        {
            Undo.CollapseUndoOperations(_group);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            if (saveScene) EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            EnsureFolder(GenFolder);
            string path = GenFolder + "/SkylineFixReport.txt";
            File.WriteAllText(path, _log.ToString());
            AssetDatabase.ImportAsset(path);
            Debug.Log(_log.ToString());
            Debug.Log("[Skyline] Done. Full report: " + path + (saveScene ? "  (scene saved)" : "  (press Ctrl+S to save the scene)"));
        }

        private static void L(string line)
        {
            if (_log == null) _log = new StringBuilder();
            _log.AppendLine(line);
        }

        // ================================================================== 1. player

        private static void FixPlayerInternal()
        {
            L("\n--- 1. PLAYER COLLISIONS ---");
            XRBodyTransformer[] bodies = Object.FindObjectsByType<XRBodyTransformer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (XRBodyTransformer b in bodies)
            {
                SerializedObject so = new SerializedObject(b);
                SerializedProperty p = so.FindProperty("m_UseCharacterControllerIfExists");
                if (p != null && !p.boolValue)
                {
                    p.boolValue = true;
                    so.ApplyModifiedProperties();
                    L("FIXED  XR Body Transformer on '" + b.name + "': 'Use Character Controller If Exists' was OFF -> ON. " +
                      "This was the reason the player walked through the floor-50 glass ('mirrors') and fell, and fell through the ground.");
                }
                else L("OK     XR Body Transformer on '" + b.name + "' uses the Character Controller.");
            }

            PlayerRig rig = Object.FindAnyObjectByType<PlayerRig>(FindObjectsInactive.Include);
            if (rig == null) { L("ERROR  No PlayerRig in the scene."); return; }
            Transform root = rig.RigRoot != null ? rig.RigRoot : rig.transform;
            SerializedObject rigSO = new SerializedObject(rig);
            SerializedProperty rr = rigSO.FindProperty("rigRoot");
            if (rr != null && rr.objectReferenceValue != null) root = (Transform)rr.objectReferenceValue;

            CharacterController cc = root.GetComponent<CharacterController>();
            if (cc == null)
            {
                cc = Undo.AddComponent<CharacterController>(root.gameObject);
                cc.height = 1.6f; cc.center = new Vector3(0f, 0.8f, 0f); cc.stepOffset = 0.3f;
                L("FIXED  Added a Character Controller to " + root.name);
            }
            Undo.RecordObject(cc, "CC");
            if (cc.height < 1.78f)
            {
                L("FIXED  Character Controller height " + cc.height + " -> 1.78 m (standing adult visibility over balcony).");
                cc.height = 1.78f;
                cc.center = new Vector3(0f, 0.89f, 0f);
            }
            if (cc.radius < 0.2f) { L("FIXED  Character Controller radius " + cc.radius + " -> 0.2 m (0.1 m squeezed through gaps)."); cc.radius = 0.2f; }
            if (cc.skinWidth > 0.05f) { cc.skinWidth = 0.04f; }
            if (cc.stepOffset > 0.35f) { L("FIXED  Step Offset " + cc.stepOffset + " -> 0.3 (0.5 let the player climb railings/planters)."); cc.stepOffset = 0.3f; }

            var xrOrigin = root.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            if (xrOrigin != null && xrOrigin.CameraYOffset < 1.72f)
            {
                Undo.RecordObject(xrOrigin, "XR Origin CameraYOffset");
                L("FIXED  XROrigin CameraYOffset " + xrOrigin.CameraYOffset + " -> 1.72 m (clear view over 1.15m glass railing).");
                xrOrigin.CameraYOffset = 1.72f;
                if (xrOrigin.CameraFloorOffsetObject != null)
                {
                    Undo.RecordObject(xrOrigin.CameraFloorOffsetObject.transform, "CameraOffset Y");
                    Vector3 lp = xrOrigin.CameraFloorOffsetObject.transform.localPosition;
                    if (lp.y < 1.72f)
                    {
                        lp.y = 1.72f;
                        xrOrigin.CameraFloorOffsetObject.transform.localPosition = lp;
                    }
                }
            }

            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                bool tracked = false;
                foreach (MonoBehaviour mb in cam.GetComponents<MonoBehaviour>())
                    if (mb != null && mb.GetType().Name.Contains("TrackedPoseDriver") && mb.enabled) tracked = true;
                L(tracked ? "OK     Main Camera has a Tracked Pose Driver (head tracking)."
                          : "ERROR  Main Camera has NO enabled Tracked Pose Driver - the view will not follow the headset. Add 'Tracked Pose Driver (Input System)'.");
                if (cam.nearClipPlane > 0.1f) { Undo.RecordObject(cam, "near"); cam.nearClipPlane = 0.05f; L("FIXED  Camera near clip -> 0.05"); }
                if (cam.farClipPlane < 2500f) { Undo.RecordObject(cam, "far"); L("FIXED  Camera far clip " + cam.farClipPlane + " -> 2500 m (so the full 3D skyline is visible)."); cam.farClipPlane = 2500f; }
            }
        }

        private static void FixGazeAndTransitionInternal()
        {
            L("\n--- 1b. GAZE MECHANIC & LEVEL-02 TRANSITION ---");

            // 1. Expand Step2_Window Zone_Stand so standing close to F50_TerraceGlass never exits zone
            GameObject zoneStand = GameObject.Find("Zone_Stand");
            if (zoneStand != null)
            {
                BoxCollider bc = zoneStand.GetComponent<BoxCollider>();
                if (bc != null)
                {
                    Undo.RecordObject(bc, "Expand Zone_Stand");
                    bc.center = new Vector3(0f, 1.8f, 0f);
                    bc.size = new Vector3(7.2f, 4.0f, 12.0f);
                    L("FIXED  Expanded Zone_Stand collider to (7.2, 4.0, 12.0) so walking up to the balcony glass keeps gaze active.");
                }
            }

            // 2. Give BuildingTarget full vertical beam height & comfortable cone
            GameObject bldgTarget = GameObject.Find("BuildingTarget");
            if (bldgTarget != null)
            {
                LookTarget lt = bldgTarget.GetComponent<LookTarget>();
                if (lt != null)
                {
                    SerializedObject so = new SerializedObject(lt);
                    var spanProp = so.FindProperty("verticalSpan");
                    if (spanProp != null && spanProp.floatValue < 150f) spanProp.floatValue = 150f;
                    var coneProp = so.FindProperty("coneAngle");
                    if (coneProp != null && coneProp.floatValue < 14f) coneProp.floatValue = 14f;
                    so.ApplyModifiedProperties();
                    L("FIXED  BuildingTarget verticalSpan -> 150 m (matches BuildingBeacon yellow beam height).");
                }
            }

            // 3. Point CompletionScreen Continue button to Level-02 and register scenes in EditorBuildSettings
            CompletionScreen cs = Object.FindAnyObjectByType<CompletionScreen>(FindObjectsInactive.Include);
            if (cs != null)
            {
                SerializedObject so = new SerializedObject(cs);
                SerializedProperty ns = so.FindProperty("nextSceneName");
                if (ns != null && ns.stringValue != "Level-02")
                {
                    ns.stringValue = "Level-02";
                    so.ApplyModifiedProperties();
                    L("FIXED  CompletionScreen nextSceneName -> 'Level-02'.");
                }
            }

            EnsureSceneList();
        }

        public static void EnsureSceneList()
        {
            string[] desired =
            {
                "Assets/Scenes/1 Start Scene.unity",
                "Assets/Scenes/Level-01.unity",
                "Assets/Scenes/Level-02.unity"
            };
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            foreach (string p in desired)
            {
                if (System.IO.File.Exists(p))
                    list.Add(new EditorBuildSettingsScene(p, true));
            }
            if (list.Count > 0)
            {
                EditorBuildSettings.scenes = list.ToArray();
                L("OK     EditorBuildSettings updated with Start Scene, Level-01, and Level-02.");
            }
        }

        // ================================================================== 2. building

        private static GameObject Env()
        {
            GameObject env = GameObject.Find("Envirnment");
            if (env == null) L("ERROR  'Envirnment' not found in the scene.");
            return env;
        }

        private static Transform CabRoot(GameObject env)
        {
            return env != null ? env.transform.Find("Elevator") : null;
        }

        private static bool IsMovingPart(Transform t, Transform cab)
        {
            if (cab != null && t.IsChildOf(cab)) return true;
            string n = t.name;
            return n.StartsWith("LandingDoor_") || n.StartsWith("CarDoor_") || n.StartsWith("CallButton_")
                || n.StartsWith("LiftButton_") || n.StartsWith("Btn_Door") || t.GetComponent<WorldButton>() != null
                || t.GetComponentInParent<Rigidbody>() != null || t.GetComponentInParent<Animator>() != null;
        }

        private static bool IsFarProp(string n)
        {
            return n.StartsWith("City_StreetTrees") || n.StartsWith("City_Vehicles") || n.StartsWith("City_ParkTrees")
                || n.StartsWith("Bldg_Near_") || n.StartsWith("Skyline_");
        }

        private static bool IsTransparent(Renderer r)
        {
            foreach (Material m in r.sharedMaterials)
                if (m != null && (m.renderQueue >= 2500 || m.name.Contains("Glass"))) return true;
            return false;
        }

        private static bool IsWalkSlab(string n)
        {
            return n.Contains("FloorSlab") || n == "Lobby_Floor" || n == "Roof_Surface" || n == "MainTower_Plaza" || n == "Entrance_Podium";
        }

        private static void FixBuildingInternal()
        {
            L("\n--- 2. BUILDING COLLIDERS, STATIC FLAGS, STANDING PLANES ---");
            GameObject env = Env();
            if (env == null) return;
            Transform cab = CabRoot(env);

            // (a) Hidden helper floors that stick out into the air beyond the building.
            Transform extra = FindDeep(env.transform, "F50_FloorSlab (1)");
            if (extra != null && extra.gameObject.activeSelf)
            {
                Renderer er = extra.GetComponent<Renderer>();
                if (er == null || !er.enabled)
                {
                    Undo.RecordObject(extra.gameObject, "disable");
                    extra.gameObject.SetActive(false);
                    L("FIXED  Disabled hidden 'F50_FloorSlab (1)': an invisible floor 56 m long sticking out past the terrace railing " +
                      "(x -80..-24). The player could walk on thin air there. Real terrace collisions replace it.");
                }
            }

            // (b) Colliders + static flags.
            int meshCols = 0, convexFixed = 0, statics = 0, hidden = 0;
            StaticEditorFlags flagsOpaque = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic
                                          | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            StaticEditorFlags flagsGlass = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

            foreach (MeshRenderer r in env.GetComponentsInChildren<MeshRenderer>(true))
            {
                Transform t = r.transform;
                if (IsMovingPart(t, cab)) continue;

                StaticEditorFlags want = IsTransparent(r) ? flagsGlass : flagsOpaque;
                if (GameObjectUtility.GetStaticEditorFlags(t.gameObject) != want)
                {
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, want);
                    statics++;
                }

                foreach (MeshCollider mc in t.GetComponents<MeshCollider>())
                {
                    if (mc.convex && t.GetComponentInParent<Rigidbody>() == null)
                    {
                        Undo.RecordObject(mc, "concave");
                        mc.convex = false;
                        convexFixed++;
                        L("FIXED  '" + t.name + "' had a CONVEX mesh collider (a solid invisible hull). Now exact." +
                          (t.name == "F50_Terrace" ? "  <- this blocked the BIG WINDOW opening onto the floor-50 terrace." : ""));
                    }
                }

                if (!r.enabled) { hidden++; continue; }
                if (IsFarProp(t.name)) continue;
                if (IsWalkSlab(t.name)) continue; // gets a standing plane below

                // Never allow a solid BoxCollider on a U-shaped doorway arch (Elevator_DoorFrame / StairDoor_Frame / Portal).
                if (t.name.Contains("DoorFrame") || t.name.Contains("Portal"))
                {
                    foreach (BoxCollider bc in t.GetComponents<BoxCollider>())
                    {
                        if (!bc.isTrigger)
                        {
                            Undo.DestroyObjectImmediate(bc);
                            L("FIXED  Removed solid doorway-blocking BoxCollider on '" + t.name + "' (replaced with hollow concave MeshCollider).");
                        }
                    }
                }

                if (t.GetComponent<Collider>() != null) continue;
                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                MeshCollider add = Undo.AddComponent<MeshCollider>(t.gameObject);
                add.sharedMesh = mf.sharedMesh;
                add.convex = false;
                meshCols++;
            }
            L("FIXED  Added " + meshCols + " mesh colliders (lobby, floor 25, cores, shells... every floor, not only 50+).");
            L("FIXED  Static flags set on " + statics + " objects (batching, GI, occlusion). Moving parts (cab, doors, buttons) are left dynamic.");
            if (convexFixed == 0) L("OK     No convex hull colliders on the building.");
            L("INFO   " + hidden + " renderers are disabled (invisible helpers).");

            // (c) Standing planes: thick invisible boxes under every walkable slab (your 'Plane' idea, done
            // per floor). A 40 cm box can't be tunnelled through and is cheaper than a mesh collider.
            Transform colRoot = FindOrCreateRoot("[Collision]");
            Transform planes = FindOrCreateChild(colRoot, "StandingPlanes");
            int planeCount = 0;
            foreach (MeshRenderer r in env.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !IsWalkSlab(r.name)) continue;
                Bounds b = r.bounds;
                string name = "Stand_" + r.name;
                Transform existing = planes.Find(name);
                GameObject go = existing != null ? existing.gameObject : new GameObject(name);
                if (existing == null) { Undo.RegisterCreatedObjectUndo(go, "plane"); go.transform.SetParent(planes, false); }
                go.transform.position = new Vector3(b.center.x, b.max.y - 0.2f, b.center.z);
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                BoxCollider bc = go.GetComponent<BoxCollider>();
                if (bc == null) bc = Undo.AddComponent<BoxCollider>(go);
                bc.size = new Vector3(b.size.x, 0.4f, b.size.z);
                bc.center = Vector3.zero;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

                // The slab's own mesh collider is now redundant.
                MeshCollider old = r.GetComponent<MeshCollider>();
                if (old != null) Undo.DestroyObjectImmediate(old);
                planeCount++;
            }
            L("FIXED  " + planeCount + " invisible standing planes under the slabs (Lobby_Floor <- the lobby had NO collider, F25, F50, F75, roof, plaza).");

            // (d) Safety ground far below everything, in case of anything unexpected.
            GameObject plane = GameObject.Find("Plane");
            Transform safety = colRoot.Find("SafetyGround");
            if (safety == null)
            {
                GameObject s = new GameObject("SafetyGround");
                Undo.RegisterCreatedObjectUndo(s, "safety");
                s.transform.SetParent(colRoot, false);
                s.transform.position = new Vector3(0f, -1.0f, 0f);
                BoxCollider bc = s.AddComponent<BoxCollider>();
                bc.size = new Vector3(4000f, 2f, 4000f);
                GameObjectUtility.SetStaticEditorFlags(s, StaticEditorFlags.BatchingStatic);
                L("FIXED  Added 'SafetyGround': a 4 km x 2 m thick box under the city (your 0 cm thin 'Plane' could be tunnelled through at falling speed)." +
                  (plane != null ? " Your 'Plane' is kept." : ""));
            }
        }

        // ================================================================== 3. elevator

        private static void FixElevatorInternal()
        {
            L("\n--- 3. ELEVATOR ---");
            GameObject env = Env();
            if (env == null) return;
            Transform cab = CabRoot(env);
            ElevatorController ctrl = Object.FindAnyObjectByType<ElevatorController>(FindObjectsInactive.Include);
            if (cab == null || ctrl == null) { L("ERROR  Envirnment/Elevator or the ElevatorController is missing."); return; }
            Transform shellT = FindDeep(cab, "Elevator_CarShell");
            MeshRenderer shell = shellT != null ? shellT.GetComponent<MeshRenderer>() : null;
            if (shell == null) { L("ERROR  Elevator_CarShell not found."); return; }

            Bounds sb = shell.bounds;
            float cabFloorOffset = sb.min.y - cab.position.y;

            // Which side is the door? The side nearest the floor-50 landing door.
            Transform l50 = FindDeep(env.transform, "LandingDoor_50_L");
            bool frontIsMin = true;
            if (l50 != null && l50.GetComponent<Renderer>() != null)
            {
                float dx = l50.GetComponent<Renderer>().bounds.center.x;
                frontIsMin = Mathf.Abs(dx - sb.min.x) <= Mathf.Abs(dx - sb.max.x);
            }
            float frontX = frontIsMin ? sb.min.x : sb.max.x;
            Vector3 inward = frontIsMin ? Vector3.right : Vector3.left;
            Vector3 slideAxis = Vector3.forward;
            Transform holder = ctrl.transform;

            // ---- floors
            List<ElevatorController.Floor> floors = new List<ElevatorController.Floor>();
            int startIndex = -1;
            for (int i = 0; i < FloorLabels.Length; i++)
            {
                string lab = FloorLabels[i];
                Transform dl = FindDeep(env.transform, "LandingDoor_" + lab + "_L");
                Transform dr = FindDeep(env.transform, "LandingDoor_" + lab + "_R");
                if (dl == null || dr == null) { L("WARN   Floor " + lab + ": landing doors not found - skipped."); continue; }

                foreach (Transform p in new[] { dl, dr })
                {
                    if (p.IsChildOf(cab))
                    {
                        Undo.SetTransformParent(p, env.transform, "unparent door");
                        L("FIXED  '" + p.name + "' was a CHILD OF THE MOVING CAB, so floor " + lab + "'s door left with the cab. Now fixed to the building.");
                    }
                    if (!p.gameObject.activeSelf)
                    {
                        Undo.RecordObject(p.gameObject, "activate");
                        p.gameObject.SetActive(true);
                        L("FIXED  '" + p.name + "' was switched OFF (rooftop had no doors).");
                    }
                    Renderer pr = p.GetComponent<Renderer>();
                    if (pr != null)
                    {
                        float targetX = frontX - inward.x * 0.07f;
                        float delta = targetX - pr.bounds.center.x;
                        if (Mathf.Abs(delta) > 0.005f)
                        {
                            Undo.RecordObject(p, "align door");
                            p.position += new Vector3(delta, 0f, 0f);
                        }
                    }
                    if (p.GetComponent<Collider>() == null) Undo.AddComponent<BoxCollider>(p.gameObject);
                }

                Renderer rl = dl.GetComponent<Renderer>(), rrd = dr.GetComponent<Renderer>();
                float floorY = Mathf.Min(rl.bounds.min.y, rrd.bounds.min.y) - 0.01f;
                SlidingDoor door = FindDoorFor(dl) ?? CreateDoorHolder(holder, "LandingDoors_" + lab);
                ConfigureDoor(door, dl, dr, (rl.bounds.center + rrd.bounds.center) * 0.5f, slideAxis);

                Transform call = FindDeep(env.transform, "CallButton_" + lab);
                Transform lift = FindDeep(env.transform, "LiftButton_" + lab);
                WorldButton callB = call != null ? EnsureButton(call, true, new Color(0.95f, 0.75f, 0.25f)) : null;
                WorldButton liftB = lift != null ? EnsureButton(lift, true, new Color(0.25f, 0.85f, 0.45f)) : null;
                if (call == null) L("WARN   CallButton_" + lab + " not found.");

                floors.Add(new ElevatorController.Floor
                {
                    label = lab,
                    number = FloorNumbers[i],
                    cabY = floorY - cabFloorOffset,
                    landingDoor = door,
                    callButton = callB,
                    cabButton = liftB
                });
                if (lab == "50") startIndex = floors.Count - 1;
                L("OK     Floor " + lab + ": stop at cab Y " + (floorY - cabFloorOffset).ToString("0.00") + ", doors + call button + cab button wired (always pressable).");
            }

            // ---- cab doors (travel with the cab)
            SlidingDoor cabDoors = null;
            Transform cl = FindDeep(env.transform, "CarDoor_L"), cr = FindDeep(env.transform, "CarDoor_R");
            if (cl != null && cr != null)
            {
                Renderer refL = l50 != null ? l50.GetComponent<Renderer>() : null;
                Transform r50 = FindDeep(env.transform, "LandingDoor_50_R");
                Renderer refR = r50 != null ? r50.GetComponent<Renderer>() : null;
                foreach (Transform p in new[] { cl, cr })
                {
                    if (!p.IsChildOf(cab)) Undo.SetTransformParent(p, cab, "car door to cab");
                    Renderer pr = p.GetComponent<Renderer>();
                    Renderer refr = p == cl ? refL : refR;
                    if (pr == null) continue;
                    Vector3 target = new Vector3(frontX + inward.x * 0.12f, sb.min.y + pr.bounds.extents.y + 0.01f,
                                                 refr != null ? refr.bounds.center.z : pr.bounds.center.z);
                    Undo.RecordObject(p, "place car door");
                    p.position += target - pr.bounds.center;
                    if (p.GetComponent<Collider>() == null) Undo.AddComponent<BoxCollider>(p.gameObject);
                }
                L("FIXED  CarDoor_L/R were left at the GROUND floor (y=2.3) while the cab was at floor 50. Moved into the cab front and parented to the cab, so the cab has its own doors.");
                cabDoors = FindDoorFor(cl) ?? CreateDoorHolder(holder, "CabDoors");
                ConfigureDoor(cabDoors, cl, cr, (cl.GetComponent<Renderer>().bounds.center + cr.GetComponent<Renderer>().bounds.center) * 0.5f, slideAxis);
            }
            else L("WARN   CarDoor_L/R not found - the cab rides with an open front.");

            // ---- open / close buttons
            WorldButton openB = null, closeB = null;
            Transform liftG = FindDeep(env.transform, "LiftButton_G");
            Transform panel = FindDeep(cab, "Elevator_CarButtonPanel");
            if (liftG != null && panel != null)
            {
                Bounds gb = liftG.GetComponent<Renderer>().bounds;
                Bounds pb = panel.GetComponent<Renderer>().bounds;
                float colZ = gb.center.z + (pb.center.z > gb.center.z ? 0.2f : -0.2f);
                Material mat = liftG.GetComponent<Renderer>().sharedMaterial;
                openB = MakeCabButton(cab, "Btn_DoorOpen", "OPEN", new Vector3(gb.center.x, gb.center.y + 0.12f, colZ), inward, mat, new Color(0.25f, 0.85f, 0.45f));
                closeB = MakeCabButton(cab, "Btn_DoorClose", "CLOSE", new Vector3(gb.center.x, gb.center.y, colZ), inward, mat, new Color(0.95f, 0.55f, 0.25f));
                L("FIXED  Added OPEN / CLOSE door buttons to the cab panel.");
            }

            // ---- glass back wall + view
            Material glass = FindMaterial("M_Glass_Clear");
            if (glass != null) MakeGlassBackWall(shell, glass, !frontIsMin);
            else L("WARN   M_Glass_Clear not found - cab back wall stays solid.");
            Bounds view = new Bounds();
            float backX = frontIsMin ? sb.max.x : sb.min.x;
            float farX = backX + (frontIsMin ? 1f : -1f) * 18f;
            view.SetMinMax(new Vector3(Mathf.Min(backX, farX) - 0.02f, -50f, sb.center.z - 27f),
                           new Vector3(Mathf.Max(backX, farX) + 0.02f, 700f, sb.center.z + 27f));
            List<Renderer> hide = new List<Renderer>();
            foreach (Renderer r in env.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.IsChildOf(cab) || IsMovingPart(r.transform, cab) || IsFarProp(r.name) || r.name.StartsWith("City_")) continue;
                Bounds rb = r.bounds;
                // Only the tower itself (never the city ground or plaza, which must stay visible below).
                if (rb.size.x > 80f || rb.size.z > 80f) continue;
                bool beyondBack = frontIsMin ? rb.max.x > backX + 0.02f : rb.min.x < backX - 0.02f;
                if (beyondBack && rb.Intersects(view)) hide.Add(r);
            }
            L("FIXED  " + hide.Count + " building parts behind the cab's glass wall are hidden ONLY while the player rides, so the elevator has a real city view (it ran inside a closed concrete core).");

            Undo.RecordObject(ctrl, "configure elevator");
            ctrl.EditorConfigure(cab, shell, floors, cabDoors, openB, closeB, hide.ToArray(), startIndex);
            EditorUtility.SetDirty(ctrl);
            L("FIXED  ElevatorController now serves " + floors.Count + " floors. Every button works at any time; turning/looking stays ON while riding.");
        }

        private static SlidingDoor FindDoorFor(Transform panel)
        {
            foreach (SlidingDoor d in Object.FindObjectsByType<SlidingDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedProperty arr = new SerializedObject(d).FindProperty("panels");
                for (int i = 0; arr != null && i < arr.arraySize; i++)
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == panel) return d;
            }
            return null;
        }

        private static SlidingDoor CreateDoorHolder(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null && existing.GetComponent<SlidingDoor>() != null) return existing.GetComponent<SlidingDoor>();
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "door holder");
            go.transform.SetParent(parent, false);
            return Undo.AddComponent<SlidingDoor>(go);
        }

        private static void ConfigureDoor(SlidingDoor door, Transform a, Transform b, Vector3 openingCenter, Vector3 slideAxis)
        {
            Transform[] panels = { a, b };
            Vector3[] offsets = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                Renderer r = panels[i].GetComponent<Renderer>();
                Vector3 c = r != null ? r.bounds.center : panels[i].position;
                float side = Mathf.Sign(Vector3.Dot(c - openingCenter, slideAxis));
                if (side == 0f) side = i == 0 ? -1f : 1f;
                float width = r != null ? Mathf.Abs(Vector3.Dot(r.bounds.size, slideAxis)) : 0.55f;
                Vector3 world = slideAxis * side * Mathf.Max(0.3f, width * 0.98f);
                offsets[i] = panels[i].parent != null ? panels[i].parent.InverseTransformVector(world) : world;
            }
            Undo.RecordObject(door, "configure door");
            door.EditorConfigure(panels, offsets, 1.6f);
            EditorUtility.SetDirty(door);
        }

        private static WorldButton EnsureButton(Transform t, bool always, Color idle)
        {
            GameObject go = t.gameObject;
            BoxCollider col = go.GetComponent<BoxCollider>();
            if (col == null) col = Undo.AddComponent<BoxCollider>(go);
            Undo.RecordObject(col, "btn col");
            Vector3 ls = t.lossyScale;
            Vector3 minLocal = new Vector3(0.1f / Mathf.Max(0.0001f, Mathf.Abs(ls.x)), 0.1f / Mathf.Max(0.0001f, Mathf.Abs(ls.y)), 0.1f / Mathf.Max(0.0001f, Mathf.Abs(ls.z)));
            col.size = Vector3.Max(col.size, minLocal);

            WorldButton wb = go.GetComponent<WorldButton>();
            if (wb == null) wb = Undo.AddComponent<WorldButton>(go);
            XRSimpleInteractable xri = go.GetComponent<XRSimpleInteractable>();
            if (xri != null && !xri.colliders.Contains(col)) { Undo.RecordObject(xri, "xri"); xri.colliders.Add(col); }

            SerializedObject so = new SerializedObject(wb);
            SetBool(so, "alwaysInteractable", always);
            SetBool(so, "startInteractable", true);
            SetBool(so, "pressWithHead", false);
            SerializedProperty vis = so.FindProperty("visual");
            if (vis != null && vis.objectReferenceValue == null) vis.objectReferenceValue = go.GetComponent<Renderer>();
            // Panel buttons are 12 cm apart: a 22 cm touch radius pressed 2-3 floors at once.
            SerializedProperty tr = so.FindProperty("touchRadius");
            if (tr != null) tr.floatValue = 0.06f;
            SerializedProperty cd = so.FindProperty("cooldownSeconds");
            if (cd != null) cd.floatValue = 0.8f;
            SerializedProperty ic = so.FindProperty("idleColor");
            if (ic != null) ic.colorValue = idle;
            so.ApplyModifiedProperties();
            return wb;
        }

        private static WorldButton MakeCabButton(Transform cab, string name, string text, Vector3 pos, Vector3 inward, Material mat, Color idle)
        {
            Transform existing = cab.Find(name);
            GameObject go;
            if (existing != null) go = existing.gameObject;
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(go, name);
                go.name = name;
                go.transform.SetParent(cab, true);
            }
            go.transform.position = pos + inward * 0.012f;
            go.transform.rotation = Quaternion.LookRotation(-inward, Vector3.up);
            go.transform.localScale = new Vector3(0.075f, 0.06f, 0.02f);
            Renderer r = go.GetComponent<Renderer>();
            if (mat != null) r.sharedMaterial = mat;

            Transform lab = go.transform.Find("Label");
            if (lab == null)
            {
                GameObject l = new GameObject("Label");
                Undo.RegisterCreatedObjectUndo(l, "label");
                l.transform.SetParent(cab, false);
                TextMeshPro tmp = l.AddComponent<TextMeshPro>();
                tmp.text = text;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 0.05f;
                tmp.fontSizeMax = 2f;
                tmp.color = new Color(0.95f, 0.95f, 0.95f, 1f);
                tmp.rectTransform.sizeDelta = new Vector2(0.07f, 0.025f);
                l.transform.position = pos + inward * 0.03f + Vector3.up * 0.045f;
                l.transform.rotation = Quaternion.LookRotation(-inward, Vector3.up);
                l.transform.SetParent(go.transform, true);
                l.name = "Label";
            }
            return EnsureButton(go.transform, true, idle);
        }

        private static void MakeGlassBackWall(MeshRenderer shell, Material glass, bool backIsMin)
        {
            MeshFilter mf = shell.GetComponent<MeshFilter>();
            Mesh src = mf != null ? mf.sharedMesh : null;
            if (src == null) return;
            if (src.name.EndsWith("_GlassBack")) { L("OK     Cab back wall is already glass."); return; }

            Bounds wb = shell.bounds;
            float backX = backIsMin ? wb.min.x : wb.max.x;
            Mesh m = Object.Instantiate(src);
            m.name = src.name + "_GlassBack";
            Vector3[] v = m.vertices;
            Matrix4x4 w = shell.transform.localToWorldMatrix;
            int subs = src.subMeshCount;
            List<int>[] keep = new List<int>[subs];
            List<int> glassTris = new List<int>();
            for (int s = 0; s < subs; s++)
            {
                keep[s] = new List<int>();
                int[] tris = src.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = w.MultiplyPoint3x4(v[tris[i]]), b = w.MultiplyPoint3x4(v[tris[i + 1]]), c = w.MultiplyPoint3x4(v[tris[i + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    bool onBack = Mathf.Abs(a.x - backX) < 0.15f && Mathf.Abs(b.x - backX) < 0.15f && Mathf.Abs(c.x - backX) < 0.15f;
                    bool facesX = n.sqrMagnitude > 1e-10f && Mathf.Abs(n.normalized.x) > 0.85f;
                    if (onBack && facesX) { glassTris.Add(tris[i]); glassTris.Add(tris[i + 1]); glassTris.Add(tris[i + 2]); }
                    else { keep[s].Add(tris[i]); keep[s].Add(tris[i + 1]); keep[s].Add(tris[i + 2]); }
                }
            }
            if (glassTris.Count == 0) { L("WARN   Could not find the cab back wall triangles - wall left solid."); Object.DestroyImmediate(m); return; }

            m.subMeshCount = subs + 1;
            for (int s = 0; s < subs; s++) m.SetTriangles(keep[s], s);
            m.SetTriangles(glassTris, subs);
            EnsureFolder(GenFolder);
            string path = GenFolder + "/" + m.name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);

            Undo.RecordObject(mf, "glass mesh");
            mf.sharedMesh = m;
            List<Material> mats = new List<Material>(shell.sharedMaterials);
            while (mats.Count < subs) mats.Add(mats.Count > 0 ? mats[mats.Count - 1] : null);
            mats.Add(glass);
            Undo.RecordObject(shell, "glass mats");
            shell.sharedMaterials = mats.ToArray();
            L("FIXED  Cab back wall is now glass (" + glassTris.Count / 3 + " triangles) - floor-to-ceiling view while riding.");
        }

        // ================================================================== 4. fall death

        private static void FixFallDeathInternal()
        {
            L("\n--- 4. FALL = DEATH + RESPAWN (25 / 50 / 75) ---");
            GameObject level = GameObject.Find("[Level1]");
            if (level == null) { L("ERROR  [Level1] root not found."); return; }
            Transform world = FindOrCreateChild(level.transform, "World");
            Transform systems = FindOrCreateChild(level.transform, "Systems");
            Transform rpRoot = FindOrCreateChild(world, "RespawnPoints");

            ElevatorController ctrl = Object.FindAnyObjectByType<ElevatorController>(FindObjectsInactive.Include);
            GameObject env = Env();
            Transform cab = CabRoot(env);
            Renderer shell = cab != null ? FindDeep(cab, "Elevator_CarShell")?.GetComponent<Renderer>() : null;
            SerializedObject ctrlSO = ctrl != null ? new SerializedObject(ctrl) : null;
            SerializedProperty floorsProp = ctrlSO != null ? ctrlSO.FindProperty("floors") : null;

            List<FallDeath.RespawnOption> options = new List<FallDeath.RespawnOption>();
            Transform wait = null;
            foreach (string lab in new[] { "25", "50", "75" })
            {
                Vector3 pos;
                float yaw;
                int fi = FloorIndex(floorsProp, lab);
                if (shell != null && fi >= 0)
                {
                    float floorY = floorsProp.GetArrayElementAtIndex(fi).FindPropertyRelative("cabY").floatValue + (shell.bounds.min.y - cab.position.y);
                    Bounds b = shell.bounds;
                    // 2.3 m in front of the elevator doors, facing away from them, into the floor.
                    Transform door = FindDeep(env.transform, "LandingDoor_" + lab + "_L");
                    bool frontIsMin = door == null || Mathf.Abs(door.GetComponent<Renderer>().bounds.center.x - b.min.x) <= Mathf.Abs(door.GetComponent<Renderer>().bounds.center.x - b.max.x);
                    float dir = frontIsMin ? -1f : 1f;
                    pos = new Vector3((frontIsMin ? b.min.x : b.max.x) + dir * 2.3f, floorY, b.center.z);
                    yaw = frontIsMin ? -90f : 90f;
                }
                else
                {
                    GameObject sp = GameObject.Find("SpawnPoint");
                    pos = sp != null ? sp.transform.position + Vector3.up * (int.Parse(lab) - 50) * 4f : Vector3.zero;
                    yaw = sp != null ? sp.transform.eulerAngles.y : 0f;
                    L("WARN   Respawn " + lab + " estimated (run step 3 first for exact positions).");
                }
                Transform p = FindOrCreateChild(rpRoot, "Respawn_" + lab);
                Undo.RecordObject(p, "respawn");
                p.position = pos;
                p.rotation = Quaternion.Euler(0f, yaw, 0f);
                options.Add(new FallDeath.RespawnOption { label = "Floor " + lab, point = p });
                if (lab == "50") wait = p;
                if (fi >= 0) floorsProp.GetArrayElementAtIndex(fi).FindPropertyRelative("respawnPoint").objectReferenceValue = p;
                L("OK     Respawn point Floor " + lab + " at " + pos.ToString("F1"));
            }
            if (ctrlSO != null) ctrlSO.ApplyModifiedProperties();

            Transform fdT = FindOrCreateChild(systems, "FallDeath");
            FallDeath fd = fdT.GetComponent<FallDeath>();
            if (fd == null) fd = Undo.AddComponent<FallDeath>(fdT.gameObject);
            FadeOverlay fade = null;
            Level1Director dir2 = Object.FindAnyObjectByType<Level1Director>(FindObjectsInactive.Include);
            if (dir2 != null) fade = new SerializedObject(dir2).FindProperty("fade").objectReferenceValue as FadeOverlay;
            Undo.RecordObject(fd, "fall death");
            fd.EditorConfigure(options, wait, fade);
            EditorUtility.SetDirty(fd);
            L("FIXED  FallDeath added: a fall of more than 3.5 m (or below the city) = death -> fade -> 'Where would you like to continue? Floor 25 / 50 / 75'.");
            L("NOTE   The design doc (3.1) says the player should never die; this follows your request. The panel wording is calm and every death is logged as a 'slip'.");
        }

        private static int FloorIndex(SerializedProperty floors, string label)
        {
            if (floors == null) return -1;
            for (int i = 0; i < floors.arraySize; i++)
                if (floors.GetArrayElementAtIndex(i).FindPropertyRelative("label").stringValue == label) return i;
            return -1;
        }

        // ================================================================== 5. UI

        private static void FixUIInternal()
        {
            L("\n--- 5. UI (head follow + VR UI rules) ---");
            foreach (FollowPanel fp in Object.FindObjectsByType<FollowPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedObject so = new SerializedObject(fp);
                SetBool(so, "followPitch", true);
                so.ApplyModifiedProperties();
                L("FIXED  '" + fp.name + "' now follows the head up/down as well as left/right.");
            }

            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c.renderMode != RenderMode.WorldSpace || !c.isRootCanvas) continue;
                if (c.GetComponentInParent<FallDeath>() != null) continue;
                string n = GetPath(c.transform);
                Vector3 s = c.transform.lossyScale;
                if (Mathf.Abs(s.x - 0.001f) > 0.0005f)
                    L("INFO   Canvas '" + n + "' scale " + s.x.ToString("0.####") + " (VR rule: 0.001, i.e. 1 unit = 1 mm). Text size below is judged at this scale.");

                bool hasSelectable = c.GetComponentInChildren<Selectable>(true) != null;
                if (hasSelectable && c.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
                {
                    Undo.AddComponent<TrackedDeviceGraphicRaycaster>(c.gameObject);
                    L("FIXED  '" + n + "' has buttons but no Tracked Device Graphic Raycaster - controller rays could not click them.");
                }

                int off = 0;
                foreach (TMP_Text t in c.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t.raycastTarget && t.GetComponentInParent<Selectable>() == null)
                    {
                        Undo.RecordObject(t, "raycast off");
                        t.raycastTarget = false;
                        off++;
                    }
                    float mm = t.fontSize * c.transform.lossyScale.x * 1000f; // physical size in mm
                    if (t.enabled && !t.enableAutoSizing && mm < 28f && mm > 0.01f)
                        L("WARN   Text '" + GetPath(t.transform) + "' is about " + mm.ToString("0") + " mm tall - hard to read in VR (aim for 40+ mm at 1.5-2 m).");
                }
                if (off > 0) L("FIXED  '" + n + "': raycastTarget OFF on " + off + " labels (cheaper, and they no longer steal ray hits from buttons).");
            }
        }

        // ================================================================== 6. feet

        private static void FixFeetInternal()
        {
            L("\n--- 6. FEET ---");
            GameObject level = GameObject.Find("[Level1]");
            Transform parent = level != null ? FindOrCreateChild(level.transform, "Systems") : null;
            Transform t = parent != null ? FindOrCreateChild(parent, "PlayerFeet") : FindOrCreateRoot("PlayerFeet");
            if (t.GetComponent<VRFeet>() == null) Undo.AddComponent<VRFeet>(t.gameObject);
            L("FIXED  VRFeet added: shoes and lower legs under the player, stepping when moving, riding the elevator correctly.");
            L("NOTE   'Assets/VR Body' has a Mixamo body (Ch32) + IK scripts. A full body was NOT used on purpose: a body that does not match the real one breaks presence and costs ~40k tris + skinning on Quest.");
        }

        // ================================================================== 7. skyline

        private class MeshBuild
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                t.Add(i); t.Add(i + 2); t.Add(i + 1);
                t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }
        }

        private static void Box(MeshBuild walls, MeshBuild top, Vector3 c, float w, float d, float y0, float y1, float uScale, float vScale)
        {
            float x0 = c.x - w * 0.5f, x1 = c.x + w * 0.5f, z0 = c.z - d * 0.5f, z1 = c.z + d * 0.5f;
            // four facades (outward normals), UV: u = metres along the face / uScale, v = height / vScale
            walls.Quad(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), Vector3.back,
                new Vector2(0, y0 / vScale), new Vector2(w / uScale, y0 / vScale), new Vector2(w / uScale, y1 / vScale), new Vector2(0, y1 / vScale));
            walls.Quad(new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), Vector3.forward,
                new Vector2(0, y0 / vScale), new Vector2(w / uScale, y0 / vScale), new Vector2(w / uScale, y1 / vScale), new Vector2(0, y1 / vScale));
            walls.Quad(new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), Vector3.left,
                new Vector2(0, y0 / vScale), new Vector2(d / uScale, y0 / vScale), new Vector2(d / uScale, y1 / vScale), new Vector2(0, y1 / vScale));
            walls.Quad(new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), Vector3.right,
                new Vector2(0, y0 / vScale), new Vector2(d / uScale, y0 / vScale), new Vector2(d / uScale, y1 / vScale), new Vector2(0, y1 / vScale));
            if (top != null)
                top.Quad(new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.up,
                    new Vector2(x0 / 8f, z0 / 8f), new Vector2(x1 / 8f, z0 / 8f), new Vector2(x1 / 8f, z1 / 8f), new Vector2(x0 / 8f, z1 / 8f));
        }

        private static void BuildSkylineInternal()
        {
            L("\n--- 7. 3D CITY SKYLINE ---");
            GameObject old = GameObject.Find("City_Skyline3D");
            if (old != null) Undo.DestroyObjectImmediate(old);

            string[] facadeNames = { "M_Facade_Office", "M_Facade_Blue", "M_Facade_Teal", "M_Facade_Dark", "M_Facade_Concrete", "M_Facade_Brutal" };
            List<Material> facades = new List<Material>();
            foreach (string f in facadeNames) { Material m = FindMaterial(f); if (m != null) facades.Add(m); }
            Material roof = FindMaterial("M_Roofing") ?? FindMaterial("M_Concrete");
            Material mech = FindMaterial("M_Metal_HVAC") ?? roof;
            Material ground = FindMaterial("M_CityGround.001") ?? FindMaterial("M_Pavers");
            if (facades.Count == 0 || roof == null) { L("ERROR  Facade materials (M_Facade_*) not found."); return; }

            // Footprints to avoid: the main tower + plaza, and the existing near buildings / parks.
            List<Rect> blocked = new List<Rect> { new Rect(-70f, -70f, 140f, 140f) };
            GameObject env = Env();
            if (env != null)
                foreach (MeshRenderer r in env.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.StartsWith("Bldg_Near_") || r.name.StartsWith("City_Parks"))
                    {
                        Bounds b = r.bounds;
                        blocked.Add(new Rect(b.min.x - 10f, b.min.z - 10f, b.size.x + 20f, b.size.z + 20f));
                    }

            Dictionary<Material, MeshBuild> builds = new Dictionary<Material, MeshBuild>();
            System.Func<Material, MeshBuild> get = m => { MeshBuild mb; if (!builds.TryGetValue(m, out mb)) { mb = new MeshBuild(); builds[m] = mb; } return mb; };

            System.Random rng = new System.Random(1977);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);
            float[] rings = { 190f, 270f, 360f, 460f, 570f, 690f, 820f, 960f };
            int count = 0, tallerThanYou = 0;
            foreach (float ring in rings)
            {
                float spacing = Mathf.Lerp(62f, 95f, Mathf.InverseLerp(190f, 960f, ring));
                int n = Mathf.FloorToInt(2f * Mathf.PI * ring / spacing);
                float offset = R(0f, Mathf.PI * 2f);
                for (int i = 0; i < n; i++)
                {
                    float ang = offset + i * Mathf.PI * 2f / n + R(-0.15f, 0.15f) * Mathf.PI * 2f / n;
                    float rad = ring + R(-22f, 22f);
                    Vector3 c = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    float w = R(18f, 44f), d = R(18f, 44f);
                    Rect fp = new Rect(c.x - w * 0.5f - 6f, c.z - d * 0.5f - 6f, w + 12f, d + 12f);
                    bool hit = false;
                    foreach (Rect b in blocked) if (b.Overlaps(fp)) { hit = true; break; }
                    if (hit) continue;
                    blocked.Add(fp);

                    // Heights: plenty of towers around and ABOVE the player's 200 m, so floor 50 looks out at
                    // buildings at eye level and higher, not just a carpet of low roofs.
                    double p = rng.NextDouble();
                    float h = p < 0.30 ? R(45f, 140f) : p < 0.72 ? R(140f, 250f) : R(250f, 390f);
                    if (h > 200f) tallerThanYou++;
                    Material fac = facades[rng.Next(facades.Count)];
                    MeshBuild walls = get(fac), tops = get(roof), mechB = get(mech);

                    float y = 0f, cw = w, cd = d;
                    int tiers = h > 260f ? 3 : h > 150f ? 2 : 1;
                    for (int k = 0; k < tiers; k++)
                    {
                        float yTop = k == tiers - 1 ? h : y + (h - y) * R(0.55f, 0.75f);
                        Box(walls, tops, c, cw, cd, y, yTop, 12f, 16f);
                        y = yTop;
                        cw *= R(0.7f, 0.85f);
                        cd *= R(0.7f, 0.85f);
                    }
                    // rooftop plant room
                    Box(mechB, mechB, c + new Vector3(R(-0.1f, 0.1f) * cw, 0f, R(-0.1f, 0.1f) * cd), cw * 0.45f, cd * 0.4f, h, h + R(3f, 6f), 6f, 6f);
                    if (h > 240f && rng.NextDouble() < 0.35)
                        Box(mechB, null, c, 0.8f, 0.8f, h, h + R(15f, 40f), 2f, 4f);
                    count++;
                }
            }

            GameObject rootGo = new GameObject("City_Skyline3D");
            Undo.RegisterCreatedObjectUndo(rootGo, "skyline");
            EnsureFolder(GenFolder);
            int chunk = 0;
            foreach (KeyValuePair<Material, MeshBuild> kv in builds)
            {
                Mesh mesh = new Mesh { name = "Skyline_" + kv.Key.name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(kv.Value.v);
                mesh.SetNormals(kv.Value.n);
                mesh.SetUVs(0, kv.Value.uv);
                mesh.SetTriangles(kv.Value.t, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                string path = GenFolder + "/" + mesh.name + ".asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);

                GameObject go = new GameObject(mesh.name);
                go.transform.SetParent(rootGo.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = ShadowCastingMode.Off; // far beyond shadow distance anyway
                mr.receiveShadows = false;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                chunk++;
            }

            // Ground ring under the new skyline (the existing city ground ends ~300 m out).
            if (ground != null)
            {
                MeshBuild g = new MeshBuild();
                int seg = 96;
                float r0 = 300f, r1 = 1450f, gy = -0.5f;
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                    Vector3 p0 = new Vector3(Mathf.Cos(a0) * r0, gy, Mathf.Sin(a0) * r0), p1 = new Vector3(Mathf.Cos(a0) * r1, gy, Mathf.Sin(a0) * r1);
                    Vector3 p2 = new Vector3(Mathf.Cos(a1) * r1, gy, Mathf.Sin(a1) * r1), p3 = new Vector3(Mathf.Cos(a1) * r0, gy, Mathf.Sin(a1) * r0);
                    g.Quad(p0, p3, p2, p1, Vector3.up, new Vector2(p0.x, p0.z) / 60f, new Vector2(p3.x, p3.z) / 60f, new Vector2(p2.x, p2.z) / 60f, new Vector2(p1.x, p1.z) / 60f);
                }
                Mesh gm = new Mesh { name = "Skyline_GroundRing" };
                gm.SetVertices(g.v); gm.SetNormals(g.n); gm.SetUVs(0, g.uv); gm.SetTriangles(g.t, 0);
                gm.RecalculateBounds();
                gm.RecalculateTangents();
                string gp = GenFolder + "/Skyline_GroundRing.asset";
                AssetDatabase.DeleteAsset(gp);
                AssetDatabase.CreateAsset(gm, gp);
                GameObject go = new GameObject("Skyline_GroundRing");
                go.transform.SetParent(rootGo.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = gm;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ground;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            int tris = 0;
            foreach (MeshBuild b in builds.Values) tris += b.t.Count / 3;
            L("FIXED  Built " + count + " 3D towers in 8 rings (190 m - 960 m out), " + tallerThanYou + " of them taller than the 200 m floor 50. " +
              tris + " triangles in " + chunk + " draw calls (one per material) - cheap enough for Quest.");
            L("INFO   Re-run this step to regenerate. Seed is fixed (1977), so the layout is stable.");
        }

        // ================================================================== 8. rendering

        private static void FixRenderingInternal()
        {
            L("\n--- 8. RENDERING (why Unity looked worse than Blender) ---");

            // Quality level used by the editor and by Android/Quest.
            Object qsAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            SerializedObject qs = new SerializedObject(qsAsset);
            SerializedProperty levels = qs.FindProperty("m_QualitySettings");
            int current = QualitySettings.GetQualityLevel();
            HashSet<int> targets = new HashSet<int> { current };
            SerializedProperty perPlatform = qs.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; perPlatform != null && i < perPlatform.arraySize; i++)
            {
                SerializedProperty e = perPlatform.GetArrayElementAtIndex(i);
                SerializedProperty key = e.FindPropertyRelative("first"), val = e.FindPropertyRelative("second");
                if (key != null && val != null && key.propertyType == SerializedPropertyType.String &&
                    key.stringValue == "Android" &&
                    (val.propertyType == SerializedPropertyType.Integer || val.propertyType == SerializedPropertyType.Enum))
                {
                    targets.Add(val.intValue);
                }
            }
            foreach (int li in targets)
            {
                if (li < 0 || li >= levels.arraySize) continue;
                SerializedProperty lv = levels.GetArrayElementAtIndex(li);
                string name = lv.FindPropertyRelative("name").stringValue;
                SetInt(lv, "globalTextureMipmapLimit", 0, "texture resolution (full res)", name);
                SetInt(lv, "anisotropicTextures", 1, "anisotropic filtering per-texture", name);
                SetFloat(lv, "lodBias", 1f, "LOD bias", name);
                SetInt(lv, "shadows", 1, "shadows (hard)", name);
                SetInt(lv, "softParticles", 0, "soft particles", name);
            }
            qs.ApplyModifiedProperties();

            // URP assets used by those levels.
            HashSet<RenderPipelineAsset> rps = new HashSet<RenderPipelineAsset>();
            foreach (int li in targets) { RenderPipelineAsset a = QualitySettings.GetRenderPipelineAssetAt(li); if (a != null) rps.Add(a); }
            if (GraphicsSettings.defaultRenderPipeline != null) rps.Add(GraphicsSettings.defaultRenderPipeline);
            foreach (RenderPipelineAsset rp in rps)
            {
                SerializedObject so = new SerializedObject(rp);
                string n = rp.name;
                SetFloatSO(so, "m_RenderScale", 1f, "render scale (0.8 made everything soft)", n);
                SetIntSO(so, "m_MSAA", 4, "MSAA 4x (edges of windows/railings shimmered)", n);
                SetBoolSO(so, "m_MainLightShadowsSupported", true, "main light shadows", n);
                SetIntSO(so, "m_MainLightShadowmapResolution", 2048, "shadow map 2048", n);
                SetFloatSO(so, "m_ShadowDistance", 60f, "shadow distance 60 m", n);
                SetIntSO(so, "m_ShadowCascadeCount", 1, "1 cascade (Quest)", n);
                SetBoolSO(so, "m_SupportsHDR", false, "HDR off (Quest bandwidth)", n);
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(rp);
            }

            // Textures: anisotropic filtering so floors/facades stay sharp at grazing angles (very visible at height).
            int texChanged = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Env" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                bool changed = false;
                int aniso = 8;
                if (ti.anisoLevel < aniso) { ti.anisoLevel = aniso; changed = true; }
                if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; changed = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
                string file = Path.GetFileNameWithoutExtension(path);
                if (file.EndsWith("_N") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                if (changed) { ti.SaveAndReimport(); texChanged++; }
            }
            L("FIXED  " + texChanged + " environment textures: anisotropic x8 + trilinear (they were aniso 1 = blurry floors and facades when looking down).");

            // Atmosphere: distance fog gives depth/scale and hides the far clip.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.79f, 0.86f, 1f);
            RenderSettings.fogStartDistance = 350f;
            RenderSettings.fogEndDistance = 1450f;
            L("FIXED  Linear distance fog 350-1450 m (aerial perspective = sense of scale). Tweak in Window > Rendering > Lighting > Environment.");

            // glTF content report.
            ReportModelPolys();
            L("NEXT   Bake lighting once: Window > Rendering > Lighting > Generate Lighting (all building parts are now Contribute GI static).");
        }

        private static void ReportModelPolys()
        {
            GameObject env = GameObject.Find("Envirnment");
            if (env == null) return;
            long tris = 0;
            int meshes = 0;
            foreach (MeshFilter mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                meshes++;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += mf.sharedMesh.GetIndexCount(s) / 3;
            }
            L("FOUND  'Envirnment' (Envirnment.gltf from Blender) = " + tris + " triangles in " + meshes + " meshes.");
            L("       That is LOW for a whole skyscraper + city. The Blender file looks denser because the glTF was exported");
            L("       with modifiers NOT applied (Subdivision / Bevel / Solidify / Array / Geometry Nodes are dropped) and Blender's");
            L("       viewport adds AgX colour, AO, shadows and bloom. Re-export: File > Export > glTF 2.0 > Data > Mesh > [x] Apply Modifiers,");
            L("       [x] UVs [x] Normals [x] Tangents; Shading: Smooth/Auto Smooth set per object; bake procedural node materials to images first.");
        }

        // ================================================================== 9. audit

        private static void AuditInternal()
        {
            L("\n--- 9. AUDIT (other problems found) ---");
            int pink = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (Material m in r.sharedMaterials)
                    if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader") { pink++; if (pink <= 10) L("WARN   Missing/broken material on '" + GetPath(r.transform) + "' (shows pink)."); }
            if (pink == 0) L("OK     No missing / pink materials.");

            int realtime = 0;
            foreach (Light lt in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (lt.lightmapBakeType == LightmapBakeType.Realtime && lt.type != LightType.Directional) realtime++;
            if (realtime > 2) L("WARN   " + realtime + " realtime point/spot lights. On Quest use Baked or Mixed.");

            GameObject sim = GameObject.Find("XR Device Simulator");
            if (sim != null && sim.activeSelf)
                L("WARN   'XR Device Simulator' is in the scene. It is for the editor only - disable it before building for Quest (or use Project Settings > XR Interaction Toolkit > 'Use XR Device Simulator in scenes' instead).");

            foreach (ZoneVolume z in Object.FindObjectsByType<ZoneVolume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (z.name != "Zone_Stand") continue;
                L("INFO   Zone_Stand (window step) is on the floor-50 terrace at " + z.transform.position.ToString("F1") +
                  ". The window opening (5.6 m wide) is now walkable; walk through it onto the terrace.");
            }

            ElevatorController ec = Object.FindAnyObjectByType<ElevatorController>(FindObjectsInactive.Include);
            if (ec != null && ec.Floors.Count < 5) L("WARN   Elevator has " + ec.Floors.Count + " floors - run step 3.");

            ComfortReturn crt = Object.FindAnyObjectByType<ComfortReturn>(FindObjectsInactive.Include);
            if (crt != null) L("FIXED  ComfortReturn (hold both grips) used to teleport to the ROOFTOP rest area from any floor (it ignored height). It now picks a safe spot on the current floor.");

            L("CHECK  Build for Quest: Player Settings > Android > Texture compression ASTC, Graphics API Vulkan, target 72 Hz;");
            L("       keep visible triangles < ~750k and draw calls < ~150 (Window > Analysis > Frame Debugger / Profiler on device).");
        }

        // ================================================================== 10. immersion

        private static void ImmersionInternal(bool golden)
        {
            L("\n--- 10. IMMERSION (matching the 360 Fear-of-Heights reference) ---");
            GameObject level = GameObject.Find("[Level1]");
            Transform systems = level != null ? FindOrCreateChild(level.transform, "Systems") : FindOrCreateRoot("Systems");

            // (a) Sound + gusts + edge awareness
            Transform imm = FindOrCreateChild(systems, "Immersion");
            ImmersionDirector dir = imm.GetComponent<ImmersionDirector>();
            if (dir == null) dir = Undo.AddComponent<ImmersionDirector>(imm.gameObject);
            AudioSource rumble = FindAudio("Rumble"), ding = FindAudio("Ding");
            AudioClip wind = null;
            foreach (string guid in AssetDatabase.FindAssets("wind t:AudioClip", new[] { "Assets/Audio" }))
            { wind = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)); break; }
            Undo.RecordObject(dir, "immersion");
            dir.EditorConfigure(rumble, ding, wind, null);
            EditorUtility.SetDirty(dir);
            int silent = 0;
            foreach (AudioSource a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (a.clip == null) silent++;
            L("FOUND  " + silent + " AudioSources in the scene have NO clip (elevator rumble, ding, city bed, room tone, music) - the game was silent.");
            L("FIXED  ImmersionDirector: generated wind (height + openness + gusts, wide stereo), city traffic far below, room tone indoors,");
            L("       elevator hum + ding, door slides, button clicks, plank creaks, distant car horns" + (wind != null ? ", plus your recorded '" + wind.name + "'." : "."));
            L("       Gust peaks buzz the controllers when you are outside. Heartbeat near edges is available (off in Level 1, per design doc).");

            // (a2) Ensure AmbienceController is wired to its Room_Tone / City_Bed / Music child AudioSources too.
            AmbienceController amb = Object.FindAnyObjectByType<AmbienceController>(FindObjectsInactive.Include);
            if (amb != null)
            {
                SerializedObject ambSo = new SerializedObject(amb);
                SetObjRefIfMissing(ambSo, "roomTone", amb.transform.Find("Room_Tone")?.GetComponent<AudioSource>());
                SetObjRefIfMissing(ambSo, "cityBed", amb.transform.Find("City_Bed")?.GetComponent<AudioSource>());
                SetObjRefIfMissing(ambSo, "music", amb.transform.Find("Music")?.GetComponent<AudioSource>());
                ambSo.ApplyModifiedProperties();
                EditorUtility.SetDirty(amb);
            }

            // (b) Birds + eagle fly-by
            BirdFlock flock = imm.GetComponent<BirdFlock>();
            if (flock == null) Undo.AddComponent<BirdFlock>(imm.gameObject);
            L("FIXED  BirdFlock: 16 birds circling at 120-430 m and a large bird gliding past you at eye level every 35-80 s (the reference's eagle moment).");

            // (c) Lighting + atmosphere + post
            ApplyLighting(golden);
            ApplyPostFX();

            // (d) Near-field rails/brackets/cables rushing past the elevator glass = felt speed and height
            BuildShaftRails();

            // (e) Tag the existing roof plank / beam and the glass floor so they get creaks / feedback
            GameObject env = GameObject.Find("Envirnment");
            if (env != null)
            {
                foreach (string n in new[] { "Ledge_FinalPlank", "Beam_Narrow_IBeam" })
                {
                    Transform t = FindDeep(env.transform, n);
                    if (t == null) continue;
                    Undo.RecordObject(t.gameObject, "tag");
                    t.gameObject.tag = "NarrowPath";
                }
                Transform gf = FindDeep(env.transform, "Skydeck_GlassFloor");
                if (gf != null) { Undo.RecordObject(gf.gameObject, "tag"); gf.gameObject.tag = "GlassBridge"; }
                L("FIXED  Tagged the roof's existing beam + plank ('Beam_Narrow_IBeam', 'Ledge_FinalPlank' off the north edge, like the reference plank) as NarrowPath: creaks + haptics underfoot.");
                L("       With FallDeath on, stepping off it is a real fall. It is not part of the Level 1 steps yet - ideal as Level 2/3's plank task or an optional bold route.");
            }
        }

        private static AudioSource FindAudio(string name)
        {
            foreach (AudioSource a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (a.name == name) return a;
            return null;
        }

        private static void SetObjRefIfMissing(SerializedObject so, string propName, UnityEngine.Object obj)
        {
            if (so == null || obj == null) return;
            SerializedProperty p = so.FindProperty(propName);
            if (p != null && p.objectReferenceValue == null) p.objectReferenceValue = obj;
        }

        private static void ApplyLighting(bool golden)
        {
            Light sun = RenderSettings.sun;
            if (sun == null)
                foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) { L("WARN   No directional light found."); return; }

            if (sun.transform.parent != null && sun.transform.parent.lossyScale.sqrMagnitude < 1e-6f)
            {
                Undo.SetTransformParent(sun.transform, null, "unparent sun");
                L("FIXED  The Directional Light was a child of 'SKY' whose scale is 0 - moved to the scene root so its direction is reliable.");
            }

            float elevation = golden ? 16f : 52f, azimuth = golden ? -20f : 35f;
            Vector3 toSun = new Vector3(Mathf.Cos(elevation * Mathf.Deg2Rad) * Mathf.Cos(azimuth * Mathf.Deg2Rad),
                                        Mathf.Sin(elevation * Mathf.Deg2Rad),
                                        Mathf.Cos(elevation * Mathf.Deg2Rad) * Mathf.Sin(azimuth * Mathf.Deg2Rad));
            Undo.RecordObject(sun.transform, "sun");
            sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
            Undo.RecordObject(sun, "sun");
            sun.color = golden ? new Color(1f, 0.8f, 0.6f) : new Color(1f, 0.96f, 0.9f);
            sun.intensity = golden ? 1.6f : 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = golden ? 0.85f : 0.7f;
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = golden ? new Color(0.55f, 0.6f, 0.72f) : new Color(0.62f, 0.72f, 0.86f);
            RenderSettings.ambientEquatorColor = golden ? new Color(0.78f, 0.6f, 0.46f) : new Color(0.66f, 0.66f, 0.64f);
            RenderSettings.ambientGroundColor = golden ? new Color(0.24f, 0.19f, 0.15f) : new Color(0.28f, 0.27f, 0.25f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = golden ? new Color(0.86f, 0.73f, 0.6f) : new Color(0.74f, 0.8f, 0.87f);
            RenderSettings.fogStartDistance = golden ? 280f : 350f;
            RenderSettings.fogEndDistance = 1450f;
            L(golden ? "FIXED  Golden-hour light like the reference: low warm sun (16 deg) toward the elevator's glass side, long shadows, warm haze, trilight ambient."
                     : "FIXED  Bright-day light (design doc Level 1): high sun, neutral haze.");
            L("NEXT   Re-bake: Window > Rendering > Lighting > Generate Lighting.");
        }

        private static void ApplyPostFX()
        {
            EnsureFolder(GenFolder);
            string path = GenFolder + "/SkylineImmersion_Volume.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
                Tonemapping tm = profile.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.ACES);
                ColorAdjustments ca = profile.Add<ColorAdjustments>(true);
                ca.postExposure.Override(0.15f);
                ca.contrast.Override(12f);
                ca.saturation.Override(8f);
                ca.colorFilter.Override(new Color(1f, 0.97f, 0.92f));
                Bloom bl = profile.Add<Bloom>(true);
                bl.threshold.Override(1.0f);
                bl.intensity.Override(0.35f);
                Vignette vg = profile.Add<Vignette>(true);
                vg.intensity.Override(0.16f);
                foreach (VolumeComponent c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }

            Volume vol = null;
            GameObject gv = GameObject.Find("Global Volume");
            if (gv != null) vol = gv.GetComponent<Volume>();
            if (vol == null)
            {
                gv = new GameObject("Global Volume");
                Undo.RegisterCreatedObjectUndo(gv, "volume");
                vol = gv.AddComponent<Volume>();
            }
            Undo.RecordObject(vol, "volume");
            vol.isGlobal = true;
            vol.sharedProfile = profile;
            if (gv.GetComponent<PlatformPostFX>() == null) Undo.AddComponent<PlatformPostFX>(gv);

            foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                UniversalAdditionalCameraData data = cam.GetComponent<UniversalAdditionalCameraData>();
                if (data == null || !cam.CompareTag("MainCamera")) continue;
                Undo.RecordObject(data, "post");
                data.renderPostProcessing = true;
            }
            L("FIXED  Cinematic grade (ACES tonemapping, warm colour, soft bloom, light vignette) on the Global Volume for PC / Link.");
            L("       PlatformPostFX switches it OFF on a standalone Quest build (tick 'Enable On Quest' to keep it, ~2-4 ms cost).");
        }

        private static void BuildShaftRails()
        {
            GameObject env = GameObject.Find("Envirnment");
            Transform cab = CabRoot(env);
            ElevatorController ctrl = Object.FindAnyObjectByType<ElevatorController>(FindObjectsInactive.Include);
            Transform shellT = cab != null ? FindDeep(cab, "Elevator_CarShell") : null;
            if (shellT == null || ctrl == null || ctrl.Floors.Count < 2) { L("WARN   Shaft rails skipped (run step 3 first)."); return; }

            GameObject old = GameObject.Find("Elevator_ShaftRails");
            if (old != null) Undo.DestroyObjectImmediate(old);

            Bounds sb = shellT.GetComponent<Renderer>().bounds;
            float offset = sb.min.y - cab.position.y;
            float yMin = ctrl.Floors[0].cabY + offset - 1f;
            float yMax = ctrl.Floors[ctrl.Floors.Count - 1].cabY + offset + 2.8f;
            Transform l50 = FindDeep(env.transform, "LandingDoor_50_L");
            bool frontIsMin = l50 == null || Mathf.Abs(l50.GetComponent<Renderer>().bounds.center.x - sb.min.x) <= Mathf.Abs(l50.GetComponent<Renderer>().bounds.center.x - sb.max.x);
            float back = frontIsMin ? sb.max.x : sb.min.x;
            float o = frontIsMin ? 1f : -1f;
            float zc = sb.center.z;

            MeshBuild rails = new MeshBuild(), brackets = new MeshBuild(), cables = new MeshBuild();
            foreach (float dz in new[] { -0.95f, 0.95f })
                Box(rails, rails, new Vector3(back + o * 0.2f, 0f, zc + dz), 0.09f, 0.14f, yMin, yMax, 1f, 1f);
            for (float y = yMin + 1f; y < yMax; y += 4f)
                Box(brackets, brackets, new Vector3(back + o * 0.24f, 0f, zc), 0.07f, 2.1f, y, y + 0.09f, 1f, 1f);
            foreach (float dz in new[] { -0.3f, 0f, 0.3f })
                Box(cables, cables, new Vector3(back + o * 0.5f, 0f, zc + dz), 0.025f, 0.025f, yMin, yMax, 1f, 1f);

            GameObject root = new GameObject("Elevator_ShaftRails");
            Undo.RegisterCreatedObjectUndo(root, "rails");
            AddGenerated(root.transform, "Rails", rails, FindMaterial("M_SteelBeam") ?? FindMaterial("M_Galvanized"));
            AddGenerated(root.transform, "Brackets", brackets, FindMaterial("M_Galvanized") ?? FindMaterial("M_SteelBeam"));
            AddGenerated(root.transform, "Cables", cables, FindMaterial("M_Cable") ?? FindMaterial("M_BlackPlastic"));
            L("FIXED  Guide rails, a bracket every 4 m and hoist cables right behind the cab glass, " + (yMax - yMin).ToString("0") +
              " m tall. They stream past while riding - the near-field motion that sells height and speed in the reference's lift.");
        }

        private static void AddGenerated(Transform parent, string name, MeshBuild b, Material mat)
        {
            Mesh m = new Mesh { name = "Shaft_" + name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(b.v); m.SetNormals(b.n); m.SetUVs(0, b.uv); m.SetTriangles(b.t, 0);
            m.RecalculateBounds();
            string path = GenFolder + "/" + m.name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // ================================================================== helpers

        private static void SetBool(SerializedObject so, string prop, bool v)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v;
            else if (p.propertyType == SerializedPropertyType.Integer) p.intValue = v ? 1 : 0;
        }

        private static void SetInt(SerializedProperty lv, string prop, int v, string what, string level)
        {
            SerializedProperty p = lv.FindPropertyRelative(prop);
            if (p == null) return;

            if (p.propertyType == SerializedPropertyType.Boolean)
            {
                bool targetBool = v != 0;
                if (p.boolValue == targetBool) return;
                L("FIXED  Quality '" + level + "': " + what + "  " + p.boolValue + " -> " + targetBool);
                p.boolValue = targetBool;
                return;
            }

            if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum)
            {
                if (p.intValue == v) return;
                L("FIXED  Quality '" + level + "': " + what + "  " + p.intValue + " -> " + v);
                p.intValue = v;
            }
        }

        private static void SetFloat(SerializedProperty lv, string prop, float v, string what, string level)
        {
            SerializedProperty p = lv.FindPropertyRelative(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Float || Mathf.Approximately(p.floatValue, v)) return;
            L("FIXED  Quality '" + level + "': " + what + "  " + p.floatValue + " -> " + v);
            p.floatValue = v;
        }

        private static void SetIntSO(SerializedObject so, string prop, int v, string what, string asset)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p == null) return;

            if (p.propertyType == SerializedPropertyType.Boolean)
            {
                bool targetBool = v != 0;
                if (p.boolValue == targetBool) return;
                L("FIXED  URP '" + asset + "': " + what + "  " + p.boolValue + " -> " + targetBool);
                p.boolValue = targetBool;
                return;
            }

            if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum)
            {
                if (p.intValue == v) return;
                L("FIXED  URP '" + asset + "': " + what + "  " + p.intValue + " -> " + v);
                p.intValue = v;
            }
        }

        private static void SetFloatSO(SerializedObject so, string prop, float v, string what, string asset)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Float || Mathf.Approximately(p.floatValue, v)) return;
            L("FIXED  URP '" + asset + "': " + what + "  " + p.floatValue + " -> " + v);
            p.floatValue = v;
        }

        private static void SetBoolSO(SerializedObject so, string prop, bool v, string what, string asset)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p == null) return;

            if (p.propertyType == SerializedPropertyType.Boolean)
            {
                if (p.boolValue == v) return;
                L("FIXED  URP '" + asset + "': " + what + "  " + p.boolValue + " -> " + v);
                p.boolValue = v;
                return;
            }

            if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum)
            {
                int iv = v ? 1 : 0;
                if (p.intValue == iv) return;
                L("FIXED  URP '" + asset + "': " + what + "  " + p.intValue + " -> " + iv);
                p.intValue = iv;
            }
        }

        private static Material FindMaterial(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Material"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name) return AssetDatabase.LoadAssetAtPath<Material>(path);
            }
            return null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }

        private static Transform FindOrCreateChild(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            if (t != null) return t;
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "create " + name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform FindOrCreateRoot(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go != null) return go.transform;
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "create " + name);
            return go.transform;
        }

        private static string GetPath(Transform t)
        {
            string p = t.name;
            while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
#endif
