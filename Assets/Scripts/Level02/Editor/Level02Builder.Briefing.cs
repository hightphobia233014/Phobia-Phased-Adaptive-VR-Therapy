using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02Builder
    {
        // ================================================================== Briefing room (greeting + controls practice)
        //
        // A bright, warm 6 x 16 m room away from the level (Blender (0,-70,0), Unity (0,0,70)), walked from back to front:
        //   A  spawn, CONTROLS board, glowing ring (walk), LOOK HERE sign on the back wall (turn)
        //   B  yellow beam at 1.25 m (duck), then a 1.0 x 0.95 m tunnel through a partition (crawl)
        //   C  flashlight mark in the left corner, battery on a table (grab), green button (press), exit door to Section 1
        // Room-local axes: x right, y up, z forward (room.forward = Face(0,1)).
        // Beam and tunnel roof have no colliders, like the crawl ceilings in the level: the CrouchZones lower the view,
        // so nobody can get stuck. Floor, walls, partition sides, table and the closed door all collide.

        [MenuItem("Level 02/Add Briefing Room + Morning Sky (keeps lighting)", priority = 3)]
        public static void AddBriefingFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AddBriefingAndSky();
            EditorUtility.DisplayDialog("Level02", "Briefing room and morning sky added. Details: Logs/Level02Briefing.log", "OK");
        }

        /// <summary>
        /// Adds (or replaces) the briefing room and sets the morning sky in the existing Level02 scene, without
        /// rebuilding the sections, so baked lighting and any hand edits stay as they are.
        /// </summary>
        public static void AddBriefingAndSky()
        {
            Log = new StringBuilder();
            Log.AppendLine("=== Level02 briefing room + sky " + DateTime.Now + " ===");
            Scene s = SceneManager.GetSceneByPath(ScenePath);
            bool opened = false;
            if (!s.IsValid() || !s.isLoaded)
            {
                s = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            Scene prev = SceneManager.GetActiveScene();
            try
            {
                if (!opened && s.isDirty)
                {
                    Log.AppendLine("SKIPPED: Level02 is open with unsaved changes. Save it, then run Level 02 > Add Briefing Room again.");
                    return;
                }
                SceneManager.SetActiveScene(s);
                ConfinedDirector director = FindIn<ConfinedDirector>(s);
                if (director == null) { Log.AppendLine("ERROR: no ConfinedDirector in Level02."); return; }

                BuildContext ctx = new BuildContext();
                ctx.levelRoot = director.gameObject;
                ctx.hintMat = SimpleMat("L2_HintGlow", new Color(1f, 0.75f, 0.25f), true);
                ctx.panelMat = SimpleMat("L2_DarkPanel", new Color(0.08f, 0.085f, 0.09f), false);
                ctx.batteryMat = SimpleMat("L2_BatteryCell", new Color(0.95f, 0.7f, 0.1f), false, 1.2f);
                ctx.safeFloorMat = SimpleMat("L2_SafeRoomFloor", new Color(0.55f, 0.47f, 0.38f), false);
                ctx.safeWallMat = SimpleMat("L2_SafeRoomWall", new Color(0.86f, 0.82f, 0.74f), false);
                ctx.bank = AssetDatabase.LoadAssetAtPath<ConfinedAudioBank>(AudioDir + "/ConfinedAudioBank.asset");
                ctx.dialog = FindIn<ConfinedDialog>(s);
                ctx.hud = FindIn<ConfinedWristHud>(s);
                ctx.instructions = new InstructionPanelRefs { panel = FindIn<InstructionPanel>(s) };
                PlayerRig rig = FindIn<PlayerRig>(s);
                ctx.leftHand = rig != null ? rig.LeftHand : null;
                if (ctx.dialog == null || ctx.instructions.panel == null) Log.AppendLine("WARNING: dialog or instruction panel not found.");

                Transform old = director.transform.Find("BriefingRoom");
                if (old != null) { UnityEngine.Object.DestroyImmediate(old.gameObject); Log.AppendLine("Replaced the old briefing room."); }
                BuildBriefingRoom(ctx, director);
                RenderSettings.skybox = SkyMaterial();
                VRThemeTools.ThemeScene(s);

                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
                Log.AppendLine("Saved " + ScenePath);
            }
            catch (Exception e)
            {
                Log.AppendLine("FAILED: " + e);
                Debug.LogException(e);
            }
            finally
            {
                if (prev.IsValid() && prev.isLoaded) SceneManager.SetActiveScene(prev);
                if (opened && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(s, true);
                File.WriteAllText("Logs/Level02Briefing.log", Log.ToString());
                Debug.Log("[Level02Builder] " + Log);
            }
        }

        private static T FindIn<T>(Scene s) where T : Component
        {
            foreach (GameObject root in s.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        private static void BuildBriefingRoom(BuildContext ctx, ConfinedDirector director)
        {
            Vector3 c = U(0f, -70f, 0f);
            Transform room = Make("BriefingRoom", ctx.levelRoot.transform, c, Face(0f, 1f)).transform;
            Quaternion r = room.rotation;
            Func<float, float, float, Vector3> P = (x, y, z) => room.TransformPoint(new Vector3(x, y, z));

            Material floorM = ctx.safeFloorMat, wallM = ctx.safeWallMat;
            Material beamM = SimpleMat("L2_TutBeam", new Color(1f, 0.78f, 0.1f), false, 0.25f);
            Material ringM = SimpleMat("L2_TutRing", new Color(0.3f, 0.9f, 1f), true);
            Material darkM = SimpleMat("L2_TutDarkCorner", new Color(0.05f, 0.05f, 0.06f), false);
            Material markM = SimpleMat("L2_TutTarget", new Color(0.55f, 0.4f, 0.15f), false, 0.4f);
            Material doorM = SimpleMat("L2_TutDoor", new Color(0.32f, 0.36f, 0.33f), false);
            Material tableM = SimpleMat("L2_TutTable", new Color(0.36f, 0.26f, 0.18f), false);
            Material greenM = SimpleMat("L2_TutButton", GreenC, false, 0.6f);

            // ---- shell (6 m wide, 16 m long, 3 m high)
            Prim(PrimitiveType.Cube, "Floor", room, P(0f, -0.05f, 0f), r, new Vector3(6f, 0.1f, 16f), floorM, true);
            Prim(PrimitiveType.Cube, "Ceiling", room, P(0f, 3.05f, 0f), r, new Vector3(6f, 0.1f, 16f), wallM, true);
            Prim(PrimitiveType.Cube, "WallLeft", room, P(-3.05f, 1.5f, 0f), r, new Vector3(0.1f, 3f, 16f), wallM, true);
            Prim(PrimitiveType.Cube, "WallRight", room, P(3.05f, 1.5f, 0f), r, new Vector3(0.1f, 3f, 16f), wallM, true);
            Prim(PrimitiveType.Cube, "WallBack", room, P(0f, 1.5f, -8.05f), r, new Vector3(6f, 3f, 0.1f), wallM, true);
            // front wall with a 1.3 x 2.2 m doorway
            Prim(PrimitiveType.Cube, "WallFront_L", room, P(-1.825f, 1.5f, 8.05f), r, new Vector3(2.35f, 3f, 0.1f), wallM, true);
            Prim(PrimitiveType.Cube, "WallFront_R", room, P(1.825f, 1.5f, 8.05f), r, new Vector3(2.35f, 3f, 0.1f), wallM, true);
            Prim(PrimitiveType.Cube, "WallFront_Top", room, P(0f, 2.6f, 8.05f), r, new Vector3(1.3f, 0.8f, 0.1f), wallM, true);
            // vestibule behind the door (the exit zone lives here)
            Prim(PrimitiveType.Cube, "Vestibule_Floor", room, P(0f, -0.05f, 9f), r, new Vector3(1.6f, 0.1f, 1.8f), floorM, true);
            Prim(PrimitiveType.Cube, "Vestibule_Ceiling", room, P(0f, 2.25f, 9f), r, new Vector3(1.6f, 0.1f, 1.8f), wallM, true);
            Prim(PrimitiveType.Cube, "Vestibule_L", room, P(-0.8f, 1.1f, 9f), r, new Vector3(0.1f, 2.2f, 1.8f), wallM, true);
            Prim(PrimitiveType.Cube, "Vestibule_R", room, P(0.8f, 1.1f, 9f), r, new Vector3(0.1f, 2.2f, 1.8f), wallM, true);
            Prim(PrimitiveType.Cube, "Vestibule_End", room, P(0f, 1.1f, 9.95f), r, new Vector3(1.6f, 2.2f, 0.1f), darkM, true);

            // ---- lights (realtime, no shadows; the bake tool leaves lights outside the sections alone)
            float[] lz = { -5f, 0.5f, 5.5f };
            for (int i = 0; i < lz.Length; i++)
            {
                GameObject lg = Make("WarmLight_" + (i + 1), room, P(0f, 2.75f, lz[i]), Quaternion.identity);
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.range = 8.5f; l.intensity = 1.5f; l.color = new Color(1f, 0.88f, 0.72f);
                l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Realtime;
                Prim(PrimitiveType.Cube, "Fixture", lg.transform, P(0f, 2.98f, lz[i]), r, new Vector3(0.9f, 0.04f, 0.25f),
                    SimpleMat("L2_TutFixture", new Color(1f, 0.95f, 0.85f), true), false);
            }

            // ---- A: spawn, controls board, walk ring, turn sign
            Transform spawn = Make("TutorialSpawn", room, P(0f, 0f, -6f), r).transform;
            Label(room, "Sign_Welcome", P(0f, 2.55f, -1.07f), r, "BRIEFING ROOM  -  PRACTISE HERE, THEN TAKE THE DOOR AT THE END", 2.6f, 0.16f);
            ControlsBoard(room, P(-2.98f, 1.55f, -5.2f), r * Quaternion.Euler(0f, -90f, 0f));

            GameObject ring = Prim(PrimitiveType.Cylinder, "WalkRing", room, P(0f, 0.012f, -3.4f), r, new Vector3(1.1f, 0.01f, 1.1f), ringM, false);
            Prim(PrimitiveType.Cylinder, "WalkRing_Inner", ring.transform, P(0f, 0.016f, -3.4f), r, new Vector3(0.8f, 0.01f, 0.8f), floorM, false);
            ZoneVolume moveZone = TutZone(room, "Zone_Walk", P(0f, 1f, -3.4f), r, new Vector3(1.2f, 2f, 1.2f));

            Transform turnSign = Make("TurnTarget", room, P(0f, 1.6f, -7.98f), r).transform;
            Label(turnSign, "Sign_LookHere", P(0f, 1.6f, -7.98f), r * Quaternion.Euler(0f, 180f, 0f), "LOOK HERE", 1.0f, 0.3f);

            // ---- B: duck beam
            Prim(PrimitiveType.Cube, "DuckBeam", room, P(0f, 1.35f, -1f), r, new Vector3(6f, 0.2f, 0.25f), beamM, false);
            Prim(PrimitiveType.Cube, "DuckBeam_Wall", room, P(0f, 2.225f, -1f), r, new Vector3(6f, 1.55f, 0.12f), wallM, false);
            Label(room, "Sign_Duck", P(0f, 1.75f, -1.14f), r, "DUCK UNDER", 0.9f, 0.18f);
            TutCrouch(room, "Crouch_Beam", TightSpaceKind.Crouch, P(0f, 0.75f, -1f), r, new Vector3(6f, 1.5f, 1.6f), 1.0f, 0.8f, 0.3f);
            ZoneVolume duckZone = TutZone(room, "Zone_Duck", P(0f, 1f, 0.3f), r, new Vector3(6f, 2f, 0.8f));

            // ---- B: crawl tunnel through a partition (z 1.0 .. 3.4)
            Prim(PrimitiveType.Cube, "Partition_L", room, P(-1.75f, 1.5f, 2.2f), r, new Vector3(2.5f, 3f, 2.4f), wallM, true);
            Prim(PrimitiveType.Cube, "Partition_R", room, P(1.75f, 1.5f, 2.2f), r, new Vector3(2.5f, 3f, 2.4f), wallM, true);
            Prim(PrimitiveType.Cube, "Partition_Top", room, P(0f, 1.975f, 2.2f), r, new Vector3(1f, 2.05f, 2.4f), wallM, false);
            Prim(PrimitiveType.Cube, "Tunnel_Roof", room, P(0f, 0.93f, 2.2f), r, new Vector3(1f, 0.04f, 2.4f), darkM, false);
            Prim(PrimitiveType.Cube, "Tunnel_Mat", room, P(0f, 0.005f, 2.2f), r, new Vector3(0.9f, 0.01f, 2.4f), darkM, false);
            Label(room, "Sign_Crawl", P(0f, 1.25f, 0.98f), r, "CRAWL THROUGH", 0.9f, 0.18f);
            TutCrouch(room, "Crawl_Tunnel", TightSpaceKind.Crawl, P(0f, 0.6f, 2.2f), r, new Vector3(1f, 1.2f, 3f), 0.55f, 0.55f, 0.6f);
            ZoneVolume crawlZone = TutZone(room, "Zone_Crawl", P(0f, 1f, 4.0f), r, new Vector3(2f, 2f, 0.8f));

            // ---- C: flashlight mark in a dark corner (left wall)
            Prim(PrimitiveType.Cube, "DarkCorner", room, P(-2.97f, 1.3f, 5f), r, new Vector3(0.04f, 1.4f, 1.4f), darkM, false);
            GameObject mark = Prim(PrimitiveType.Cylinder, "FlashlightMark", room, P(-2.94f, 1.3f, 5f), r * Quaternion.Euler(0f, 0f, 90f),
                new Vector3(0.36f, 0.01f, 0.36f), markM, false);
            Label(room, "Sign_Light", P(-2.94f, 2.2f, 5f), r * Quaternion.Euler(0f, -90f, 0f), "SHINE YOUR TORCH HERE", 1.1f, 0.16f);

            // ---- C: table + practice battery (grab)
            Prim(PrimitiveType.Cube, "Table", room, P(2.25f, 0.375f, 5.2f), r, new Vector3(0.9f, 0.75f, 0.6f), tableM, true);
            GameObject battery = Prim(PrimitiveType.Cylinder, "PracticeBattery", room, P(2.25f, 0.82f, 5.2f), r, new Vector3(0.07f, 0.065f, 0.07f), ctx.batteryMat, true);
            MakeGrabbable(battery, 0.01f);
            Rigidbody brb = battery.GetComponent<Rigidbody>();
            brb.isKinematic = false; brb.mass = 0.3f; brb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            XRGrabInteractable grab = battery.GetComponent<XRGrabInteractable>();
            Label(room, "Sign_Grab", P(2.25f, 1.45f, 5.2f), r * Quaternion.Euler(0f, 90f, 0f), "PICK ME UP", 0.7f, 0.15f);

            // ---- C: green button on the right wall (press)
            Prim(PrimitiveType.Cube, "ButtonPlate", room, P(2.98f, 1.2f, 6.6f), r, new Vector3(0.04f, 0.32f, 0.32f), ctx.panelMat, false);
            GameObject btn = Prim(PrimitiveType.Cube, "PracticeButton", room, P(2.93f, 1.2f, 6.6f), r, new Vector3(0.07f, 0.15f, 0.15f), greenM, true);
            WorldButton press = Btn(ctx, btn, btn.GetComponent<Renderer>(), GreenC, true, true);
            Label(room, "Sign_Press", P(2.98f, 1.6f, 6.6f), r * Quaternion.Euler(0f, 90f, 0f), "PRESS", 0.5f, 0.14f);

            // ---- exit door (slides 1.3 m to the right when the director opens it)
            GameObject door = Make("ExitDoor", room, P(0f, 0f, 7.94f), r);
            Prim(PrimitiveType.Cube, "Leaf", door.transform, P(0f, 1.1f, 7.94f), r, new Vector3(1.3f, 2.2f, 0.08f), doorM, true);
            Label(door.transform, "Sign", P(0f, 1.5f, 7.89f), r, "TO SECTION 1", 0.8f, 0.14f);
            Label(room, "Sign_Exit", P(0f, 2.45f, 7.98f), r, "EXIT", 0.6f, 0.2f);
            ZoneVolume exitZone = TutZone(room, "Zone_Exit", P(0f, 1f, 9.1f), r, new Vector3(1.5f, 2f, 1.4f));

            // ---- station highlights (one per step; the tutorial shows the active one)
            GameObject[] highlights =
            {
                Highlight(ctx, room, "Highlight_Walk", P(0f, 0.6f, -3.4f)),
                Highlight(ctx, room, "Highlight_Turn", P(0f, 2.15f, -7.6f)),
                Highlight(ctx, room, "Highlight_Duck", P(0f, 1.7f, -1.4f)),
                Highlight(ctx, room, "Highlight_Crawl", P(0f, 0.6f, 0.6f)),
                Highlight(ctx, room, "Highlight_Light", P(-2.5f, 1.8f, 5f)),
                Highlight(ctx, room, "Highlight_Grab", P(2.25f, 1.15f, 5.2f)),
                Highlight(ctx, room, "Highlight_Press", P(2.6f, 1.55f, 6.6f)),
                null, // wrist: nothing to point at
            };

            // ---- audio
            AudioSource sfx = Src2D(room.gameObject, "TutorialSfx", false);
            sfx.volume = 1f;
            if (ctx.bank != null && ctx.bank.ventilationHum != null)
                Src3D(room, "RoomHum", P(0f, 2.8f, 0f), ctx.bank.ventilationHum, 0.12f, true, true, 3f, 14f);

            Flashlight torch = ctx.leftHand != null ? ctx.leftHand.GetComponentInChildren<Flashlight>(true) : null;
            ConfinedTutorial tut = room.gameObject.AddComponent<ConfinedTutorial>();
            tut.EditorConfigure(spawn, moveZone, turnSign, duckZone, crawlZone, mark.transform, mark.GetComponent<Renderer>(), grab, press, exitZone,
                door.transform, new Vector3(1.3f, 0f, 0f), highlights, ctx.dialog, ctx.instructions != null ? ctx.instructions.panel : null,
                ctx.hud, torch, sfx, ctx.bank != null ? ctx.bank.chime : null, ctx.bank != null ? ctx.bank.doorCreak : null);
            EditorUtility.SetDirty(tut);
            director.EditorSetTutorial(tut);
            EditorUtility.SetDirty(director);
            Log.AppendLine("Briefing room: greeting, 8 practice stations (walk, turn, duck, crawl, flashlight, grab, press, wrist), pause card, how-to-pass card, exit door.");
        }

        private static ZoneVolume TutZone(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 size)
        {
            ZoneVolume z = Make(name, parent, pos, rot).AddComponent<ZoneVolume>();
            z.ConfigureZone(Vector3.zero, size);
            EditorUtility.SetDirty(z);
            return z;
        }

        private static void TutCrouch(Transform parent, string name, TightSpaceKind kind, Vector3 pos, Quaternion rot, Vector3 size, float eye, float speed, float tight)
        {
            Make(name, parent, pos, rot).AddComponent<CrouchZone>().EditorConfigure(kind, Vector3.zero, size, eye, parent.position.y, speed, tight);
        }

        private static GameObject Highlight(BuildContext ctx, Transform parent, string name, Vector3 pos)
        {
            GameObject go = Make(name, parent, pos, Quaternion.identity);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = Amber; l.range = 2.2f; l.intensity = 1.8f; l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            Prim(PrimitiveType.Sphere, "Glow", go.transform, pos, Quaternion.identity, Vector3.one * 0.07f, ctx.hintMat, false);
            go.SetActive(false);
            return go;
        }

        private static void ControlsBoard(Transform parent, Vector3 pos, Quaternion rot)
        {
            Canvas c = WorldCanvas("ControlsBoard", parent, new Vector2(1500f, 1050f), 0.001f, false);
            c.transform.SetPositionAndRotation(pos, rot);
            Image bg = Panel(c.transform, "Background", new Color(0.06f, 0.07f, 0.08f, 0.94f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text(bg.transform, "Title", "CONTROLS", 64f, TextAlignmentOptions.Top, new Color(1f, 0.8f, 0.4f),
                new Vector2(0f, 0.85f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -20f), FontStyles.Bold);
            TextMeshProUGUI body = Text(bg.transform, "Body",
                "<b>Walk</b>   left thumbstick\n" +
                "<b>Turn</b>   right thumbstick, or turn your body\n" +
                "<b>Duck</b>   crouch for real, or click the right thumbstick\n" +
                "<b>Crawl</b>   thumbstick, or hold both grips and pull\n" +
                "<b>Torch</b>   always on in your left hand\n" +
                "<b>Grab</b>   grip button      <b>Press</b>   trigger, or push\n" +
                "<b>Goal</b>   look at your left wrist\n" +
                "<b>Pause / safe room</b>   left MENU button",
                40f, TextAlignmentOptions.TopLeft, new Color(0.93f, 0.93f, 0.9f),
                new Vector2(0f, 0f), new Vector2(1f, 0.85f), new Vector2(60f, 30f), new Vector2(-40f, -10f));
            body.lineSpacing = 18f;
        }
    }
}
