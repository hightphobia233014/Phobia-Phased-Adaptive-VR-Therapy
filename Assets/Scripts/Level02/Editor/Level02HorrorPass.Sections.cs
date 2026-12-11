using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Content.Interaction;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02HorrorPass
    {
        private const string SciFi = "Assets/Sci-Fi Styled Modular Pack";

        // ================================================================== tutorial room (user's "Level 01" tutorial)

        private static void BuildTutorialDressing()
        {
            _log.AppendLine("\n--- tutorial dressing");
            Transform room = Need("BriefingRoom");
            Transform old = room.Find("Dressing");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            Transform dress = Make("Dressing", room, room.position, Quaternion.identity).transform;
            _scope = room;

            // textured sci-fi surfaces instead of flat colours (tiling per surface so panels keep their size)
            Material wallTex = AssetDatabase.LoadAssetAtPath<Material>(SciFi + "/Materials/comuter_wall.mat");
            Material floorTex = AssetDatabase.LoadAssetAtPath<Material>(SciFi + "/Materials/lattice floor.mat");
            Texture wallMain = MainTex(wallTex);
            Texture floorMain = MainTex(floorTex);
            _log.AppendLine("  wall texture " + (wallMain != null ? wallMain.name : "none") + ", floor texture " + (floorMain != null ? floorMain.name : "none"));
            Material floorM = Tiled("L2_TutFloorTex", floorTex, floorMain, new Color(0.55f, 0.6f, 0.65f), new Vector2(3f, 8f), 0.35f);
            Material wallLong = Tiled("L2_TutWallLongTex", wallTex, wallMain, new Color(1.7f, 1.75f, 1.85f), new Vector2(8f, 1.5f), 0.4f);
            Material wallShort = Tiled("L2_TutWallShortTex", wallTex, wallMain, new Color(1.7f, 1.75f, 1.85f), new Vector2(3f, 1.5f), 0.4f);
            Material ceil = Tiled("L2_TutCeilingTex", wallTex, wallMain, new Color(1.3f, 1.33f, 1.4f), new Vector2(3f, 8f), 0.3f);
            Material partition = Tiled("L2_TutPartitionTex", wallTex, wallMain, new Color(1.6f, 1.65f, 1.75f), new Vector2(1.25f, 1.5f), 0.4f);
            SetMat("Floor", floorM); SetMat("Vestibule_Floor", floorM);
            SetMat("WallLeft", wallLong); SetMat("WallRight", wallLong);
            SetMat("WallBack", wallShort); SetMat("WallFront_L", partition); SetMat("WallFront_R", partition); SetMat("WallFront_Top", partition);
            SetMat("Ceiling", ceil); SetMat("Vestibule_Ceiling", ceil);
            SetMat("Vestibule_L", partition); SetMat("Vestibule_R", partition);
            SetMat("Partition_L", partition); SetMat("Partition_R", partition); SetMat("Partition_Top", partition); SetMat("DuckBeam_Wall", wallShort);
            Material btn = LitMaterial("L2_TutButtonGlow", new Color(0.85f, 0.1f, 0.08f), 0.7f, null, null, new Color(1.6f, 0.15f, 0.1f));
            SetMat("PracticeButton", btn);
            Material plate = LitMaterial("L2_TutButtonPlate", new Color(0.18f, 0.2f, 0.23f), 0.8f, wallMain);
            SetMat("ButtonPlate", plate);

            // props along the walls (centre lane x -1.6..1.6 stays clear for the practice stations)
            float y = room.position.y;
            Prop(dress, "Decorative elements/cabinet", new Vector3(-2.55f, y, 77.2f), 90f, new Vector3(0.9f, 2.0f, 0.7f), true);
            Prop(dress, "Decorative elements/shelf", new Vector3(2.6f, y, 77.3f), 270f, new Vector3(1.1f, 1.9f, 0.5f), true);
            Prop(dress, "Decorative elements/computer_station", new Vector3(-2.5f, y, 73.2f), 90f, new Vector3(1.4f, 1.35f, 0.8f), true);
            Prop(dress, "Decorative elements/console_screen", new Vector3(2.6f, y, 73.3f), 270f, new Vector3(0.9f, 1.4f, 0.6f), true);
            Prop(dress, "Decorative elements/bulletin_board_big", new Vector3(-2.97f, 1.25f, 75.9f), 90f, new Vector3(1.3f, 0.9f, 0.06f), false);
            Prop(dress, "Decorative elements/console", new Vector3(2.55f, y, 70.0f), 270f, new Vector3(1.2f, 1.0f, 0.7f), true);
            Prop(dress, "Decorative elements/sign", new Vector3(0f, 2.75f, 62.08f), 0f, new Vector3(1.0f, 0.35f, 0.05f), false);
            Prop(dress, "Decorative elements/floor_corner_ornament_pipes", new Vector3(2.85f, y, 62.3f), 0f, new Vector3(0.35f, 0.5f, 0.35f), false);
            Prop(dress, "Decorative elements/floor_corner_ornament_pipes", new Vector3(-2.85f, y, 62.3f), 90f, new Vector3(0.35f, 0.5f, 0.35f), false);
            Prop(dress, "Decorative elements/floor_corner_ornament", new Vector3(2.85f, y, 77.85f), 270f, new Vector3(0.35f, 0.5f, 0.35f), false);
            Prop(dress, "Decorative elements/floor_corner_ornament", new Vector3(-2.85f, y, 77.85f), 180f, new Vector3(0.35f, 0.5f, 0.35f), false);
            foreach (float z in new[] { 75f, 69.5f, 64.5f })
                Prop(dress, "Lights/light_celing_1", new Vector3(0f, 2.97f, z), 0f, new Vector3(1.0f, 0.12f, 0.4f), false, true);
            // the practice table becomes a real desk
            Transform table = Find("Table");
            if (table != null)
            {
                Renderer tr0 = table.GetComponent<Renderer>();
                if (tr0 != null && !tr0.enabled) { Undo.RecordObject(tr0, "table"); tr0.enabled = true; }
                Bounds tb = RendererBounds(table.gameObject);
                GameObject desk = Prop(dress, "Decorative elements/Tables/desk_no_computer", new Vector3(tb.center.x, tb.min.y, tb.center.z), 90f, tb.size, false);
                if (desk != null) { Renderer tr = table.GetComponent<Renderer>(); if (tr != null) { Undo.RecordObject(tr, "table"); tr.enabled = false; } }
            }
            _scope = null;
            // the room has no baked light probes of its own: light it with its own lamps, not with borrowed probes
            int lit = 0;
            foreach (Renderer r in room.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
                Undo.RecordObject(r, "probe");
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                lit++;
            }
            foreach (Light l in room.GetComponentsInChildren<Light>(true))
            {
                if (!l.name.StartsWith("WarmLight")) continue;
                Undo.RecordObject(l, "lamp");
                l.intensity = 4.5f; l.range = 10f;
            }
            _log.AppendLine("  textured floor/walls/ceiling (sci-fi panels), " + dress.childCount + " props, " + lit + " renderers lit by the room lamps");
        }

        private static Texture MainTex(Material m)
        {
            if (m == null) return null;
            if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) return m.GetTexture("_BaseMap");
            if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) return m.GetTexture("_MainTex");
            return null;
        }

        private static Material Tiled(string name, Material src, Texture main, Color tint, Vector2 tiling, float smooth)
        {
            Material m = LitMaterial(name, tint, smooth, main);
            if (src != null)
            {
                if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null) { m.SetTexture("_BumpMap", src.GetTexture("_BumpMap")); m.EnableKeyword("_NORMALMAP"); }
            }
            // panels carry a soft glow of their own so the room never falls to black, whatever the lamps do
            if (main != null)
            {
                m.SetTexture("_EmissionMap", main);
                m.SetColor("_EmissionColor", tint * 0.3f);
                // URP realtime point lights are switched off in the project's Quest render config, so the room lights itself
                m.DisableKeyword("_METALLICSPECGLOSSMAP");
                if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            m.SetTextureScale("_BaseMap", tiling);
            m.SetTextureScale("_EmissionMap", tiling);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Transform _scope;

        /// <summary>Baked probes that ended up inside emissive lamps hold values up to ~100x the rest and tint whole
        /// rooms red/orange (the briefing room has no probes of its own and borrows them). Scale those down.</summary>
        private static void FixHotProbes()
        {
            LightProbes lp = LightmapSettings.lightProbes;
            if (lp == null) return;
            var sh = lp.bakedProbes;
            int fixedCount = 0;
            for (int i = 0; i < sh.Length; i++)
            {
                float m = Mathf.Max(sh[i][0, 0], Mathf.Max(sh[i][1, 0], sh[i][2, 0]));
                if (m <= 1.2f) continue;
                sh[i] *= 1.0f / m;
                fixedCount++;
            }
            if (fixedCount == 0) { _log.AppendLine("  light probes ok"); return; }
            Undo.RecordObject(lp, "probes");
            lp.bakedProbes = sh;
            EditorUtility.SetDirty(lp);
            AssetDatabase.SaveAssets();
            _log.AppendLine("  toned down " + fixedCount + " over-bright baked light probes (of " + sh.Length + ")");
        }

        private static void SetMat(string objName, Material m)
        {
            Transform t = null;
            if (_scope != null) foreach (Transform c in _scope.GetComponentsInChildren<Transform>(true)) if (c.name == objName) { t = c; break; }
            if (t == null) t = Find(objName);
            if (t == null || m == null) return;
            Renderer r = t.GetComponent<Renderer>();
            if (r == null) return;
            Undo.RecordObject(r, "mat");
            r.sharedMaterial = m;
        }

        /// <summary>Instantiate a Sci-Fi pack prefab, scaled to fit 'box' (w,h,d in its own facing), feet on 'floor'.</summary>
        private static GameObject Prop(Transform parent, string prefab, Vector3 floor, float yaw, Vector3 box, bool collider, bool hangFromTop = false)
        {
            GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(SciFi + "/Prefabs/" + prefab + ".prefab");
            if (p == null) { _log.AppendLine("  missing prefab " + prefab); return null; }
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(p, parent);
            Undo.RegisterCreatedObjectUndo(go, prefab);
            StripLightsAndStatic(go);
            RemoveColliders(go);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            Bounds b = RendererBounds(go);
            if (b.size.sqrMagnitude < 1e-6f) { _log.AppendLine("  empty prefab " + prefab); return go; }
            float s = Mathf.Min(box.x / Mathf.Max(0.01f, b.size.x), box.y / Mathf.Max(0.01f, b.size.y), box.z / Mathf.Max(0.01f, b.size.z));
            go.transform.localScale = Vector3.one * s;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            b = RendererBounds(go);
            Vector3 offset = new Vector3(floor.x - b.center.x, (hangFromTop ? floor.y - b.max.y : floor.y - b.min.y), floor.z - b.center.z);
            go.transform.position += offset;
            if (collider)
            {
                b = RendererBounds(go);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                Vector3 ls = go.transform.lossyScale;
                Vector3 local = Quaternion.Inverse(go.transform.rotation) * b.size;
                bc.size = new Vector3(Mathf.Abs(local.x) / ls.x, Mathf.Abs(local.y) / ls.y, Mathf.Abs(local.z) / ls.z);
            }
            return go;
        }

        // ================================================================== Section 1: wake-up, slow walk, blackouts

        private static void BuildSection1()
        {
            _log.AppendLine("\n--- S1 corridor");
            Transform g = Group("S1_Corridor");

            // wake-up blur volume (URP depth of field + vignette, only while waking)
            string profPath = GenDir + "/WakeUpBlur.asset";
            VolumeProfile prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profPath);
            if (prof == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(prof, profPath);
                DepthOfField dof = prof.Add<DepthOfField>(true);
                dof.mode.Override(DepthOfFieldMode.Gaussian);
                dof.gaussianStart.Override(0.05f);
                dof.gaussianEnd.Override(0.6f);
                dof.gaussianMaxRadius.Override(1.5f);
                Vignette v = prof.Add<Vignette>(true);
                v.intensity.Override(0.5f);
                v.smoothness.Override(0.65f);
                ColorAdjustments ca = prof.Add<ColorAdjustments>(true);
                ca.saturation.Override(-45f);
                ca.postExposure.Override(-0.4f);
                foreach (VolumeComponent c in prof.components) AssetDatabase.AddObjectToAsset(c, prof);
                EditorUtility.SetDirty(prof);
            }
            GameObject wake = Make("WakeUp", g, Vector3.zero, Quaternion.identity);
            Volume vol = wake.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 50f; vol.weight = 0f; vol.sharedProfile = prof;
            wake.AddComponent<WakeUpSequence>().EditorConfigure(vol);

            // blackouts: lights stutter, full dark, horror music, laugh, lights back
            Light[] s1Lights = LightsUnder("Env_S1_NarrowingCorridor");
            ZoneVolume z1 = Zone(g, "Blackout1_Zone", new Vector3(0f, 0f, -15f), new Vector3(4f, 2.6f, 1.5f));
            BlackoutEvent b1 = Make("Blackout1", g, new Vector3(0f, 1.5f, -15f), Quaternion.identity).AddComponent<BlackoutEvent>();
            b1.EditorConfigure(SectionId.NarrowingCorridor, z1, s1Lights, 5.5f, true, "Keep moving. Slowly.");
            ZoneVolume z2 = Zone(g, "Blackout2_Zone", new Vector3(0f, 0f, -33.5f), new Vector3(4f, 2.6f, 1.5f));
            BlackoutEvent b2 = Make("Blackout2", g, new Vector3(0f, 1.5f, -33.5f), Quaternion.identity).AddComponent<BlackoutEvent>();
            b2.EditorConfigure(SectionId.NarrowingCorridor, z2, s1Lights, 4f, true, "");
            _log.AppendLine("  wake-up volume, 2 blackouts (z -15, z -33.5) over " + s1Lights.Length + " lights; walk speed 55%");
        }

        private static Light[] LightsUnder(string root)
        {
            Transform t = Find(root);
            return t != null ? t.GetComponentsInChildren<Light>(true) : new Light[0];
        }

        // ================================================================== Section 2: lever, wandering man, laughs

        private static void BuildSection2(StalkerNPC npc)
        {
            _log.AppendLine("\n--- S2 tunnels");
            Transform g = Group("S2_Tunnels");

            // wander points: tunnel lamps' floor spots (links are tested for line of sight at runtime)
            var pts = new List<Transform>();
            Transform s2 = Need("Env_S2_TunnelNetwork");
            foreach (Light lt in s2.GetComponentsInChildren<Light>(true).OrderBy(x => x.name))
            {
                Transform l = lt.transform;
                if (!(l.name.StartsWith("L_Fill") || l.name.StartsWith("L_T") || l.name.StartsWith("L_Pump"))) continue;
                if (l.position.z > -48f || l.position.z < -92f) continue;
                Vector3 p = new Vector3(l.position.x, 0f, l.position.z);
                p.y = FloorAt(p, 0f);
                pts.Add(Point(g, "Wander_" + l.name, p));
            }
            var so = new SerializedObject(npc);
            so.FindProperty("waypoints").arraySize = pts.Count;
            for (int i = 0; i < pts.Count; i++) so.FindProperty("waypoints").GetArrayElementAtIndex(i).objectReferenceValue = pts[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            DisableFigure("Figure_S2_Apparition", "Figure_S2");
            _log.AppendLine("  NPC_S2 wander over " + pts.Count + " points (old primitive figure off)");

            // the bunker gate lever: grab and pull it down
            Transform box = Need("Bunker_ControlBox");
            Transform oldLever = Find("BunkerPullLever");
            if (oldLever != null) Undo.DestroyObjectImmediate(oldLever.gameObject);
            Transform leverMesh = Find("Bunker_Lever");
            // pivot just in front of the box's face (the player stands on the +z side); up = off, pulled down toward the player = on
            Bounds bb = RendererBounds(box.gameObject);
            Vector3 pivot = new Vector3(box.position.x, bb.center.y - 0.08f, bb.max.z + 0.035f);
            GameObject lb = Make("BunkerPullLever", box.parent, pivot, Quaternion.identity);
            GameObject handle = Make("Handle", lb.transform, lb.transform.position, Quaternion.Euler(5f, 0f, 0f));
            Material red = LitMaterial("L2_LeverGrip", new Color(0.75f, 0.08f, 0.05f), 0.6f, null, null, new Color(0.35f, 0.02f, 0.01f));
            Transform steelT = Find("Bunker_Frame");
            Renderer steelR = steelT != null ? steelT.GetComponent<Renderer>() : null;
            Material steel = steelR != null ? steelR.sharedMaterial : null;
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Undo.RegisterCreatedObjectUndo(shaft, "shaft");
            shaft.name = "Lever_Shaft";
            Object.DestroyImmediate(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(handle.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            shaft.transform.localScale = new Vector3(0.025f, 0.14f, 0.025f);
            Renderer sr = shaft.GetComponent<Renderer>();
            if (steel != null) sr.sharedMaterial = steel; else sr.sharedMaterial = LitMaterial("L2_LeverSteel", new Color(0.35f, 0.35f, 0.37f), 0.6f);
            GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Undo.RegisterCreatedObjectUndo(grip, "grip");
            grip.name = "Lever_Grip";
            grip.transform.SetParent(handle.transform, false);
            grip.transform.localPosition = new Vector3(0f, 0.29f, 0f);
            grip.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            grip.transform.localScale = new Vector3(0.05f, 0.08f, 0.05f);
            grip.GetComponent<Renderer>().sharedMaterial = red;
            Object.DestroyImmediate(grip.GetComponent<Collider>());
            BoxCollider gc = grip.AddComponent<BoxCollider>();
            gc.size = new Vector3(2.2f, 2.6f, 2.2f);
            if (leverMesh != null) { Undo.RecordObject(leverMesh.gameObject, "old lever"); leverMesh.gameObject.SetActive(false); }
            lb.SetActive(false);
            XRLever lever = lb.AddComponent<XRLever>();
            var lso = new SerializedObject(lever);
            lso.FindProperty("m_Handle").objectReferenceValue = handle.transform;
            lso.FindProperty("m_MinAngle").floatValue = 5f;
            lso.FindProperty("m_MaxAngle").floatValue = 80f;
            lso.FindProperty("m_Value").boolValue = false;
            lso.FindProperty("m_LockToValue").boolValue = false;
            lso.ApplyModifiedPropertiesWithoutUndo();
            lb.SetActive(true);
            BunkerGate gate = box.GetComponent<BunkerGate>();
            if (gate != null) { Undo.RecordObject(gate, "gate"); gate.EditorSetPullLever(lever); EditorUtility.SetDirty(gate); }
            WorldButton wb = box.GetComponent<WorldButton>();
            if (wb != null) { Undo.RecordObject(wb, "btn"); wb.enabled = false; }
            var simple = box.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
            if (simple != null) { Undo.RecordObject(simple, "simple"); simple.enabled = false; }
            SetLabel("GateLabel", "BUNKER GATE\n<size=70%>Grab the RED lever and PULL it DOWN\n(needs all 5 batteries)</size>");
            _log.AppendLine("  BunkerPullLever (XRLever, pull down) replaces the press button");
        }

        private static void SetLabel(string canvasName, string text)
        {
            Transform t = Find(canvasName);
            if (t == null) return;
            TMP_Text tx = t.GetComponentInChildren<TMP_Text>(true);
            if (tx == null) return;
            Undo.RecordObject(tx, "label");
            tx.text = text;
            EditorUtility.SetDirty(tx);
        }

        private static void DisableFigure(string apparition, string figureRoot)
        {
            Transform a = Find(apparition);
            if (a != null)
            {
                FigureApparition fa = a.GetComponent<FigureApparition>();
                if (fa != null) { Undo.RecordObject(fa, "fig"); fa.enabled = false; }
            }
            Transform f = Find(figureRoot);
            if (f != null) { Undo.RecordObject(f.gameObject, "fig"); f.gameObject.SetActive(false); }
        }

        // ================================================================== Section 3: computer, generator run, doors behind

        private static void BuildSection3(StalkerNPC npc)
        {
            _log.AppendLine("\n--- S3 bunker");
            Transform g = Group("S3_Bunker");
            DisableFigure("Figure_S3_Apparition", "Figure_S3");

            // he bursts out by the generator when the player walks in, runs behind it and is gone
            ZoneVolume trig = Need("Figure_S3_Trigger").GetComponent<ZoneVolume>();
            Transform[] run1 = { Point(g, "Run1_0", new Vector3(-9.9f, 0f, -115.6f)), Point(g, "Run1_1", new Vector3(-9.95f, 0f, -118.2f)), Point(g, "Run1_2", new Vector3(-10.0f, 0f, -121.0f)) };
            Make("GenRoomRun", g, run1[0].position, Quaternion.identity).AddComponent<NpcRunTrigger>().EditorConfigure(SectionId.Bunker, npc, trig, run1, 0.4f);
            // ... and again when the generator starts: across the back of the room, laughing
            Transform[] run2 = { Point(g, "Run2_0", new Vector3(-6.2f, 0f, -121.6f)), Point(g, "Run2_1", new Vector3(-8.0f, 0f, -121.3f)), Point(g, "Run2_2", new Vector3(-10.1f, 0f, -120.6f)) };
            NpcRunTrigger gen = Make("GeneratorStartRun", g, run2[0].position, Quaternion.identity).AddComponent<NpcRunTrigger>();
            gen.EditorConfigure(SectionId.Bunker, npc, null, run2, 1.2f);
            Transform bayT = Find("Gen_BatteryBay");
            GeneratorBay bay = bayT != null ? bayT.GetComponent<GeneratorBay>() : null;
            if (bay != null)
            {
                Undo.RecordObject(bay, "bay");
                for (int i = bay.onGeneratorStarted.GetPersistentEventCount() - 1; i >= 0; i--)
                    if (bay.onGeneratorStarted.GetPersistentMethodName(i) == "Fire") UnityEventTools.RemovePersistentListener(bay.onGeneratorStarted, i);
                UnityEventTools.AddPersistentListener(bay.onGeneratorStarted, gen.Fire);
                EditorUtility.SetDirty(bay);
            }
            _log.AppendLine("  NPC_S3: run on entering the generator room + run when the generator starts" + (bay == null ? " (GeneratorBay NOT found)" : ""));

            // the bunker door shuts behind the player once inside Section 3
            Transform doorPivot = Find("Bunker_DoorPivot");
            if (doorPivot != null)
            {
                Transform plane = Point(g, "BunkerDoorBehind", new Vector3(7.5f, 0f, -91.1f), 180f);
                Make("CloseBunkerDoor", g, plane.position, Quaternion.identity).AddComponent<CloseBehind>()
                    .EditorConfigure(SectionId.Bunker, null, doorPivot.GetComponent<HingedDoor>(), plane, "The bunker door slammed shut behind you.");
            }
            // the computer: a monitor on the keypad terminal that mirrors the console (code, colour order, attempts)
            BuildComputer(g);
        }

        private static void BuildComputer(Transform g)
        {
            Transform housing = Find("KeypadHousing");
            ControlRoomPuzzle puzzle = Object.FindObjectsByType<ControlRoomPuzzle>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (housing == null || puzzle == null) { _log.AppendLine("  WARNING: keypad / puzzle not found, no computer"); return; }
            Vector3 face = Vector3.forward;                    // the keypad faces the room (+z)
            Transform mon = Make("ComputerMonitor", g, housing.position + Vector3.up * 0.62f + face * 0.02f, Quaternion.Euler(-8f, 0f, 0f)).transform;
            Material frameM = LitMaterial("L2_MonitorFrame", new Color(0.12f, 0.13f, 0.14f), 0.75f);
            Material glass = LitMaterial("L2_MonitorGlass", new Color(0.01f, 0.03f, 0.03f), 0.95f, null, null, new Color(0.02f, 0.08f, 0.07f));
            Cube(mon, "Frame", new Vector3(0f, 0f, -0.03f), new Vector3(0.78f, 0.52f, 0.05f), frameM);
            Cube(mon, "Glass", new Vector3(0f, 0f, -0.002f), new Vector3(0.72f, 0.46f, 0.005f), glass);
            Cube(mon, "Stand", new Vector3(0f, -0.3f, -0.05f), new Vector3(0.06f, 0.12f, 0.04f), frameM);
            // computer tower / desk beside the terminal
            Prop(g, "Decorative elements/computer_station", new Vector3(housing.position.x + 1.45f, FloorAt(housing.position, 0f), housing.position.z + 0.15f), 180f, new Vector3(1.4f, 1.3f, 0.75f), true);

            GameObject cv = new GameObject("MonitorScreen", typeof(RectTransform), typeof(Canvas));
            Undo.RegisterCreatedObjectUndo(cv, "screen");
            cv.transform.SetParent(mon, false);
            cv.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            cv.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            RectTransform rt = (RectTransform)cv.transform;
            rt.sizeDelta = new Vector2(700f, 440f);
            cv.transform.localScale = Vector3.one * 0.001f;
            // canvases face -z by default; the monitor faces +z, so turn it round
            cv.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            TextMeshProUGUI t = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            Undo.RegisterCreatedObjectUndo(t.gameObject, "text");
            t.transform.SetParent(cv.transform, false);
            t.rectTransform.sizeDelta = new Vector2(660f, 410f);
            t.text = "NO POWER\nINSERT FUSE";
            t.fontSize = 40f; t.alignment = TextAlignmentOptions.Center; t.color = new Color(0.4f, 1f, 0.75f);
            t.enableWordWrapping = true; t.richText = true; t.raycastTarget = false;
            Undo.RecordObject(puzzle, "mirror");
            puzzle.EditorSetMirrors(new TMP_Text[] { t });
            EditorUtility.SetDirty(puzzle);
            _log.AppendLine("  computer monitor on the keypad terminal + computer station; screens show colour-coded order and attempts left");
        }

        private static GameObject Cube(Transform parent, string name, Vector3 local, Vector3 size, Material m)
        {
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(c, name);
            c.name = name;
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(parent, false);
            c.transform.localPosition = local;
            c.transform.localScale = size;
            c.GetComponent<Renderer>().sharedMaterial = m;
            return c;
        }
    }
}
