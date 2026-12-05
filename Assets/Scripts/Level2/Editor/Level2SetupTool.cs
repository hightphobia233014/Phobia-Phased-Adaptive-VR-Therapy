#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FearExposure.Level1;

namespace FearExposure.Level2.Editor
{
    /// <summary>
    /// Idempotent, Undo-able Editor setup tool for Level-02 (Height_Phobia_Final_Environment).
    /// Applies every collider/static rule, creates missing Spec markers, configures Lift Shaft
    /// ropes/counterweight, sets up Tasks 1-3 + Shared Systems + Teleportation rules + VR UI
    /// + XROrigin standing height (1.72m) + Far Clip (3000m), and saves Level2SetupReport.txt.
    /// </summary>
    public static class Level2SetupTool
    {
        private const string Menu = "Level 2/";
        private const string ConfigAssetPath = "Assets/ScriptableObjects/HeightExposureConfig.asset";
        private const string ReportAssetPath = "Assets/Generated/Skyline/Level2SetupReport.txt";

        private static StringBuilder _log;
        private static int _undoGroup;

        [MenuItem(Menu + "0. Setup & Fix All (Colliders, Lift, Tasks 1-3, Rig, Birds, Wind, Lighting)", false, 0)]
        public static void RunAll()
        {
            Begin("Level 2: Setup & Fix All");

            HeightExposureConfig config = EnsureConfigAsset();
            FixPlayerRigAndCamera();
            GameObject envRoot = FindEnvironmentRoot();
            CleanupStaleLevel1Hierarchy(envRoot);
            if (envRoot != null)
            {
                ApplySpecCollidersAndStaticRules(envRoot);
                BuildSafetyStandingPlanes(envRoot);
                CheckCityLodAndCulling(envRoot);
            }
            EnsureSpecMarkers();
            Transform level2Root = WireLevel2Systems(config);
            WireLevel2ImmersionAndBirds(level2Root);
            ApplyLevel2LightingAndPostFX(true);
            EnsureEventSystem();
            EnsureBuildSettingsScenes();

            End(true);
        }

        [MenuItem(Menu + "1. Fix Player Height & Camera Far Clip (3000m)", false, 11)]
        public static void MenuFixPlayer()
        {
            Begin("Level 2: Player Height & Camera");
            FixPlayerRigAndCamera();
            End(false);
        }

        [MenuItem(Menu + "2. Apply Environment Colliders, Static Flags & Standing Planes", false, 12)]
        public static void MenuApplyColliders()
        {
            Begin("Level 2: Colliders & Static Rules");
            GameObject env = FindEnvironmentRoot();
            if (env != null)
            {
                ApplySpecCollidersAndStaticRules(env);
                BuildSafetyStandingPlanes(env);
                CheckCityLodAndCulling(env);
            }
            End(false);
        }

        [MenuItem(Menu + "3. Create Spec Markers & Wire [Level2] Systems", false, 13)]
        public static void MenuWireSystems()
        {
            Begin("Level 2: Markers & Systems");
            HeightExposureConfig config = EnsureConfigAsset();
            EnsureSpecMarkers();
            Transform root = WireLevel2Systems(config);
            WireLevel2ImmersionAndBirds(root);
            ApplyLevel2LightingAndPostFX(true);
            EnsureEventSystem();
            EnsureBuildSettingsScenes();
            End(true);
        }

        [MenuItem(Menu + "4. Birds, Wind Audio & Golden-Hour Lighting (Match Level 1)", false, 14)]
        public static void MenuImmersionGolden()
        {
            Begin("Level 2: Birds, Wind & Golden-Hour Lighting");
            Transform root = FindOrCreateRoot("[Level2]");
            WireLevel2ImmersionAndBirds(root);
            ApplyLevel2LightingAndPostFX(true);
            End(true);
        }

        [MenuItem(Menu + "4b. Lighting Only: Bright Day", false, 15)]
        public static void MenuLightingBrightDay()
        {
            Begin("Level 2: Bright Day Lighting");
            ApplyLevel2LightingAndPostFX(false);
            End(true);
        }

        [MenuItem(Menu + "5. Clean Hierarchy (Remove Stale Level-01 Leftovers)", false, 16)]
        public static void MenuCleanHierarchy()
        {
            Begin("Level 2: Clean Hierarchy");
            GameObject envRoot = FindEnvironmentRoot();
            CleanupStaleLevel1Hierarchy(envRoot);
            if (envRoot != null) BuildSafetyStandingPlanes(envRoot);
            End(true);
        }

        private static void Begin(string title)
        {
            _log = new StringBuilder();
            _log.AppendLine($"=== {title} ({DateTime.Now}) ===");
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(title);
            _undoGroup = Undo.GetCurrentGroup();
        }

        private static void End(bool markSceneDirty)
        {
            Undo.CollapseUndoOperations(_undoGroup);
            if (markSceneDirty)
                UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();

            EnsureFolder("Assets/Generated/Skyline");
            File.WriteAllText(ReportAssetPath, _log.ToString());
            AssetDatabase.Refresh();
            Debug.Log("[Level2SetupTool] Complete! Report saved to " + ReportAssetPath + "\n" + _log);
        }

        private static void L(string line) => _log.AppendLine(line);

        // ------------------------------------------------------------------ Config

        private static HeightExposureConfig EnsureConfigAsset()
        {
            EnsureFolder("Assets/ScriptableObjects");
            HeightExposureConfig cfg = AssetDatabase.LoadAssetAtPath<HeightExposureConfig>(ConfigAssetPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<HeightExposureConfig>();
                AssetDatabase.CreateAsset(cfg, ConfigAssetPath);
                AssetDatabase.SaveAssets();
                L("CREATED HeightExposureConfig at " + ConfigAssetPath);
            }
            else
            {
                L("OK      Found HeightExposureConfig at " + ConfigAssetPath);
            }
            return cfg;
        }

        // ------------------------------------------------------------------ Player & Camera

        private static void FixPlayerRigAndCamera()
        {
            L("\n--- PLAYER HEIGHT, COLLISIONS & CAMERA ---");
            PlayerRig rig = UnityEngine.Object.FindAnyObjectByType<PlayerRig>(FindObjectsInactive.Include);
            XROrigin xrOrigin = UnityEngine.Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);

            if (rig == null && xrOrigin != null)
            {
                rig = Undo.AddComponent<PlayerRig>(xrOrigin.gameObject);
                L("FIXED  Added PlayerRig component to " + xrOrigin.name);
            }
            if (rig == null)
            {
                L("ERROR  No PlayerRig / XROrigin found in scene.");
                return;
            }

