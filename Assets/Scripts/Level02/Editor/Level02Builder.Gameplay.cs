using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Content.Interaction;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02Builder
    {
        private const int S1 = 0, S2 = 1, S3 = 2, S4 = 3, S5 = 4;

        private static readonly Color Amber = new Color(1f, 0.7f, 0.25f);
        private static readonly Color RedC = new Color(1f, 0.12f, 0.06f);
        private static readonly Color GreenC = new Color(0.25f, 1f, 0.35f);

        private static void BuildGameplay(BuildContext ctx)
        {
            ConfinedSection[] sections = new ConfinedSection[5];
            for (int i = 0; i < 5; i++)
            {
                GameObject sg = new GameObject("S" + (i + 1) + "_" + SectionKeys[i].Substring(3));
                sg.transform.SetParent(ctx.sectionsRoot, false);
                sections[i] = sg.AddComponent<ConfinedSection>();
                GameObject gp = new GameObject("Gameplay");
                gp.transform.SetParent(sg.transform, false);
                ctx.gameplay[i] = gp.transform;
            }

            BuildS1(ctx, sections[S1]);
            BuildS2(ctx, sections[S2]);
            BuildS3(ctx, sections[S3]);
            BuildS4(ctx, sections[S4]);
            BuildS5(ctx, sections[S5]);

            ConfinedDirector director = ctx.levelRoot.AddComponent<ConfinedDirector>();
            director.EditorConfigure(sections, ctx.instructions != null ? ctx.instructions.panel : null, ctx.fade, ctx.dialog, ctx.hud, ctx.tint, ctx.inventory, ctx.safeRoomPoint);
            Log.AppendLine("Director wired with 5 sections.");
            BuildBriefingRoom(ctx, director);
        }

        // ================================================================== Section 1: Narrowing Corridor

        private static void BuildS1(BuildContext ctx, ConfinedSection sec)
        {
            Transform gp = ctx.gameplay[S1];
            Transform cp = Make("Checkpoint", sec.transform, U(0f, 2.2f, 0f), Face(0f, 1f)).transform;
            GameObject hint = HintLight(ctx, S1, "LostHint", U(0f, 44.4f, 0.7f));

            Crouch(gp, "Crouch_CrawlDuct", TightSpaceKind.Crawl, -0.55f, 42.6f, 0f, 0.55f, 47.8f, 1.3f, 0f, 0.55f, 0.5f, 0.9f);
            Crouch(gp, "Tight_CorridorEnd", TightSpaceKind.Crouch, -1.2f, 32f, 0f, 1.2f, 44.7f, 2.8f, 0f, 1.5f, 0.85f, 0.45f);

            Light pop = NearestLight(ctx, S1, 0f, 20f, 2.4f);
            Scare(ctx, S1, "Scare_LampPop", -1.3f, 18.5f, 0f, 1.3f, 20.5f, 3f, ScareEvent.Kind.OnEnter, null, 0.2f, "lampPop",
                pop != null ? pop.transform.position : U(0f, 21f, 2.4f), 1f, false, 0.4f, pop != null ? new[] { pop } : null, null, null, null, Vector3.zero, null);
            Scare(ctx, S1, "Scare_ScrapeBehindWall", -1.3f, 30f, 0f, 1.3f, 32f, 3f, ScareEvent.Kind.OnEnter, null, 0.5f, "scrape",
                U(1.8f, 33.5f, 1f), 0.9f, false, 0f, null, null, null, null, Vector3.zero, null);
            Scare(ctx, S1, "Scare_KnockInDuct", -1.3f, 40f, 0f, 1.3f, 42f, 3f, ScareEvent.Kind.OnEnter, null, 0.3f, "metalKnock",
                U(0f, 47.2f, 0.4f), 0.8f, false, 0f, null, null, null, null, Vector3.zero,
                "Crawl hatch ahead: walk straight into it. Your view drops to crawl height by itself.");

            Flicker(ctx, S1, NearestLight(ctx, S1, 0f, 27f, 2.4f));

            Transform env = ctx.env[S1].transform;
            Src3D(env, "Amb_Ventilation_A", U(0f, 8f, 2.5f), ctx.bank.ventilationHum, 0.35f, true, true, 2f, 14f);
            Src3D(env, "Amb_Ventilation_B", U(0f, 30f, 2.3f), ctx.bank.ventilationHum, 0.3f, true, true, 2f, 14f);
            Src3D(env, "Amb_Buzz_Entry", U(0f, 2.5f, 2.6f), ctx.bank.fluorescentBuzz, 0.2f, true, true, 1f, 6f);

            sec.EditorConfigure(SectionId.NarrowingCorridor, "Narrowing Corridor",
                "Walk along the amber strip on the floor to the end of the corridor. At the end there is a small hatch at floor level: " +
                "walk straight into it. Your view drops to crawl height by itself, keep pushing forward through the short duct.",
                cp, null, 0f, ctx.bank.musicCorridor, ctx.env[S1], ctx.eventLights[S1].ToArray(), hint, "the amber strip on the floor");
        }

        // ================================================================== Section 2: Tunnel Network

        private static void BuildS2(BuildContext ctx, ConfinedSection sec)
        {
            Transform gp = ctx.gameplay[S2];
            Transform env = ctx.env[S2].transform;
            Transform cp = Make("Checkpoint", sec.transform, U(0f, 48.4f, 0f), Face(0f, 1f)).transform;
            ZoneVolume entry = Zone(sec.transform, "EntryZone", -1.6f, 47.5f, 0f, 1.6f, 49.8f, 3f);
            GameObject hint = HintLight(ctx, S2, "LostHint", U(-7.5f, 90.2f, 1.3f));

            // Batteries
            for (int b = 1; b <= 5; b++)
            {
                Transform bt = ctx.Find(S2, "Battery_0" + b);
                if (bt == null) continue;
                Light marker = ctx.L(S2, "L_Battery_0" + b);
                if (marker != null)
                {
                    marker.intensity = 0.9f; marker.range = 2.6f;
                    ctx.eventLights[S2].Add(marker);
                }
                ClearStatic(bt);
                RemoveColliders(bt);
                MakeGrabbable(bt.gameObject, 0.04f);
                bt.gameObject.AddComponent<InventoryPickup>().EditorConfigure(PickupKind.Battery, SectionId.TunnelNetwork, "Battery collected", marker);
            }

            // Bunker gate
            Transform door = ctx.Find(S2, "Bunker_Door");
            if (door != null)
            {
                List<Transform> parts = new List<Transform> { door, ctx.Find(S2, "Bunker_Wheel"), ctx.Find(S2, "Bunker_Stencil") };
                parts.AddRange(ctx.StartsWith(S2, "Bunker_Spoke"));
                Vector3 pivot = U(-8.5f, 91.07f, 0f);
                Transform pv = Group("Bunker_DoorPivot", env, pivot, Quaternion.identity, parts);
                ClearStatic(pv);
                float ang = SwingAngle(pivot, U(-7.5f, 91.07f, 1.1f), 100f, 0f, 1f);
                HingedDoor hd = pv.gameObject.AddComponent<HingedDoor>();
                hd.EditorConfigure(pv, Vector3.up, ang, 2.8f, pv.GetComponentsInChildren<Collider>(true));

                Transform box = ctx.Find(S2, "Bunker_ControlBox");
                Transform lever = ctx.Find(S2, "Bunker_Lever");
                Transform beaconMesh = ctx.Find(S2, "Bunker_Beacon");
                Light beacon = ctx.L(S2, "L_Bunker_Beacon");
                if (beacon != null) ctx.eventLights[S2].Add(beacon);
                if (box != null)
                {
                    RemoveColliders(box);
                    BoxFromBounds(box.gameObject, 0.08f);
                    WorldButton wb = Btn(ctx, box.gameObject, null, Color.white, true, true);
                    BunkerGate gate = box.gameObject.AddComponent<BunkerGate>();
                    gate.EditorConfigure(wb, lever, hd, beacon, beaconMesh != null ? beaconMesh.GetComponent<Renderer>() : null);
                    Label(env, "GateLabel", U(-5.9f, 91.0f, 1.75f), Face(0f, 1f), "BUNKER DOOR\nPull the lever (needs 5 batteries)", 0.5f, 0.12f);
                }
            }

            // The figure beside the fake door
            Transform fig = FigureGroup(ctx, S2, "Figure_S2", "Figure_", U(15.2f, 84.2f, 0f), new[] { "L_Figure_Backlight" });
            if (fig != null)
                Figure(ctx, S2, fig, 6f, 66f, 0f, 17f, 79.5f, 3f, new[] { NearestLight(ctx, S2, 15f, 84f, 2f) });

            // Scripted moments
            Scare(ctx, S2, "Scare_ItsInTheWalls", -14f, 48.4f, 0f, -10f, 53f, 3f, ScareEvent.Kind.OnEnter, null, 0.8f, "metalKnock",
                U(-14.6f, 50.4f, 1.3f), 1f, false, 0f, null, null, null, null, Vector3.zero, null);
            GameObject lookTarget = Make("DontLookBack_LookTarget", gp, U(2f, 74f, 1.5f), Quaternion.identity);
            Light near1 = NearestLight(ctx, S2, 2f, 79f, 2f);
            Light near2 = NearestLight(ctx, S2, 2f, 76f, 2f, near1);
            Scare(ctx, S2, "Scare_DontLookBack", 0f, 79f, 0f, 4.5f, 84f, 3f, ScareEvent.Kind.LookBack, lookTarget.transform, 0.1f, "scrape",
                U(2f, 73f, 1f), 1f, true, 0.6f, Lights(ctx, S2, near1, near2), null, null, null, Vector3.zero, null);
            Scare(ctx, S2, "Scare_Flooded", -16.5f, 65.4f, 0f, -12f, 72.4f, 3f, ScareEvent.Kind.OnEnter, null, 1.2f, "splash",
                U(-15.5f, 71.5f, 0.2f), 0.9f, false, 0f, null, null, null, null, Vector3.zero, null);
            Light crack = ctx.L(S2, "L_Collapse_Crack");
            if (crack != null)
            {
                Vector3 c = crack.transform.position;
                Scare(ctx, S2, "Scare_Collapse", 0f, 0f, 0f, 0f, 0f, 0f, ScareEvent.Kind.OnEnter, null, 0.4f, "rubbleFall",
                    c, 1f, false, 0.3f, null, null, null, null, Vector3.zero, null, c, new Vector3(5f, 3f, 5f));
            }
            Scare(ctx, S2, "Scare_PumpGroan", -11f, 74f, 0f, -4f, 82f, 3f, ScareEvent.Kind.OnEnter, null, 1f, "pipeGroan",
                U(-7.5f, 80f, 2.5f), 0.9f, false, 0f, null, null, null, null, Vector3.zero, null);

            Flicker(ctx, S2, ctx.L(S2, "L_T4_Bulk"));
            Flicker(ctx, S2, ctx.L(S2, "L_T1_Bulk"));

            Src3D(env, "Amb_Drip_Flood", U(-14f, 69f, 2f), ctx.bank.waterDrip, 0.4f, true, true, 1.5f, 12f);
            Src3D(env, "Amb_PumpThrob", U(-7.5f, 78f, 1f), ctx.bank.pumpThrob, 0.45f, true, true, 2f, 16f);
            Src3D(env, "Amb_Ventilation", U(0f, 60f, 2.6f), ctx.bank.ventilationHum, 0.3f, true, true, 2f, 14f);
            Src3D(env, "Amb_Ventilation_East", U(10f, 80f, 2.6f), ctx.bank.ventilationHum, 0.25f, true, true, 2f, 14f);

            sec.EditorConfigure(SectionId.TunnelNetwork, "Tunnel Network",
                "Find all 5 batteries (small glowing cells) and open the bunker door before time runs out. Follow the red stripe.",
                cp, entry, 360f, ctx.bank.musicTunnels, ctx.env[S2], ctx.eventLights[S2].ToArray(), hint, "the red stripe");
        }

        // ================================================================== Section 3: Bunker

        private static void BuildS3(BuildContext ctx, ConfinedSection sec)
        {
            Transform gp = ctx.gameplay[S3];
            Transform env = ctx.env[S3].transform;
            Transform cp = Make("Checkpoint", sec.transform, U(-7.5f, 93f, 0f), Face(0f, 1f)).transform;
            ZoneVolume entry = Zone(sec.transform, "EntryZone", -9f, 91.6f, 0f, -6f, 95f, 3f);
            GameObject hint = HintLight(ctx, S3, "LostHint", U(-8.5f, 136.4f, 1.3f));

            foreach (Transform t in ctx.StartsWith(S3, "Fuse_Inserted")) t.gameObject.SetActive(false);

            // ---- MAIN FUSE on the workbench (locked until the generator runs)
            CarryItem fuse = null;
            GameObject fuseVisualCopy = null;
            List<Transform> fuseParts = new List<Transform> { ctx.Find(S3, "Fuse_Pickup"), ctx.Find(S3, "Fuse_Pickup_Cap-1"), ctx.Find(S3, "Fuse_Pickup_Cap1") };
            if (fuseParts[0] != null)
            {
                Transform fg = Group("MainFuse", env, U(9.5f, 121.9f, 0.98f), Quaternion.identity, fuseParts);
                ClearStatic(fg);
                RemoveColliders(fg);
                fuseVisualCopy = Object.Instantiate(fg.gameObject, env);
                fuseVisualCopy.name = "MainFuse_Inserted";
                fuseVisualCopy.transform.position = U(-10.05f, 136.86f, 0.6f);
                MakeGrabbable(fg.gameObject, 0.03f);
                AudioSource hum = Src3D(fg, "Hum", fg.position, ctx.bank.fluorescentBuzz, 0.25f, true, false, 0.3f, 3f);
                fuse = fg.gameObject.AddComponent<CarryItem>();
                fuse.EditorConfigure(SectionId.Bunker, "MAIN FUSE", true, hum);
                Light fs = ctx.L(S3, "L_FuseSpot");
                if (fs != null) ctx.eventLights[S3].Add(fs);
            }

            // ---- Generator battery bay
            GameObject bayPanel = Prim(PrimitiveType.Cube, "Gen_BatteryBay", env, U(6.66f, 119.4f, 1.0f), Quaternion.identity, SZ(0.04f, 0.9f, 0.5f), ctx.panelMat, true);
            GameObject bayBtn = Prim(PrimitiveType.Cube, "Gen_BayButton", env, U(6.6f, 119.4f, 0.82f), Quaternion.identity, SZ(0.07f, 0.18f, 0.12f),
                SimpleMat("L2_BayButton", new Color(1f, 0.75f, 0.1f), false, 0.8f), true);
            WorldButton bay = Btn(ctx, bayBtn, bayBtn.GetComponent<Renderer>(), new Color(1f, 0.75f, 0.1f), true, true);
            GameObject[] slots = new GameObject[5];
            for (int k = 0; k < 5; k++)
            {
                slots[k] = Prim(PrimitiveType.Cylinder, "Slot" + (k + 1), bayPanel.transform, U(6.61f, 119.1f + 0.15f * k, 1.12f), Quaternion.identity,
                    Vector3.one, ctx.batteryMat, false);
                slots[k].transform.localScale = Vector3.one;
                slots[k].transform.SetParent(env, true);
                slots[k].transform.localScale = new Vector3(0.05f, 0.06f, 0.05f);
                slots[k].transform.SetParent(bayPanel.transform, true);
                slots[k].SetActive(false);
            }
            Light status = EventLight(ctx, S3, "Gen_StatusLight", U(6.5f, 119.4f, 1.4f), RedC, 2.5f, 1.4f, true);
            Transform genBody = ctx.Find(S3, "Gen_Body");
            AudioSource genLoop = Src3D(genBody != null ? genBody : env, "GeneratorLoop", U(8f, 119.4f, 0.8f), ctx.bank.pumpThrob, 0.6f, true, false, 2f, 18f);
            GeneratorBay gen = bayPanel.AddComponent<GeneratorBay>();
            gen.EditorConfigure(bay, slots, genLoop, status, fuse);
            Label(env, "BayLabel", U(6.62f, 119.4f, 1.42f), Face(1f, 0f), "BATTERY BAY\nPress with 5 batteries", 0.6f, 0.14f);

            // ---- Med bay cupboard: health portions
            Prim(PrimitiveType.Cube, "Med_Shelf", env, U(-3.2f, 127.8f, 1.0f), Quaternion.identity, SZ(1.15f, 0.24f, 0.04f), ctx.panelMat, true);
            Material red = SimpleMat("L2_MedCross", new Color(0.85f, 0.08f, 0.06f), false, 0.3f);
            for (int k = 0; k < 4; k++)
            {
                GameObject kit = Prim(PrimitiveType.Cube, "HealthPortion" + (k + 1), env, U(-3.6f + 0.26f * k, 127.8f, 1.075f), Quaternion.identity, SZ(0.14f, 0.1f, 0.11f), ctx.medMat, true);
                GameObject band = Prim(PrimitiveType.Cube, "Cross", kit.transform, U(-3.6f + 0.26f * k, 127.745f, 1.075f), Quaternion.identity, Vector3.one, red, false);
                band.transform.SetParent(env, true);
                band.transform.localScale = SZ(0.1f, 0.01f, 0.03f);
                band.transform.SetParent(kit.transform, true);
                MakeGrabbable(kit, 0f);
                kit.AddComponent<InventoryPickup>().EditorConfigure(PickupKind.Medicine, SectionId.Bunker, "Health portion taken", null);
            }
            Label(env, "MedLabel", U(-3.2f, 127.9f, 1.95f), Face(0f, 1f), "HEALTH PORTIONS\nTake at least 3", 0.6f, 0.14f);

            // ---- Clues
            Clue(gp, "Clue_Bunk", -10.5f, 103f, 0f, -7.5f, 106f, 3f, ctx.Find(S3, "Clue_Bunk_3"), "Clue: 3 = PURPLE, 4 = GREEN");
            Clue(gp, "Clue_Store", -21.5f, 117.5f, 0f, -15.6f, 121.8f, 3f, ctx.Find(S3, "Clue_Store_5"), "Clue: 5 = ORANGE, 6 = BLUE");
            // the way to the store-room corridor runs between two bunks 0.6 m apart: slim body there, view stays up
            Crouch(gp, "Squeeze_Bunks", TightSpaceKind.Squeeze, -11.4f, 105.0f, 0f, -9.2f, 106.6f, 2.4f, 0f, 1.9f, 0.7f, 0.4f);
            Clue(gp, "Clue_MedNote", -4f, 125.5f, 0f, -0.5f, 128.3f, 3f, ctx.Find(S3, "Clue_MedNote"), "Note: 1 = YELLOW, 2 = RED");

            // ---- Control room puzzle
            BuildControlRoom(ctx, fuse, fuseVisualCopy);

            // ---- Figure by the generator
            Transform fig = FigureGroup(ctx, S3, "Figure_S3", "Figure_Bunker_", U(10.05f, 119.6f, 0f), null);
            if (fig != null) Figure(ctx, S3, fig, -1f, 110f, 0f, 6f, 117.5f, 3f, new[] { ctx.L(S3, "L_Generator") });

            Transform curtain = ctx.Find(S3, "Med_Curtain");
            if (curtain != null) ClearStatic(curtain);
            Scare(ctx, S3, "Scare_CurtainShift", -4f, 123f, 0f, 1f, 128f, 3f, ScareEvent.Kind.OnEnter, null, 1.5f, "scrape",
                curtain != null ? curtain.position : U(-2.9f, 124.8f, 1.2f), 0.7f, false, 0f, null, null, null, curtain, UD(0f, 0.3f, 0f) * s_scale, null);
            Scare(ctx, S3, "Scare_Radio", -11f, 103f, 0f, -3f, 109f, 3f, ScareEvent.Kind.OnEnter, null, 2f, "radioChatter",
                U(-5f, 107f, 1f), 0.5f, false, 0f, null, null, null, null, Vector3.zero, null);
            Scare(ctx, S3, "Scare_StorageKnock", -15.5f, 116f, 0f, -11f, 121f, 3f, ScareEvent.Kind.OnEnter, null, 1f, "metalKnock",
                U(-16f, 118f, 1.2f), 0.9f, false, 0f, null, null, null, null, Vector3.zero, null);

            Flicker(ctx, S3, ctx.L(S3, "L_C4"));
            Flicker(ctx, S3, ctx.L(S3, "L_Bunk_B"));

            Src3D(env, "Amb_Buzz_Control", U(-8.5f, 136f, 2.8f), ctx.bank.fluorescentBuzz, 0.25f, true, true, 1.5f, 8f);
            Src3D(env, "Amb_Ventilation_A", U(-8f, 100f, 3f), ctx.bank.ventilationHum, 0.3f, true, true, 2f, 14f);
            Src3D(env, "Amb_Ventilation_B", U(0f, 115f, 3f), ctx.bank.ventilationHum, 0.3f, true, true, 2f, 14f);

            sec.EditorConfigure(SectionId.Bunker, "Bunker",
                "Start the generator with your 5 batteries, take the glowing MAIN FUSE from the workbench and find the CONTROL room. " +
                "Grab health portions from the med bay cupboard on the way.",
                cp, entry, 0f, ctx.bank.musicBunker, ctx.env[S3], ctx.eventLights[S3].ToArray(), hint, "the yellow conduit");
        }

        private static void BuildControlRoom(BuildContext ctx, CarryItem fuse, GameObject fuseInsertedVisual)
        {
            Transform env = ctx.env[S3].transform;
            Transform gp = ctx.gameplay[S3];

            ZoneVolume room = Zone(gp, "ControlRoomZone", -11.6f, 134.1f, 0f, -6.2f, 136.9f, 3f);

            // Entrance shutter (starts raised, slams shut)
            SlidingDoor shutter = null;
            List<Transform> sh = ctx.StartsWith(S3, "EntryShutter");
            sh.RemoveAll(t => t.name.StartsWith("EntryShutter_Beacon") || t.name.StartsWith("EntryShutter_Rail"));
            if (sh.Count > 0)
            {
                GameObject wrap = Make("EntryShutterDoor", env, U(-9.3f, 133.5f, 0f), Quaternion.identity);
                Transform panel = Group("Panel", wrap.transform, U(-9.3f, 133.5f, 0f), Quaternion.identity, sh);
                ClearStatic(panel);
                shutter = wrap.AddComponent<SlidingDoor>();
                shutter.EditorConfigure(new[] { panel }, new[] { UD(0f, 0f, 2.35f) * s_scale }, 0.35f);
                SerializedObject so = new SerializedObject(shutter);
                so.FindProperty("startOpen").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Transform beaconMesh = ctx.Find(S3, "EntryShutter_Beacon");
            Light beacon = EventLight(ctx, S3, "ShutterBeacon", beaconMesh != null ? beaconMesh.position : U(-10.9f, 133.5f, 2.6f), RedC, 6f, 2.2f, false);

            // Fuse socket
            GameObject sockGo = Make("FuseSocket", env, U(-10.05f, 136.8f, 0.6f), Quaternion.identity);
            BoxCollider sbc = sockGo.AddComponent<BoxCollider>();
            sbc.isTrigger = true;
            sbc.size = SZ(0.5f, 0.45f, 0.45f);
            ItemSocket socket = sockGo.AddComponent<ItemSocket>();
            socket.EditorConfigure(SectionId.Bunker, fuse, fuseInsertedVisual, "Fuse inserted. Power restored to the console.");
            if (fuseInsertedVisual != null) fuseInsertedVisual.SetActive(false);

            // Display strip above the feedback board
            Canvas screen = WorldCanvas("ConsoleDisplay", env, new Vector2(1500f, 150f), 0.002f, false);
            screen.transform.SetPositionAndRotation(U(-8.5f, 137.73f, 1.86f), Face(0f, 1f));
            Image sbg = Panel(screen.transform, "Background", new Color(0.01f, 0.03f, 0.02f, 0.95f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            TextMeshProUGUI screenText = Text(sbg.transform, "Text", "NO POWER\nINSERT FUSE", 44f, TextAlignmentOptions.Center, new Color(0.45f, 1f, 0.55f),
                Vector2.zero, Vector2.one, new Vector2(20f, 6f), new Vector2(-20f, -6f), FontStyles.Bold);
            Image face = Panel(sbg.transform, "StaticFlash", new Color(0.85f, 0.85f, 0.85f, 0.65f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            face.enabled = false;

            // Keypad terminal on a post, left of the console
            Prim(PrimitiveType.Cube, "KeypadPost", env, U(-10.75f, 137.62f, 0.55f), Quaternion.identity, SZ(0.08f, 0.08f, 1.1f), ctx.panelMat, true);
            Prim(PrimitiveType.Cube, "KeypadHousing", env, U(-10.75f, 137.6f, 1.3f), Quaternion.identity, SZ(0.42f, 0.06f, 0.58f), ctx.panelMat, true);
            Canvas kp = WorldCanvas("Keypad", env, new Vector2(380f, 540f), 0.001f, true);
            kp.transform.SetPositionAndRotation(U(-10.75f, 137.565f, 1.3f), Face(0f, 1f));
            CanvasGroup kg = kp.gameObject.AddComponent<CanvasGroup>();
            Image kbg = Panel(kp.transform, "Background", new Color(0.06f, 0.065f, 0.07f, 1f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text(kbg.transform, "Title", "COMPUTER CONSOLE\nSEAL CODE", 26f, TextAlignmentOptions.Center, new Color(1f, 0.8f, 0.4f),
                new Vector2(0f, 0.86f), Vector2.one, new Vector2(8f, 0f), new Vector2(-8f, -6f), FontStyles.Bold);
            Button[] digits = new Button[10];
            Button clear = null, enter = null;
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "ENT" };
            for (int k = 0; k < 12; k++)
            {
                int row = k / 3, col = k % 3;
                float x0 = 0.05f + col * 0.31f, y1 = 0.83f - row * 0.205f;
                Button b = UIButton(kbg.transform, "Key_" + keys[k], keys[k], new Vector2(x0, y1 - 0.18f), new Vector2(x0 + 0.28f, y1), Vector2.zero, Vector2.zero,
                    keys[k].Length > 1 ? 30f : 54f, out TextMeshProUGUI _);
                if (keys[k] == "CLR") clear = b;
                else if (keys[k] == "ENT") enter = b;
                else digits[int.Parse(keys[k])] = b;
            }

            // Colour buttons + lamps
            string[] btnNames = { "Button1_Red", "Button2_Green", "Button3_Blue", "Button4_Yellow", "Button5_Orange", "Button6_Purple" };
            Color[] cols = { new Color(1f, 0.1f, 0.06f), new Color(0.15f, 1f, 0.2f), new Color(0.15f, 0.35f, 1f), new Color(1f, 0.9f, 0.1f), new Color(1f, 0.5f, 0.05f), new Color(0.65f, 0.15f, 1f) };
            WorldButton[] colourButtons = new WorldButton[6];
            for (int k = 0; k < 6; k++)
            {
                Transform bt = ctx.Find(S3, btnNames[k]);
                if (bt == null) continue;
                ClearStatic(bt);
                RemoveColliders(bt);
                BoxFromBounds(bt.gameObject, 0.03f);
                colourButtons[k] = Btn(ctx, bt.gameObject, bt.GetComponent<Renderer>(), cols[k], false, false);
            }
            Renderer[] lamps = new Renderer[6];
            for (int k = 0; k < 6; k++) { Transform t = ctx.Find(S3, "Feedback_Lamp" + (k + 1)); if (t != null) lamps[k] = t.GetComponent<Renderer>(); }
            Renderer[] inds = new Renderer[3];
            for (int k = 0; k < 3; k++) { Transform t = ctx.Find(S3, "Indicator" + (k + 1)); if (t != null) inds[k] = t.GetComponent<Renderer>(); }
            Transform pwr = ctx.Find(S3, "Feedback_PowerLamp");

            // Seal lever (XRLever from the project's 3D UI examples)
            XRLever lever = null;
            Transform pivotT = ctx.Find(S3, "Lever_Pivot");
            if (pivotT != null)
            {
                Quaternion baseRot = Quaternion.LookRotation(UD(0f, -1f, 0f), Vector3.up); // local +Z points at the player
                GameObject lb = Make("SealLever", env, pivotT.position, baseRot);
                GameObject handle = Make("Handle", lb.transform, pivotT.position, baseRot * Quaternion.Euler(-40f, 0f, 0f));
                foreach (string n in new[] { "Lever_Shaft", "Lever_Grip" })
                {
                    Transform t = ctx.Find(S3, n);
                    if (t == null) continue;
                    ClearStatic(t);
                    RemoveColliders(t);
                    t.SetParent(handle.transform, true);
                }
                Transform grip = ctx.Find(S3, "Lever_Grip");
                if (grip != null) BoxFromBounds(grip.gameObject, 0.06f);
                lb.SetActive(false); // add XRI component while inactive so Awake runs at play time with the colliders in place
                lever = lb.AddComponent<XRLever>();
                SerializedObject so = new SerializedObject(lever);
                so.FindProperty("m_Handle").objectReferenceValue = handle.transform;
                so.FindProperty("m_MinAngle").floatValue = -40f;
                so.FindProperty("m_MaxAngle").floatValue = 45f;
                so.FindProperty("m_Value").boolValue = false;
                so.FindProperty("m_LockToValue").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                lb.SetActive(true);
                Label(env, "LeverLabel", U(-6.1f, 137.1f, 1.75f), Face(0f, 1f), "MAIN SEAL\nPull toward you", 0.45f, 0.12f);
            }

            // Sealed moving wall (sinks into the floor)
            SlidingDoor wall = null;
            List<Transform> mw = ctx.StartsWith(S3, "MovingWall");
            if (mw.Count > 0)
            {
                GameObject wrap = Make("SealedWall", env, U(-10f, 141.24f, 0f), Quaternion.identity);
                Transform panel = Group("Panel", wrap.transform, U(-10f, 141.24f, 0f), Quaternion.identity, mw);
                ClearStatic(panel);
                wall = wrap.AddComponent<SlidingDoor>();
                wall.EditorConfigure(new[] { panel }, new[] { UD(0f, 0f, -2.66f) * s_scale }, 4f);
            }
            AudioSource motor = Src3D(env, "WallMotor", U(-10f, 141f, 1.2f), ctx.bank.motorGrind, 0.8f, true, false, 2f, 16f);

            GameObject cr = Make("ControlRoomPuzzle", gp, U(-8.5f, 136.5f, 1.2f), Quaternion.identity);
            ControlRoomPuzzle puzzle = cr.AddComponent<ControlRoomPuzzle>();
            puzzle.EditorConfigure(room, shutter, beacon, socket, pwr != null ? pwr.GetComponent<Renderer>() : null, screenText, digits, clear, enter, kg, face,
                colourButtons, lamps, lever, inds, wall, motor);
            foreach (string n in new[] { "Feedback_PowerLamp", "Indicator1", "Indicator2", "Indicator3" }) { Transform t = ctx.Find(S3, n); if (t != null) ClearStatic(t); }
            for (int k = 1; k <= 6; k++) { Transform t = ctx.Find(S3, "Feedback_Lamp" + k); if (t != null) ClearStatic(t); }
        }

        // ================================================================== Section 4: Damaged Tunnel

        private static void BuildS4(BuildContext ctx, ConfinedSection sec)
        {
            Transform gp = ctx.gameplay[S4];
            Transform env = ctx.env[S4].transform;
            Transform cp = Make("Checkpoint", sec.transform, U(-10f, 147.4f, 0f), Face(0f, 1f)).transform;
            ZoneVolume entry = Zone(sec.transform, "EntryZone", -12.5f, 145.5f, 0f, -7.5f, 149.5f, 3f);
            GameObject hint = HintLight(ctx, S4, "LostHint", U(-10f, 191.8f, 1.4f));

            // Crawl pipe: an L (east leg along x, south leg along y), each box with ~1.2 m lead-in / lead-out so the
            // view is already low before the body reaches the 1 m pipe mouth and stays low until it is fully out.
            for (int k = 0; k < 4; k++)
            {
                if (k % 2 == 0) Crouch(gp, "Crawl_Pipe" + k, TightSpaceKind.Crawl, -10f, 151.6f, -0.2f, -1.3f, 153.2f, 1.2f, 0f, 0.55f, 0.5f, 1f);
                else Crouch(gp, "Crawl_Pipe" + k, TightSpaceKind.Crawl, -3f, 151.6f, -0.2f, -1f, 160.2f, 1.2f, 0f, 0.55f, 0.5f, 1f);
            }
            Crouch(gp, "Crawl_Crawlspace", TightSpaceKind.Crawl, -13.7f, 163.3f, 3.3f, -4f, 165f, 4.6f, 3.6f, 0.38f, 0.45f, 1f);
            Crouch(gp, "Squeeze", TightSpaceKind.Squeeze, -13.2f, 164.6f, 3.3f, -11.5f, 173.4f, 6f, 3.6f, 1.6f, 0.45f, 0.9f);
            // duck beam (bottom 0.9 m) then the bent pipe (1.3 m at its high end): one low zone through both
            Crouch(gp, "Duck_Beam", TightSpaceKind.Crouch, -11f, 184.6f, 0f, -9f, 190.4f, 2f, 0f, 0.65f, 0.6f, 0.6f);

            // Climb wall: yellow holds (left), trap ladder (right)
            int holds = 0;
            foreach (Transform h in ctx.StartsWith(S4, "Hold_Block"))
            {
                ClearStatic(h);
                BoxFromBounds(h.gameObject, 0.06f);
                h.gameObject.AddComponent<ClimbInteractable>();
                holds++;
            }
            foreach (string n in new[] { "Ladder_Rung0", "Ladder_Rung1", "Ladder_Rung2", "Ladder_BrokenRung" })
            {
                Transform r = ctx.Find(S4, n);
                if (r == null) continue;
                ClearStatic(r);
                BoxFromBounds(r.gameObject, 0.04f);
                r.gameObject.AddComponent<ClimbInteractable>();
            }
            Transform crumbled = ctx.Find(S4, "Hold_Crumbled");
            if (crumbled != null)
            {
                List<Transform> parts = new List<Transform> { crumbled, ctx.Find(S4, "Hold_Crumbled_Mark") };
                parts.AddRange(ctx.StartsWith(S4, "Hold_Crumbled_Crack"));
                Transform g = Group("CrumblingHold", env, crumbled.position, Quaternion.identity, parts);
                ClearStatic(g);
                Bounds b = RendererBounds(crumbled);
                BoxCollider bc = g.gameObject.AddComponent<BoxCollider>();
                bc.center = g.InverseTransformPoint(b.center);
                bc.size = b.size + Vector3.one * 0.06f;
                g.gameObject.AddComponent<ClimbInteractable>();
                g.gameObject.AddComponent<CrumblingHold>().EditorConfigure(g, 0.7f);
            }
            ZoneVolume climbZone = Zone(gp, "ClimbZone", -5f, 160.5f, 0f, 1f, 163.2f, 5f);
            Transform ledgeTop = Make("LedgeTop", gp, U(-2f, 164.05f, 3.6f), Face(-1f, 0f)).transform;
            gp.gameObject.AddComponent<LedgeAssist>().EditorConfigure(climbZone, ledgeTop);
            Label(env, "ClimbHint", U(-2.9f, 163.0f, 3.9f), Face(0f, 1f), "Grip the YELLOW holds to climb", 0.7f, 0.1f);
            Log.AppendLine("S4 climb wall: " + holds + " yellow holds + trap ladder + crumbling hold.");

            // The figure at the bottom of the descent
            Transform fig = FigureGroup(ctx, S4, "Figure_S4", "Figure_S4_", U(-13.4f, 180.6f, 0f), null);
            if (fig != null) Figure(ctx, S4, fig, -13.2f, 173.3f, 3f, -9.8f, 175.2f, 6.5f, new[] { ctx.L(S4, "L_E_Lamp") });

            // Scripted moments
            Scare(ctx, S4, "Scare_CollapseBehind", -12.5f, 147f, 0f, -7.5f, 150f, 3f, ScareEvent.Kind.OnEnter, null, 1f, "collapseRumble",
                U(-10f, 144f, 2f), 1f, false, 0.4f, null, null, null, null, Vector3.zero, "The tunnel is collapsing. Keep moving.");
            Scare(ctx, S4, "Scare_PipeGroan", -6.4f, 154.1f, -0.2f, -3.8f, 156.7f, 1.2f, ScareEvent.Kind.OnEnter, null, 0.6f, "pipeGroan",
                U(-5f, 155.5f, 0.5f), 0.9f, false, 0f, null, null, null, null, Vector3.zero, null);
            Scare(ctx, S4, "Scare_SqueezeScrape", -13.2f, 168f, 3.3f, -11.5f, 170f, 6f, ScareEvent.Kind.OnEnter, null, 0.5f, "scrape",
                U(-12.4f, 172.5f, 4.5f), 0.8f, false, 0f, null, null, null, null, Vector3.zero, null);
            Scare(ctx, S4, "Scare_LightsOut", -11f, 182f, 0f, -9f, 184f, 3f, ScareEvent.Kind.OnEnter, null, 0.2f, "lampPop",
                U(-10f, 185f, 2.4f), 1f, true, 0.5f, Lights(ctx, S4, ctx.L(S4, "L_O_Lamp0"), ctx.L(S4, "L_O_Lamp1")), null, null, null, Vector3.zero, null);

            Src3D(env, "Amb_WaterLapping", U(-2f, 161f, 0.3f), ctx.bank.waterLapping, 0.45f, true, true, 1.5f, 10f);
            Src3D(env, "Amb_Drip_Descent", U(-11f, 176f, 3f), ctx.bank.waterDrip, 0.35f, true, true, 1.5f, 10f);
            Src3D(env, "Amb_Drip_Pipe", U(-9f, 151f, 1.5f), ctx.bank.waterDrip, 0.3f, true, true, 1.5f, 8f);

            sec.EditorConfigure(SectionId.DamagedTunnel, "Damaged Tunnel",
                "Oxygen is falling. Crawl through the pipe, climb the wall on the YELLOW holds and get out before the tunnel collapses. " +
                "Press A (or Q) to use a health portion.",
                cp, entry, 390f, ctx.bank.musicDamaged, ctx.env[S4], ctx.eventLights[S4].ToArray(), hint, "the yellow holds");
        }

        // ================================================================== Section 5: Exit

        private static void BuildS5(BuildContext ctx, ConfinedSection sec)
        {
            Transform gp = ctx.gameplay[S5];
            Transform env = ctx.env[S5].transform;
            Transform cp = Make("Checkpoint", sec.transform, U(-10f, 195.6f, 0f), Face(0f, 1f)).transform;
            ZoneVolume entry = Zone(sec.transform, "EntryZone", -11.2f, 194.9f, 0f, -8.8f, 197f, 3f);
            GameObject hint = HintLight(ctx, S5, "LostHint", U(-10f, 216.4f, 8.3f));

            // Outside lights stay off until the door opens (no shadows: they would shine through the stairwell walls).
            List<Light> day = new List<Light>();
            foreach (string n in new[] { "L_Sun", "L_Doorway_Daylight", "L_FloodLight0", "L_FloodLight1", "L_Truck_Beacon", "L_Truck_Headlight-1", "L_Truck_Headlight1" })
            {
                Light l = ctx.L(S5, n);
                if (l == null) continue;
                day.Add(l);
                ctx.eventLights[S5].Add(l);
            }

            // Exit door with push bar
            Transform leaf = ctx.Find(S5, "ExitDoor_Leaf");
            if (leaf != null)
            {
                List<Transform> parts = new List<Transform> { leaf, ctx.Find(S5, "ExitDoor_PushBar"), ctx.Find(S5, "ExitDoor_Sign"), ctx.Find(S5, "ExitDoor_SignText") };
                parts.AddRange(ctx.StartsWith(S5, "ExitDoor_PushBarMount"));
                Vector3 pivot = U(-9.3f, 216.93f, 7.2f);
                Transform pv = Group("ExitDoorPivot", env, pivot, Quaternion.identity, parts);
                ClearStatic(pv);
                float ang = SwingAngle(pivot, U(-10f, 216.93f, 8.3f), 105f, 0f, 1f);
                HingedDoor hd = pv.gameObject.AddComponent<HingedDoor>();
                hd.EditorConfigure(pv, Vector3.up, ang, 2.4f, leaf.GetComponents<Collider>());

                Transform bar = ctx.Find(S5, "ExitDoor_PushBar");
                WorldButton wb = null;
                if (bar != null)
                {
                    RemoveColliders(bar);
                    BoxFromBounds(bar.gameObject, 0.12f);
                    wb = Btn(ctx, bar.gameObject, null, Color.white, true, true);
                }
                List<Light> leaks = new List<Light>();
                List<GameObject> hide = new List<GameObject>();
                foreach (Transform t in ctx.StartsWith(S5, "ExitDoor_LightLeak")) { ClearStatic(t); hide.Add(t.gameObject); }
                AudioSource birds = Src3D(env, "Out_Birds", U(-10f, 235f, 10f), ctx.bank.forestBirds, 0.55f, true, false, 4f, 40f);
                AudioSource wind = Src3D(env, "Out_Wind", U(-10f, 222f, 9f), ctx.bank.windOutside, 0.45f, true, false, 3f, 30f);
                AudioSource truck = Src3D(env, "Out_TruckIdle", U(-8.4f, 265f, 8.6f), ctx.bank.truckIdle, 0.7f, true, false, 3f, 40f);
                GameObject exitGo = Make("ExitPushDoor", gp, pivot, Quaternion.identity);
                exitGo.AddComponent<ExitPushDoor>().EditorConfigure(wb, bar, hd, day.ToArray(), new[] { birds, wind, truck }, hide.ToArray());
                Label(env, "PushBarHint", U(-10f, 216.7f, 7.75f), Face(0f, 1f), "PUSH BAR TO OPEN", 0.5f, 0.07f);
            }

            // Last look
            Transform fig = FigureGroup(ctx, S5, "Figure_S5", "Figure_S5_", U(-10f, 211.5f, 0f), new[] { "L_Figure_S5_Under" });
            if (fig != null) Figure(ctx, S5, fig, -12.3f, 213.9f, 6.8f, -7.7f, 216.8f, 9.6f, null);

            Scare(ctx, S5, "Scare_KnockBelow", -12.3f, 207.1f, 4.4f, -7.7f, 209.1f, 7f, ScareEvent.Kind.OnEnter, null, 0.8f, "metalKnock",
                U(-10f, 203f, 1f), 0.8f, false, 0f, null, null, null, null, Vector3.zero, null);
            for (int k = 0; k < 4; k++) Flicker(ctx, S5, ctx.L(S5, "L_Corridor" + k));

            // Completion at the evac truck
            GameObject done = Make("EvacTruck_Completion", gp, U(-9f, 262f, 8.4f), Quaternion.identity);
            ZoneVolume dz = done.AddComponent<ZoneVolume>();
            dz.ConfigureZone(Vector3.zero, SZ(8f, 8f, 4f));
            done.AddComponent<CompletionZone>();

            Src3D(env, "Amb_Buzz_Corridor", U(-10f, 200f, 2.5f), ctx.bank.fluorescentBuzz, 0.25f, true, true, 1.5f, 8f);
            Src3D(env, "Amb_Shaft", U(-10f, 211f, 5f), ctx.bank.ventilationHum, 0.25f, true, true, 2f, 14f);

            sec.EditorConfigure(SectionId.Exit, "Exit",
                "Follow the green EXIT signs up the stairs. At the top, push the bar on the door.",
                cp, entry, 0f, null, ctx.env[S5], ctx.eventLights[S5].ToArray(), hint, "the green EXIT signs");
        }

        // ================================================================== helpers

        internal static Vector3 SZ(float x, float y, float z)
        {
            Vector3 v = UD(x, y, z) * s_scale;
            return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        }

        private static ZoneVolume Zone(Transform parent, string name, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            Box(x0, y0, z0, x1, y1, z1, out Vector3 c, out Vector3 s);
            GameObject go = Make(name, parent, c, Quaternion.identity);
            ZoneVolume z = go.AddComponent<ZoneVolume>();
            z.ConfigureZone(Vector3.zero, s);
            EditorUtility.SetDirty(z);
            return z;
        }

        private static void Crouch(Transform parent, string name, TightSpaceKind kind, float x0, float y0, float z0, float x1, float y1, float z1,
            float floorZ, float eye, float speed, float tight)
        {
            Box(x0, y0, z0, x1, y1, z1, out Vector3 c, out Vector3 s);
            GameObject go = Make(name, parent, c, Quaternion.identity);
            go.AddComponent<CrouchZone>().EditorConfigure(kind, Vector3.zero, s, eye, U(0f, 0f, floorZ).y, speed, tight);
        }

        private static GameObject HintLight(BuildContext ctx, int s, string name, Vector3 pos)
        {
            GameObject go = Make(name, ctx.gameplay[s], pos, Quaternion.identity);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = Amber; l.range = 4f; l.intensity = 2f; l.shadows = LightShadows.None;
            Prim(PrimitiveType.Sphere, "Glow", go.transform, pos, Quaternion.identity, Vector3.one * 0.08f, ctx.hintMat, false);
            go.SetActive(false);
            return go;
        }

        private static Light EventLight(BuildContext ctx, int s, string name, Vector3 pos, Color c, float range, float intensity, bool on)
        {
            GameObject go = Make(name, ctx.env[s].transform, pos, Quaternion.identity);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            l.enabled = on;
            ctx.eventLights[s].Add(l);
            return l;
        }

        private static Light NearestLight(BuildContext ctx, int s, float bx, float by, float bz, Light exclude = null)
        {
            Vector3 p = U(bx, by, bz);
            Light best = null; float bd = float.MaxValue;
            foreach (Light l in ctx.lights[s].Values)
            {
                if (l == exclude || l.type == LightType.Directional) continue;
                float d = (l.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = l; }
            }
            return best;
        }

        private static Light[] Lights(BuildContext ctx, int s, params Light[] ls)
        {
            List<Light> r = new List<Light>();
            foreach (Light l in ls) if (l != null) { r.Add(l); if (!ctx.eventLights[s].Contains(l)) ctx.eventLights[s].Add(l); }
            return r.ToArray();
        }

        private static void Flicker(BuildContext ctx, int s, Light l)
        {
            if (l == null) return;
            if (l.GetComponent<LampFlicker>() != null) return;
            AudioSource buzz = l.gameObject.AddComponent<AudioSource>();
            buzz.clip = ctx.bank.fluorescentBuzz; buzz.loop = true; buzz.playOnAwake = buzz.clip != null; buzz.volume = 0.25f;
            buzz.spatialBlend = 1f; buzz.minDistance = 0.8f; buzz.maxDistance = 6f;
            l.gameObject.AddComponent<LampFlicker>().EditorConfigure(l, null, buzz);
            if (!ctx.eventLights[s].Contains(l)) ctx.eventLights[s].Add(l);
        }

        private static void Scare(BuildContext ctx, int s, string name, float x0, float y0, float z0, float x1, float y1, float z1,
            ScareEvent.Kind kind, Transform look, float delay, string clip, Vector3 soundPos, float vol, bool stinger, float flicker,
            Light[] off, GameObject show, GameObject hide, Transform move, Vector3 offset, string toast,
            Vector3? zoneCenter = null, Vector3? zoneSize = null)
        {
            Transform gp = ctx.gameplay[s];
            ZoneVolume z;
            if (zoneCenter.HasValue)
            {
                GameObject zg = Make(name + "_Zone", gp, zoneCenter.Value, Quaternion.identity);
                z = zg.AddComponent<ZoneVolume>();
                z.ConfigureZone(Vector3.zero, zoneSize.Value);
            }
            else z = Zone(gp, name + "_Zone", x0, y0, z0, x1, y1, z1);
            GameObject go = Make(name, gp, soundPos, Quaternion.identity);
            if (off != null) foreach (Light l in off) if (l != null && !ctx.eventLights[s].Contains(l)) ctx.eventLights[s].Add(l);
            go.AddComponent<ScareEvent>().EditorConfigure((SectionId)s, z, kind, look, delay, clip, go.transform, vol, stinger, flicker, off, show, hide, move, offset, toast);
        }

        private static void Clue(Transform parent, string name, float x0, float y0, float z0, float x1, float y1, float z1, Transform surface, string text)
        {
            ZoneVolume z = Zone(parent, name, x0, y0, z0, x1, y1, z1);
            z.gameObject.AddComponent<ClueMarker>().EditorConfigure(surface, text);
        }

        private static Transform FigureGroup(BuildContext ctx, int s, string name, string prefix, Vector3 pivot, string[] lightNames)
        {
            List<Transform> parts = ctx.StartsWith(s, prefix);
            if (s == S2) parts.RemoveAll(t => t.name.StartsWith("Figure_Bunker") || t.name.StartsWith("Figure_S"));
            if (parts.Count == 0) { Log.AppendLine("  (no figure parts for " + name + ")"); return null; }
            // keep only top-level parts (children move with their parent)
            parts.RemoveAll(t => parts.Contains(t.parent));
            Transform g = Group(name, ctx.env[s].transform, pivot, Quaternion.identity, parts);
            if (lightNames != null)
                foreach (string ln in lightNames)
                {
                    Light l = ctx.L(s, ln);
                    if (l != null) { l.transform.SetParent(g, true); }
                }
            ClearStatic(g);
            RemoveColliders(g);
            return g;
        }

        private static void Figure(BuildContext ctx, int s, Transform fig, float x0, float y0, float z0, float x1, float y1, float z1, Light[] dim)
        {
            ZoneVolume z = Zone(ctx.gameplay[s], fig.name + "_Trigger", x0, y0, z0, x1, y1, z1);
            Transform head = null;
            foreach (Transform t in fig.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith("Head")) { head = t; break; }
            List<Light> d = new List<Light>();
            if (dim != null) foreach (Light l in dim) if (l != null) { d.Add(l); if (!ctx.eventLights[s].Contains(l)) ctx.eventLights[s].Add(l); }
            GameObject go = Make(fig.name + "_Apparition", ctx.gameplay[s], fig.position, Quaternion.identity);
            go.AddComponent<FigureApparition>().EditorConfigure((SectionId)s, fig.gameObject, z, d.ToArray(), head, s == S5 ? 4f : 6f, s != S5);
        }

        private static float SwingAngle(Vector3 pivot, Vector3 doorCenter, float angle, float awayBx, float awayBy)
        {
            Vector3 away = UD(awayBx, awayBy, 0f);
            Vector3 r = doorCenter - pivot;
            float plus = Vector3.Dot(Quaternion.AngleAxis(angle, Vector3.up) * r, away);
            float minus = Vector3.Dot(Quaternion.AngleAxis(-angle, Vector3.up) * r, away);
            return plus >= minus ? angle : -angle;
        }

        private static void BoxFromBounds(GameObject go, float pad)
        {
            Bounds b = RendererBounds(go.transform);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.center = go.transform.InverseTransformPoint(b.center);
            Vector3 ls = go.transform.InverseTransformVector(b.size);
            bc.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)) + go.transform.InverseTransformVector(Vector3.one * pad).Abs();
        }

        private static Vector3 Abs(this Vector3 v) { return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }

        private static void MakeGrabbable(GameObject go, float pad)
        {
            if (go.GetComponent<Collider>() == null) BoxFromBounds(go, pad);
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            XRGrabInteractable g = go.AddComponent<XRGrabInteractable>();
            g.movementType = XRBaseInteractable.MovementType.Instantaneous;
            g.throwOnDetach = false;
            g.useDynamicAttach = true;
        }

        private static WorldButton Btn(BuildContext ctx, GameObject go, Renderer visual, Color idle, bool startOn, bool always)
        {
            if (go.GetComponent<Collider>() == null) BoxFromBounds(go, 0.03f);
            AudioSource a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = 1f; a.minDistance = 0.5f; a.maxDistance = 8f;
            WorldButton wb = go.AddComponent<WorldButton>();
            SerializedObject so = new SerializedObject(wb);
            so.FindProperty("visual").objectReferenceValue = visual;
            so.FindProperty("idleColor").colorValue = idle;
            so.FindProperty("hoverColor").colorValue = Color.Lerp(idle, Color.white, 0.45f);
            so.FindProperty("disabledColor").colorValue = Color.Lerp(idle, Color.black, 0.8f);
            so.FindProperty("pressedColor").colorValue = Color.white;
            so.FindProperty("startInteractable").boolValue = startOn;
            so.FindProperty("alwaysInteractable").boolValue = always;
            so.FindProperty("cooldownSeconds").floatValue = 0.5f;
            so.FindProperty("audioSource").objectReferenceValue = a;
            so.FindProperty("pressClip").objectReferenceValue = ctx.bank.buttonClick;
            so.ApplyModifiedPropertiesWithoutUndo();
            return wb;
        }

        private static void Label(Transform parent, string name, Vector3 pos, Quaternion rot, string text, float widthM, float heightM)
        {
            Canvas c = WorldCanvas(name, parent, new Vector2(widthM * 1000f, heightM * 1000f), 0.001f, false);
            c.transform.SetPositionAndRotation(pos, rot);
            Image bg = Panel(c.transform, "Background", new Color(0.02f, 0.02f, 0.02f, 0.75f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text(bg.transform, "Text", text, Mathf.Clamp(heightM * 1000f * 0.3f, 18f, 44f), TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.45f),
                Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f), FontStyles.Bold);
        }
    }
}