            Transform root = xrOrigin != null ? xrOrigin.transform : rig.transform;

            foreach (XRBodyTransformer body in root.GetComponentsInChildren<XRBodyTransformer>(true))
            {
                SerializedObject bSo = new SerializedObject(body);
                SerializedProperty p = bSo.FindProperty("m_UseCharacterControllerIfExists");
                if (p != null && !p.boolValue)
                {
                    p.boolValue = true;
                    bSo.ApplyModifiedProperties();
                    L("FIXED  Enabled XRBodyTransformer.useCharacterControllerIfExists on " + body.name);
                }
            }

            CharacterController cc = root.GetComponent<CharacterController>();
            if (cc == null) cc = Undo.AddComponent<CharacterController>(root.gameObject);
            Undo.RecordObject(cc, "CharacterController");
            cc.height = Mathf.Max(cc.height, 1.78f);
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
            cc.radius = Mathf.Max(cc.radius, 0.20f);
            cc.stepOffset = Mathf.Clamp(cc.stepOffset, 0.25f, 0.35f);
            cc.skinWidth = 0.04f;
            L($"OK     CharacterController height={cc.height:F2}m, radius={cc.radius:F2}m, stepOffset={cc.stepOffset:F2}m");

            if (xrOrigin != null)
            {
                Undo.RecordObject(xrOrigin, "XROrigin height");
                xrOrigin.CameraYOffset = Mathf.Max(xrOrigin.CameraYOffset, 1.72f);

                // If XR Origin is still parked on Level 1's Floor 50 (Y ~ 200) or origin, park cleanly in Level 2 Ground Lobby facing lift.
                if (xrOrigin.transform.position.y > 10f || xrOrigin.transform.position.sqrMagnitude < 1f)
                {
                    Undo.RecordObject(xrOrigin.transform, "Spawn XR Origin at Lobby");
                    xrOrigin.transform.position = new Vector3(8.5f, 1.22f, 0f);
                    xrOrigin.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    L("FIXED  Moved XR Origin from stale start pose into Ground Lobby (8.5, 1.22, 0) facing the lift.");
                }

                if (xrOrigin.CameraFloorOffsetObject != null)
                {
                    Transform offsetT = xrOrigin.CameraFloorOffsetObject.transform;
                    Undo.RecordObject(offsetT, "Camera Offset Y");
                    Vector3 lp = offsetT.localPosition;
                    if (lp.y < 1.72f)
                    {
                        lp.y = 1.72f;
                        offsetT.localPosition = lp;
                    }
                }
                L($"OK     XROrigin.CameraYOffset = {xrOrigin.CameraYOffset:F2}m");
            }

            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                Undo.RecordObject(cam, "Camera Clip Planes");
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = Mathf.Max(cam.farClipPlane, 3000f);
                if (cam.GetComponent<GazeReticle>() == null)
                    Undo.AddComponent<GazeReticle>(cam.gameObject);
                L($"OK     Camera clip=[{cam.nearClipPlane:F2}, {cam.farClipPlane:F0}m] + GazeReticle attached.");
            }
        }

        // ------------------------------------------------------------------ Environment & Colliders

        private static GameObject FindEnvironmentRoot()
        {
            GameObject go = GameObject.Find("Height_Phobia_Final_Environment");
            if (go == null) go = GameObject.Find("Envirnment");
            if (go == null)
            {
                L("ERROR  Could not find 'Height_Phobia_Final_Environment' or 'Envirnment' in scene.");
                return null;
            }

            if (PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.IsAnyPrefabInstanceRoot(go))
            {
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                L("FIXED  Unpacked '" + go.name + "' prefab instance so colliders, static flags, and scripts attach cleanly.");
            }
            return go;
        }

        private static void ApplySpecCollidersAndStaticRules(GameObject envRoot)
        {
            L("\n--- ENVIRONMENT COLLIDER & STATIC RULES (SPEC 1 P.7-8) ---");
            TeleportationProvider tpProvider = UnityEngine.Object.FindAnyObjectByType<TeleportationProvider>(FindObjectsInactive.Include);
            InteractionLayerMask teleportMask = InteractionLayerMask.NameToLayer("Teleport") >= 0
                ? InteractionLayerMask.GetMask("Teleport")
                : (1 << 31);

            MeshFilter[] meshes = envRoot.GetComponentsInChildren<MeshFilter>(true);
            int paintStripped = 0, plankBoxes = 0, slatCount = 0, staticMeshes = 0, teleportDecks = 0;

            foreach (MeshFilter mf in meshes)
            {
                if (mf == null) continue;
                GameObject go = mf.gameObject;
                string n = go.name;

                // 1. *_Paint_* -> Static YES, NO collider (Decoration only)
                if (n.IndexOf("_Paint_", StringComparison.OrdinalIgnoreCase) >= 0 || n.Contains("StartMark") || n.Contains("EndMark") || n.Contains("LaunchEdgeMark") || n.EndsWith("_Text1") || n.EndsWith("_Text2") || n.Contains("SafetyLines"))
                {
                    Undo.RecordObject(go, "Paint Static");
                    go.isStatic = true;
                    RemoveAllColliders(go);
                    RemoveTeleportArea(go);
                    paintStripped++;
                    continue;
                }

                // 2. Planks & steel I-beam -> Non-Static, BoxCollider, Walkable, NO teleport
                if (n == "T1_C1_Plank_Wide" || n == "T1_C2_Plank_Narrow" || n == "T1_C3_SteelBeam")
                {
                    Undo.RecordObject(go, "Plank NonStatic");
                    go.isStatic = false;
                    if (TagExists("NarrowPath")) go.tag = "NarrowPath";
                    RemoveTeleportArea(go);
                    EnsureTightBoxCollider(go, mf.sharedMesh);
                    plankBoxes++;
                    continue;
                }

                // 3. Bridge slats (T2_Slat_*) -> Non-Static, BoxCollider + top trigger + kinematic Rigidbody
                if (n.StartsWith("T2_Slat_", StringComparison.Ordinal))
                {
                    Undo.RecordObject(go, "Bridge Slat");
                    go.isStatic = false;
                    RemoveTeleportArea(go);
                    EnsureTightBoxCollider(go, mf.sharedMesh);
                    Rigidbody rb = go.GetComponent<Rigidbody>();
                    if (rb == null) rb = Undo.AddComponent<Rigidbody>(go);
                    rb.isKinematic = true;
                    rb.useGravity = false;
                    if (go.GetComponent<CrumblingSlat>() == null) Undo.AddComponent<CrumblingSlat>(go);
                    slatCount++;
                    continue;
                }

                // 4. Trolley, handlebar, flag cloth -> Non-Static, no teleport, grab collider on bar/flag only
                if (n == "T3_Trolley" || n == "T3_Handlebar" || n == "T1_FinishFlag_Cloth" || n == "T1_FinishFlag_Pole")
                {
                    Undo.RecordObject(go, "Dynamic Grab Item");
                    go.isStatic = false;
                    RemoveTeleportArea(go);
                    if (n == "T3_Trolley" || n == "T1_FinishFlag_Cloth")
                    {
                        RemoveAllColliders(go);
                    }
                    continue;
                }

                // 5. Lift & car moving components -> Non-Static
                if (IsLiftDynamicObject(n))
                {
                    Undo.RecordObject(go, "Lift Dynamic");
                    go.isStatic = false;
                    RemoveTeleportArea(go);
                    if (n == "Lift_HoistRopes" || n == "Lift_Counterweight" || n == "Lift_CounterweightRopes" || n == "Elevator_CarLights")
                    {
                        RemoveAllColliders(go);
                    }
                    else
                    {
                        EnsureMeshCollider(go, mf.sharedMesh);
                    }
                    continue;
                }

                // 6. Step-over stairs -> Static YES, MeshCollider + gentle ramp helper
                if (n == "T1_CableTray_StepOver" || n == "T2_PipeRun_StepOver")
                {
                    Undo.RecordObject(go, "StepOver Static");
                    go.isStatic = true;
                    EnsureMeshCollider(go, mf.sharedMesh);
                    AddTeleportArea(go, tpProvider, teleportMask);
                    teleportDecks++;
                    staticMeshes++;
                    continue;
                }

                // 7. Distant/mid skyline background visual shells + foliage/vehicles/lights -> Static YES, skip heavy MeshCollider
                if (n.StartsWith("Bldg_Bg") || n.StartsWith("Bldg_Mid") || n.StartsWith("City_Distant") ||
                    n.StartsWith("City_Mid") || n.StartsWith("City_Vehicles") || n.Contains("Tree") ||
                    n.Contains("Light") || n.Contains("LightningRod") || n.Contains("FinishFlag_Pole"))
                {
                    Undo.RecordObject(go, "Background Static");
                    go.isStatic = true;
                    Renderer r = go.GetComponent<Renderer>();
                    if (r != null && (n.StartsWith("Bldg_Bg") || n.StartsWith("City_Distant")))
                    {
                        Undo.RecordObject(r, "Shadow Opt");
                        r.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    continue;
                }

                // 8. Everything else in environment -> Static YES, non-convex MeshCollider
                Undo.RecordObject(go, "Env Static MeshCollider");
                go.isStatic = true;
                EnsureMeshCollider(go, mf.sharedMesh);
                staticMeshes++;

                // 9. Safe walkable decks & platforms allow Teleportation
                if (IsTeleportDeck(n))
                {
                    AddTeleportArea(go, tpProvider, teleportMask);
                    teleportDecks++;
                }
            }

            // Ensure non-mesh collider-free grab on T1_FlagGrab / T3_Handlebar happens at runtime + clean report
            L($"OK     Paint/Decals stripped={paintStripped}, Plank BoxColliders={plankBoxes}, Bridge Slats={slatCount}, Static MeshColliders={staticMeshes}, Teleport Decks={teleportDecks}");
        }

        private static bool IsLiftDynamicObject(string n)
        {
            return n == "Elevator_CarShell" || n == "Elevator_CarLights" || n == "Elevator_CarButtonPanel" ||
                   n == "Elevator_CarDisplayBezel" || n == "Elevator_CarFloorGuide" ||
                   n.StartsWith("CarDoor_") || n.StartsWith("LandingDoor_") ||
                   n.StartsWith("CallButton_") || n.StartsWith("LiftButton_") ||
                   n == "Lift_HoistRopes" || n == "Lift_Counterweight" || n == "Lift_CounterweightRopes";
        }

        private static bool IsTeleportDeck(string n)
        {
            return n == "Roof_Surface" || n == "Roof_Gravel" || n == "T1_RoofWalkways" ||
                   n == "T1_Bldg_B2" || n == "T1_Bldg_B3" || n == "T1_Bldg_B4" ||
                   n == "T2_LandingDeck" || n == "T3_LaunchPlatform" || n == "T3_LandingDeck" ||
                   n == "Lobby_Floor" || n == "Entrance_Podium" || n == "F0_FloorSlab" ||
                   n == "F25_FloorSlab" || n == "F50_FloorSlab" || n == "F50_Terrace" || n == "F75_FloorSlab" ||
                   n == "City_Ground";
        }

        private static void EnsureMeshCollider(GameObject go, Mesh mesh)
        {
            foreach (Collider c in go.GetComponents<Collider>())
                if (!(c is MeshCollider)) Undo.DestroyObjectImmediate(c);

            MeshCollider mc = go.GetComponent<MeshCollider>();
            if (mc == null) mc = Undo.AddComponent<MeshCollider>(go);
            if (mesh != null && mc.sharedMesh != mesh) mc.sharedMesh = mesh;
            mc.convex = false;
        }

        private static void EnsureTightBoxCollider(GameObject go, Mesh mesh)
        {
            foreach (Collider c in go.GetComponents<Collider>())
                if (!(c is BoxCollider)) Undo.DestroyObjectImmediate(c);

            BoxCollider box = go.GetComponent<BoxCollider>();
            if (box == null) box = Undo.AddComponent<BoxCollider>(go);
            box.isTrigger = false;
            if (mesh != null)
            {
                box.center = mesh.bounds.center;
                Vector3 sz = mesh.bounds.size;
                sz.x = Mathf.Max(sz.x, 0.0001f);
                sz.y = Mathf.Max(sz.y, 0.0001f);
                sz.z = Mathf.Max(sz.z, 0.0001f);
                box.size = sz;
            }
        }

        private static void RemoveAllColliders(GameObject go)
        {
            foreach (Collider c in go.GetComponents<Collider>())
                Undo.DestroyObjectImmediate(c);
        }

        private static void AddTeleportArea(GameObject go, TeleportationProvider provider, InteractionLayerMask mask)
        {
            TeleportationArea ta = go.GetComponent<TeleportationArea>();
            if (ta == null) ta = Undo.AddComponent<TeleportationArea>(go);
            if (provider != null) ta.teleportationProvider = provider;
            ta.interactionLayers = mask;
        }

        private static void RemoveTeleportArea(GameObject go)
        {
            TeleportationArea ta = go.GetComponent<TeleportationArea>();
            if (ta != null) Undo.DestroyObjectImmediate(ta);
        }

        private static void CleanupStaleLevel1Hierarchy(GameObject envRoot)
        {
            L("\n--- HIERARCHY CLEANUP (REMOVE STALE LEVEL-01 LEFTOVERS) ---");
            int removed = 0;

            bool hasCityGround = envRoot != null && FindDeep(envRoot.transform, "City_Ground") != null;
            string[] staleNames = hasCityGround
                ? new[] { "Elevator_ShaftRails", "Teleport Area Setup", "[Level1]", "Plane", "Ground" }
                : new[] { "Elevator_ShaftRails", "Teleport Area Setup", "[Level1]" };

            foreach (string staleName in staleNames)
            {
                GameObject stale = GameObject.Find(staleName);
                if (stale == null) continue;
                // Only remove Plane / Ground at root (never anything inside Height_Phobia_Final_Environment)
                if (envRoot != null && stale.transform.IsChildOf(envRoot.transform)) continue;
                Undo.DestroyObjectImmediate(stale);
                removed++;
                L("REMOVED Stale object '" + staleName + "' (replaced by Height_Phobia_Final_Environment & [Level2]).");
            }

            if (removed == 0) L("OK     Hierarchy clean — no stale Level-01 leftovers found.");
        }

        private static void BuildSafetyStandingPlanes(GameObject envRoot)
        {
            L("\n--- THICK STANDING PLANES (ANTI-TUNNEL) ---");
            Transform parent = FindOrCreateRoot("[Collision_Level2]");

            string[] deckNames =
            {
                "Lobby_Floor", "Entrance_Podium", "F0_FloorSlab", "F25_FloorSlab", "F50_FloorSlab", "F50_Terrace", "F75_FloorSlab",
                "Roof_Surface", "T1_Bldg_B2", "T1_Bldg_B3", "T1_Bldg_B4",
                "T2_LandingDeck", "T3_LaunchPlatform", "T3_LandingDeck", "City_Ground"
            };

            int planes = 0;
            foreach (string dn in deckNames)
            {
                Transform target = FindDeep(envRoot.transform, dn);
                if (target == null) continue;
                Renderer r = target.GetComponent<Renderer>();
                if (r == null) continue;

                Bounds b = r.bounds;
                string planeName = "StandPlane_" + dn;
                Transform existing = parent.Find(planeName);
                GameObject pGo = existing != null ? existing.gameObject : new GameObject(planeName);
                if (existing == null)
                {
                    Undo.RegisterCreatedObjectUndo(pGo, "StandingPlane");
                    pGo.transform.SetParent(parent, false);
                }
                pGo.isStatic = true;

                float thickness = 0.6f;
                float surfaceTopY = dn.StartsWith("T1_Bldg_") ? 400.0f : b.max.y;
                if (dn == "F25_FloorSlab") surfaceTopY = 100.0f;
                else if (dn == "F50_FloorSlab" || dn == "F50_Terrace") surfaceTopY = 200.0f; // Terrace mesh includes 3.5m glass balustrade
                else if (dn == "F75_FloorSlab") surfaceTopY = 300.0f;
                else if (dn == "Roof_Surface" || dn == "T2_LandingDeck" || dn == "T3_LaunchPlatform") surfaceTopY = 400.0f;
                else if (dn == "T3_LandingDeck") surfaceTopY = 380.74f;

                pGo.transform.position = new Vector3(b.center.x, surfaceTopY - thickness * 0.5f, b.center.z);
                BoxCollider box = pGo.GetComponent<BoxCollider>();
                if (box == null) box = Undo.AddComponent<BoxCollider>(pGo);
                box.size = new Vector3(Mathf.Max(1f, b.size.x), thickness, Mathf.Max(1f, b.size.z));
                planes++;
            }

            // Moving floor plane parented under Elevator_CarShell so feet never tunnel inside rising cab
            Transform car = FindDeep(envRoot.transform, "Elevator_CarShell");
            if (car != null)
            {
                Transform cabFloor = car.Find("CabStandingFloor");
                GameObject cfGo = cabFloor != null ? cabFloor.gameObject : new GameObject("CabStandingFloor");
                if (cabFloor == null)
                {
                    Undo.RegisterCreatedObjectUndo(cfGo, "CabFloor");
                    cfGo.transform.SetParent(car, true);
                }
                Renderer cr = car.GetComponent<Renderer>();
                if (cr != null)
                {
                    Bounds cb = cr.bounds;
                    cfGo.transform.position = new Vector3(cb.center.x, cb.min.y - 0.14f, cb.center.z);
                    BoxCollider cBox = cfGo.GetComponent<BoxCollider>();
                    if (cBox == null) cBox = Undo.AddComponent<BoxCollider>(cfGo);
                    if (cBox == null) cBox = cfGo.AddComponent<BoxCollider>();
                    if (cBox != null) cBox.size = new Vector3(2.2f, 0.3f, 2.0f);
                }
            }

            int ramps = EnsureStepOverRamps(envRoot, parent);
            L($"OK     Created/synced {planes} thick anti-tunnel standing planes + {ramps} smooth step-over ramps.");
        }

        private static int EnsureStepOverRamps(GameObject envRoot, Transform parent)
        {
            string[] obstacles = { "T1_CableTray_StepOver", "T2_PipeRun_StepOver" };
            int created = 0;
            foreach (string obsName in obstacles)
            {
                Transform obs = FindDeep(envRoot.transform, obsName);
                if (obs == null) continue;
                Bounds b = BoundsOf(obs);
                float baseY = 400.0f;
                float height = Mathf.Clamp(b.max.y - baseY, 0.08f, 0.75f);
                if (b.max.y <= baseY + 0.04f || b.min.y > baseY + 1.2f) continue;

                // Walk direction is perpendicular to the obstacle's longer horizontal axis
                bool walkAlongZ = b.size.x >= b.size.z;
                Vector3 walkDir = walkAlongZ ? Vector3.forward : Vector3.right;
                float spanAcross = walkAlongZ ? b.size.z : b.size.x;
                float obstacleWidth = walkAlongZ ? b.size.x : b.size.z;

                float runLen = 0.85f;
                float slopeLen = Mathf.Sqrt(runLen * runLen + height * height);

                for (int side = -1; side <= 1; side += 2)
                {
                    string rampName = "StepOverRamp_" + obsName + (side < 0 ? "_Approach" : "_Exit");
                    Transform existing = parent.Find(rampName);
                    GameObject rGo = existing != null ? existing.gameObject : new GameObject(rampName);
                    if (existing == null)
                    {
                        Undo.RegisterCreatedObjectUndo(rGo, "StepOverRamp");
                        rGo.transform.SetParent(parent, false);
                    }
                    rGo.isStatic = true;

                    float halfEdge = spanAcross * 0.5f + runLen * 0.5f - 0.04f;
                    Vector3 center = new Vector3(b.center.x, baseY + height * 0.5f - 0.03f, b.center.z) + walkDir * (side * halfEdge);
                    Vector3 surfaceDir = (walkDir * runLen + Vector3.up * (side < 0 ? height : -height)).normalized;
                    rGo.transform.position = center;
                    rGo.transform.rotation = Quaternion.LookRotation(surfaceDir, Vector3.up);

                    BoxCollider rb = rGo.GetComponent<BoxCollider>();
                    if (rb == null) rb = Undo.AddComponent<BoxCollider>(rGo);
                    rb.isTrigger = false;
                    rb.size = new Vector3(Mathf.Max(1.2f, obstacleWidth), 0.08f, slopeLen);
                    created++;
                }
            }
            return created;
        }

        private static void CheckCityLodAndCulling(GameObject envRoot)
        {
            LODGroup[] lods = envRoot.GetComponentsInChildren<LODGroup>(true);
            int adjusted = 0;
            foreach (LODGroup lg in lods)
            {
                if (lg.name.StartsWith("Bldg_Near_") || lg.name.StartsWith("T1_Bldg_"))
                {
                    Undo.RecordObject(lg, "Keep near buildings visible");
                    lg.enabled = false;
                    adjusted++;
                }
            }
            if (adjusted > 0) L($"FIXED  Disabled aggressive LODGroup culling on {adjusted} nearby detailed buildings.");
        }

        // ------------------------------------------------------------------ Spec Markers

        private static void EnsureSpecMarkers()
        {
            L("\n--- TASK 1-3 SPEC MARKERS (EMPTY GAMEOBJECTS) ---");
            Transform root = FindOrCreateRoot("[Level2_Markers]");

            // Task 1 Markers (safely inset >= 2.2m away from building cliff edges)
            Transform t1C1 = GameObject.Find("T1_C1_Plank_Wide")?.transform;
            Transform t1C2 = GameObject.Find("T1_C2_Plank_Narrow")?.transform;
            Transform t1C3 = GameObject.Find("T1_C3_SteelBeam")?.transform;
            Transform t1Pole = GameObject.Find("T1_FinishFlag_Pole")?.transform;
            Transform t1B2 = GameObject.Find("T1_Bldg_B2")?.transform;
            Transform t1B3 = GameObject.Find("T1_Bldg_B3")?.transform;
            Transform t1B4 = GameObject.Find("T1_Bldg_B4")?.transform;

            Vector3 roofStartPos = new Vector3(7.8f, 400.04f, -0.5f);
            float startYaw = t1C1 != null ? YawToward(roofStartPos, BoundsOf(t1C1).center) : 180f;
            CreateMarker(root, "T1_Start", roofStartPos, startYaw);

            if (t1B2 != null)
            {
                Bounds b2 = BoundsOf(t1B2);
                Vector3 desired2 = t1C2 != null ? Vector3.Lerp(BoundsOf(t1C2).center, b2.center, 0.72f) : b2.center;
                Vector3 safe2 = InsetPoint(b2, desired2, 2.2f);
                safe2.y = 400.04f;
                float yaw2 = t1C2 != null ? YawToward(safe2, BoundsOf(t1C2).center) : 180f;
                CreateMarker(root, "T1_Checkpoint_B2", safe2, yaw2);
            }
            if (t1B3 != null)
            {
                Bounds b3 = BoundsOf(t1B3);
                Vector3 desired3 = t1C3 != null ? Vector3.Lerp(BoundsOf(t1C3).center, b3.center, 0.78f) : b3.center;
                Vector3 safe3 = InsetPoint(b3, desired3, 2.2f);
                safe3.y = 400.04f;
                float yaw3 = t1C3 != null ? YawToward(safe3, BoundsOf(t1C3).center) : 90f;
                CreateMarker(root, "T1_Checkpoint_B3", safe3, yaw3);
            }
            if (t1B4 != null)
            {
                Bounds b4 = BoundsOf(t1B4);
                CreateMarker(root, "T1_Finish_B4", new Vector3(b4.center.x, 400.04f, b4.center.z));
            }
            if (t1Pole != null)
            {
                Bounds fp = BoundsOf(t1Pole);
                CreateMarker(root, "T1_FlagGrab", new Vector3(fp.center.x, fp.min.y + 1.3f, fp.center.z));
            }

            // Task 2 Markers (T2_Start begins at red route/step-over start; T2_Respawn stays right before slats)
            Transform slatFirst = GameObject.Find("T2_Slat_001")?.transform;
            Transform slatLast = GameObject.Find("T2_Slat_199")?.transform;
            Transform t2Deck = GameObject.Find("T2_LandingDeck")?.transform;
            Transform t2StartMark = GameObject.Find("T2_StartMark")?.transform;

            Vector3 bridgeFwd = (slatFirst != null && slatLast != null)
                ? (BoundsOf(slatLast).center - BoundsOf(slatFirst).center).normalized
                : Vector3.forward;
            float bridgeYaw = Mathf.Atan2(bridgeFwd.x, bridgeFwd.z) * Mathf.Rad2Deg;

            if (slatFirst != null)
            {
                Vector3 firstC = BoundsOf(slatFirst).center;
                Vector3 markPos = t2StartMark != null ? BoundsOf(t2StartMark).center : (firstC - bridgeFwd * 1.4f);
                CreateMarker(root, "T2_Start", new Vector3(11.0f, 400.04f, 2.5f), bridgeYaw);
                CreateMarker(root, "T2_BridgeEntry", new Vector3(markPos.x, 400.04f, markPos.z), bridgeYaw);
                CreateMarker(root, "T2_Respawn", new Vector3(markPos.x - bridgeFwd.x * 1.8f, 400.04f, markPos.z - bridgeFwd.z * 1.8f), bridgeYaw);
            }
            if (t2Deck != null)
            {
                Bounds d2 = BoundsOf(t2Deck);
                CreateMarker(root, "T2_Finish", new Vector3(d2.center.x, 400.04f, d2.center.z));
            }

            // Task 3 Markers
            Transform t3Launch = GameObject.Find("T3_LaunchPlatform")?.transform;
            Transform t3Edge = GameObject.Find("T3_LaunchEdgeMark")?.transform;
            Transform t3Trolley = GameObject.Find("T3_Trolley")?.transform;
            Transform t3Brake = GameObject.Find("T3_SpringBrake")?.transform;
            Transform t3Deck = GameObject.Find("T3_LandingDeck")?.transform;
            Transform t3Cable = GameObject.Find("T3_ZiplineCable")?.transform;

            if (t3Launch != null)
            {
                Bounds lp = BoundsOf(t3Launch);
                Vector3 edgeC = t3Edge != null ? BoundsOf(t3Edge).center : lp.center;
                Vector3 backDir = (lp.center - edgeC); backDir.y = 0f;
                backDir = backDir.sqrMagnitude > 0.01f ? backDir.normalized : Vector3.back;
                CreateMarker(root, "T3_Start", new Vector3(edgeC.x + backDir.x * 2.5f, 400.04f, edgeC.z + backDir.z * 2.5f));
            }
            if (t3Trolley != null) CreateMarker(root, "T3_TrolleyStart", t3Trolley.position);
            if (t3Brake != null)
            {
                Bounds br = BoundsOf(t3Brake);
                CreateMarker(root, "T3_BrakeStart", new Vector3(br.center.x, br.center.y, br.center.z));
            }
            if (t3Deck != null)
            {
                Bounds dl = BoundsOf(t3Deck);
                CreateMarker(root, "T3_Finish", new Vector3(dl.center.x, 380.74f, dl.center.z));
            }
            if (t3Cable != null && t3Cable.GetComponent<MeshFilter>() != null && t3Cable.GetComponent<MeshFilter>().sharedMesh != null)
            {
                Mesh cm = t3Cable.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] verts = cm.vertices;
                Vector3 highPt = Vector3.zero; float highY = float.MinValue;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = t3Cable.TransformPoint(verts[i]);
                    if (wp.y > highY) { highY = wp.y; highPt = wp; }
                }
                Vector3 farPt = highPt; float farD2 = 0f;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = t3Cable.TransformPoint(verts[i]);
                    float d2 = (wp.x - highPt.x) * (wp.x - highPt.x) + (wp.z - highPt.z) * (wp.z - highPt.z);
                    if (d2 > farD2) { farD2 = d2; farPt = wp; }
                }
                Vector3 midPt = Vector3.Lerp(highPt, farPt, 0.5f);
                midPt.y = 403.9f - 19f * 0.5f - 30f * 0.25f;
                CreateMarker(root, "T3_CableAnchor_Start", highPt);
                CreateMarker(root, "T3_CableMid", midPt);
                CreateMarker(root, "T3_CableAnchor_End", farPt);
            }

            L("OK     Ensured all 16 Task 1-3 empty markers under [Level2_Markers].");
        }

        private static Transform CreateMarker(Transform parent, string markerName, Vector3 worldPos, float yawDegrees = 0f)
        {
            GameObject existing = GameObject.Find(markerName);
            Transform t = existing != null ? existing.transform : FindOrCreateChild(parent, markerName);
            Undo.RecordObject(t, "Place Marker");
            t.position = worldPos;
            t.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            return t;
        }

        private static float YawToward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude > 0.01f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : 0f;
        }

        private static Vector3 InsetPoint(Bounds b, Vector3 desired, float margin)
        {
            float mx = Mathf.Min(margin, b.extents.x * 0.45f);
            float mz = Mathf.Min(margin, b.extents.z * 0.45f);
            return new Vector3(
                Mathf.Clamp(desired.x, b.min.x + mx, b.max.x - mx),
                desired.y,
                Mathf.Clamp(desired.z, b.min.z + mz, b.max.z - mz));
        }

        // ------------------------------------------------------------------ Systems Wiring

        private static Transform WireLevel2Systems(HeightExposureConfig config)
        {
            L("\n--- WIRING [Level2] SYSTEMS & TASKS ---");

            // Disable legacy Level1Director & FallDeath if scene started from Level 1 template
            GameObject legacyL1 = GameObject.Find("[Level1]");
            if (legacyL1 != null)
            {
                foreach (Level1Director ld in legacyL1.GetComponentsInChildren<Level1Director>(true))
                {
                    Undo.RecordObject(ld, "Disable Legacy Director");
                    ld.enabled = false;
                }
                foreach (FallDeath fd in legacyL1.GetComponentsInChildren<FallDeath>(true))
                {
                    Undo.RecordObject(fd, "Disable Legacy FallDeath");
                    fd.enabled = false;
                }
                L("OK     Disabled legacy Level1Director & FallDeath so Level 2 sequence + SafetyHarness own gameplay.");
            }

            Transform root = FindOrCreateRoot("[Level2]");
            Level2Director dir = GetOrAdd<Level2Director>(root.gameObject);
            ElevatorShaftSync elev = GetOrAdd<ElevatorShaftSync>(FindOrCreateChild(root, "LiftShaftSystem").gameObject);
            Task1PlankMaze t1 = GetOrAdd<Task1PlankMaze>(FindOrCreateChild(root, "Task1_PlankMaze").gameObject);
            Task2CrumblingBridge t2 = GetOrAdd<Task2CrumblingBridge>(FindOrCreateChild(root, "Task2_CrumblingBridge").gameObject);
            Task3Zipline t3 = GetOrAdd<Task3Zipline>(FindOrCreateChild(root, "Task3_Zipline").gameObject);
            SafetyHarnessSystem harness = GetOrAdd<SafetyHarnessSystem>(FindOrCreateChild(root, "SafetyHarness").gameObject);
            SafeRoomButton safeBtn = GetOrAdd<SafeRoomButton>(FindOrCreateChild(root, "SafeRoomSystem").gameObject);
            TherapyAudioController audio = GetOrAdd<TherapyAudioController>(FindOrCreateChild(root, "TherapyAudio").gameObject);
            SessionDataLogger logger = GetOrAdd<SessionDataLogger>(root.gameObject);

            elev.ResolveSceneObjects();
            t1.ResolveSceneObjects();
            t2.ResolveSceneObjects();
            t2.CollectSlats();
            t3.ResolveSceneObjects();

            SetObjRef(dir, "config", config);
            SetObjRef(dir, "elevator", elev);
            SetObjRef(dir, "task1", t1);
            SetObjRef(dir, "task2", t2);
            SetObjRef(dir, "task3", t3);
            SetObjRef(t1, "config", config);
            SetObjRef(t2, "config", config);
            SetObjRef(t3, "config", config);
            SetObjRef(harness, "config", config);
            SetObjRef(audio, "config", config);

            L("OK     Wired Level2Director, ElevatorShaftSync, Task1PlankMaze, Task2CrumblingBridge, Task3Zipline, SafetyHarnessSystem, SafeRoomButton, TherapyAudioController, SessionDataLogger.");
            return root;
        }

        private static void WireLevel2ImmersionAndBirds(Transform level2Root)
        {
            L("\n--- BIRDS, LEVEL-1 WIND AUDIO & SKY DOME ---");
            if (level2Root == null) level2Root = FindOrCreateRoot("[Level2]");
            Transform immT = FindOrCreateChild(level2Root, "ImmersionAndBirds");

            ImmersionDirector imm = GetOrAdd<ImmersionDirector>(immT.gameObject);
            AudioClip windClip = null;
            foreach (string guid in AssetDatabase.FindAssets("wind t:AudioClip", new[] { "Assets/Audio" }))
            {
                windClip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (windClip != null) break;
            }

            Transform skyT = FindSkyTransform();
            AudioSource rumble = null;
            AudioSource ding = null;
            Transform liftT = level2Root.Find("LiftShaftSystem");
            if (liftT != null)
            {
                AudioSource[] srcs = liftT.GetComponents<AudioSource>();
                if (srcs.Length >= 1) rumble = srcs[0];
                if (srcs.Length >= 2) ding = srcs[1];
            }

            Undo.RecordObject(imm, "Configure ImmersionDirector");
            imm.EditorConfigure(rumble, ding, windClip, skyT);
            SerializedObject immSo = new SerializedObject(imm);
            var hbProp = immSo.FindProperty("heartbeatNearEdges");
            if (hbProp != null) hbProp.boolValue = false; // TherapyAudioController handles dynamic heartbeat in Level 2
            var gustHapticsProp = immSo.FindProperty("gustHaptics");
            if (gustHapticsProp != null) gustHapticsProp.boolValue = true;
            var hornsProp = immSo.FindProperty("distantHorns");
            if (hornsProp != null) hornsProp.boolValue = true;
            immSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(imm);

            BirdFlock flock = GetOrAdd<BirdFlock>(immT.gameObject);
            SerializedObject bfSo = new SerializedObject(flock);
            SetIntProp(bfSo, "birdCount", 18);
            SetVec2Prop(bfSo, "orbitRadius", new Vector2(45f, 220f));
            SetVec2Prop(bfSo, "orbitHeight", new Vector2(130f, 445f));
            var flyProp = bfSo.FindProperty("flyBys");
            if (flyProp != null) flyProp.boolValue = true;
            bfSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(flock);

            L("OK     Added ImmersionDirector (WindLow + WindHigh + gusts + city bed" +
              (windClip != null ? " + '" + windClip.name + "'" : "") +
              ") and BirdFlock (18 orbiting birds at 130-445m + close eagle fly-bys).");
        }

        private static Transform FindSkyTransform()
        {
            GameObject sky = GameObject.Find("SKY");
            if (sky != null) return sky.transform;
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                if (r.name.IndexOf("SKY", StringComparison.OrdinalIgnoreCase) >= 0 && r.bounds.size.x > 1000f)
                    return r.transform;
            }
            return null;
        }

        private static void ApplyLevel2LightingAndPostFX(bool golden)
        {
            L("\n--- LIGHTING, SKY & POST-PROCESSING ---");

            // 1. Clean up SKY sphere so it never casts giant shadows, blocks raycasts, or squashes child lights
            Transform skyT = FindSkyTransform();
            if (skyT != null)
            {
                Undo.RecordObject(skyT.gameObject, "Fix SKY");
                skyT.gameObject.layer = 0;
                if (skyT.localScale.sqrMagnitude < 1e-6f)
                    skyT.localScale = Vector3.one;
                Renderer skyR = skyT.GetComponent<Renderer>();
                if (skyR != null)
                {
                    Undo.RecordObject(skyR, "SKY Shadows Off");
                    skyR.shadowCastingMode = ShadowCastingMode.Off;
                    skyR.receiveShadows = false;
                }
                RemoveAllColliders(skyT.gameObject);
                L("FIXED  SKY dome: ShadowCastingMode.Off, Layer 0, colliders removed.");
            }

            // 2. Pick ONE primary sun light (prefer existing scene 'Directional Light'), unparent from SKY if needed, disable duplicate FBX sun
            Light[] allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            Light primarySun = null;
            foreach (Light lt in allLights)
            {
                if (lt.type != LightType.Directional) continue;
                if (lt.name == "Directional Light") { primarySun = lt; break; }
                if (primarySun == null) primarySun = lt;
            }
            if (primarySun == null && RenderSettings.sun != null) primarySun = RenderSettings.sun;

            int disabledExtras = 0;
            int bakedIndoorLights = 0;
            foreach (Light lt in allLights)
            {
                if (lt.type == LightType.Directional && lt != primarySun)
                {
                    if (lt.gameObject.activeSelf)
                    {
                        Undo.RecordObject(lt.gameObject, "Disable Duplicate Sun");
                        lt.gameObject.SetActive(false);
                        disabledExtras++;
                    }
                }
                else if (lt.type == LightType.Point || lt.type == LightType.Spot)
                {
                    // Prevent excessive Blender-imported wattage & realtime shadow cost on Quest
                    Undo.RecordObject(lt, "Optimize Indoor Light");
                    if (lt.intensity > 8f) lt.intensity = 3.5f;
                    if (lt.shadows != LightShadows.None && lt.lightmapBakeType == LightmapBakeType.Realtime)
                        lt.shadows = LightShadows.None;
                    bakedIndoorLights++;
                }
            }
            if (disabledExtras > 0) L($"FIXED  Disabled {disabledExtras} duplicate directional sun(s) (e.g. FBX DirectionalLight_Sun) so highlights never blow out.");
            if (bakedIndoorLights > 0) L($"OK     Normalized {bakedIndoorLights} indoor/spot lights for Quest 72 Hz comfort.");

            if (primarySun != null)
            {
                if (primarySun.transform.parent != null && (primarySun.transform.parent == skyT || primarySun.transform.parent.lossyScale.sqrMagnitude < 1e-6f))
                {
                    Undo.SetTransformParent(primarySun.transform, null, "Unparent Sun from SKY");
                    L("FIXED  Moved Directional Light out of SKY to scene root so rotation & shadows work cleanly.");
                }

                Undo.RecordObject(primarySun.gameObject, "Sun Layer & Active");
                primarySun.gameObject.SetActive(true);
                primarySun.gameObject.layer = 0;

                Undo.RecordObject(primarySun.transform, "Sun Rotation & Scale");
                primarySun.transform.localScale = Vector3.one;

                float elevation = golden ? 16f : 52f;
                float azimuth = golden ? -20f : 35f;
                Vector3 toSun = new Vector3(
                    Mathf.Cos(elevation * Mathf.Deg2Rad) * Mathf.Cos(azimuth * Mathf.Deg2Rad),
                    Mathf.Sin(elevation * Mathf.Deg2Rad),
                    Mathf.Cos(elevation * Mathf.Deg2Rad) * Mathf.Sin(azimuth * Mathf.Deg2Rad));
                primarySun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);

                Undo.RecordObject(primarySun, "Sun Settings");
                primarySun.color = golden ? new Color(1f, 0.8f, 0.6f) : new Color(1f, 0.96f, 0.9f);
                primarySun.intensity = golden ? 1.6f : 1.3f;
                primarySun.shadows = LightShadows.Soft;
                primarySun.shadowStrength = golden ? 0.85f : 0.7f;
                RenderSettings.sun = primarySun;
            }

            // 3. Ambient & Fog matching Level 1 golden hour / bright day
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = golden ? new Color(0.55f, 0.6f, 0.72f) : new Color(0.62f, 0.72f, 0.86f);
            RenderSettings.ambientEquatorColor = golden ? new Color(0.78f, 0.6f, 0.46f) : new Color(0.66f, 0.66f, 0.64f);
            RenderSettings.ambientGroundColor = golden ? new Color(0.24f, 0.19f, 0.15f) : new Color(0.28f, 0.27f, 0.25f);
            RenderSettings.ambientIntensity = 1f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = golden ? new Color(0.86f, 0.73f, 0.6f) : new Color(0.74f, 0.8f, 0.87f);
            RenderSettings.fogStartDistance = golden ? 280f : 350f;
            RenderSettings.fogEndDistance = 1450f;

            L(golden
                ? "OK     Applied Level 1 Golden-Hour lighting (16 deg sun, warm trilight ambient, atmospheric distance fog)."
                : "OK     Applied Level 1 Bright-Day lighting (52 deg sun, neutral trilight ambient, crisp haze).");

            // 4. Cinematic Post-FX + Vignette + PlatformPostFX + Main Camera renderPostProcessing
            EnsurePostFxVignette();
        }

        private static void EnsurePostFxVignette()
        {
            EnsureFolder("Assets/Generated/Skyline");
            string volPath = "Assets/Generated/Skyline/Level2Immersion_Volume.asset";
            VolumeProfile prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(volPath);
            if (prof == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(prof, volPath);

                Tonemapping tm = prof.Add<Tonemapping>(true);
                tm.mode.Override(TonemappingMode.ACES);

                ColorAdjustments ca = prof.Add<ColorAdjustments>(true);
                ca.postExposure.Override(0.12f);
                ca.contrast.Override(11f);
                ca.saturation.Override(7f);
                ca.colorFilter.Override(new Color(1f, 0.97f, 0.92f));

                Bloom bl = prof.Add<Bloom>(true);
                bl.threshold.Override(1.0f);
                bl.intensity.Override(0.32f);

                Vignette vig = prof.Add<Vignette>(true);
                vig.intensity.Override(0f);
                vig.smoothness.Override(0.45f);

                foreach (VolumeComponent c in prof.components) AssetDatabase.AddObjectToAsset(c, prof);
                EditorUtility.SetDirty(prof);
                AssetDatabase.SaveAssets();
            }

            Volume vol = UnityEngine.Object.FindAnyObjectByType<Volume>(FindObjectsInactive.Include);
            if (vol == null)
            {
                GameObject vGo = new GameObject("Global Volume");
                Undo.RegisterCreatedObjectUndo(vGo, "Global Volume");
                vol = Undo.AddComponent<Volume>(vGo);
            }
            Undo.RecordObject(vol, "Global Volume Profile");
            vol.isGlobal = true;
            vol.sharedProfile = prof;
            if (vol.GetComponent<PlatformPostFX>() == null) Undo.AddComponent<PlatformPostFX>(vol.gameObject);

            foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                UniversalAdditionalCameraData uac = cam.GetComponent<UniversalAdditionalCameraData>();
                if (uac != null && cam.CompareTag("MainCamera"))
                {
                    Undo.RecordObject(uac, "Enable Post Processing");
                    uac.renderPostProcessing = true;
                }
            }
            L("OK     Global Volume wired with ACES Tonemapping, ColorAdjustments, Bloom, comfort Vignette, and MainCamera PostProcessing.");
        }

        private static void SetIntProp(SerializedObject so, string prop, int val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null && (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum))
                p.intValue = val;
        }

        private static void SetVec2Prop(SerializedObject so, string prop, Vector2 val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null && p.propertyType == SerializedPropertyType.Vector2)
                p.vector2Value = val;
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = UnityEngine.Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (es == null)
            {
                GameObject go = new GameObject("EventSystem");
                Undo.RegisterCreatedObjectUndo(go, "EventSystem");
                es = Undo.AddComponent<EventSystem>(go);
            }
            if (es.GetComponent<XRUIInputModule>() == null)
            {
                Undo.AddComponent<XRUIInputModule>(es.gameObject);
                L("FIXED  Added XRUIInputModule to EventSystem for VR World-Space buttons & sliders.");
            }
        }

        private static void EnsureBuildSettingsScenes()
        {
            FearExposure.Level1.Editor.SkylineFixes.EnsureSceneList();
        }

        // ------------------------------------------------------------------ Helpers

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp == null) comp = Undo.AddComponent<T>(go);
            return comp;
        }

        private static void SetObjRef(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            if (target == null || value == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedProperties();
            }
        }

        private static Bounds BoundsOf(Transform t)
        {
            Renderer r = t.GetComponentInChildren<Renderer>(true);
            return r != null ? r.bounds : new Bounds(t.position, Vector3.one);
        }

        private static Transform FindOrCreateRoot(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go != null) return go.transform;
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go.transform;
        }

        private static Transform FindOrCreateChild(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            if (t != null) return t;
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform f = FindDeep(root.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        private static bool TagExists(string tagName)
        {
            string[] tags = UnityEditorInternal.InternalEditorUtility.tags;
            for (int i = 0; i < tags.Length; i++)
                if (tags[i] == tagName) return true;
            return false;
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
