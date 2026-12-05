using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02Builder
    {
        private const string XrOriginPrefab = "Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab";

        private static void BuildSystems(BuildContext ctx)
        {
            ctx.fadeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Level1/M_Fade.mat");
            if (ctx.fadeMat == null) ctx.fadeMat = SimpleMat("L2_Fade", Color.black, true, 0f, true);
            ctx.tintMat = SimpleMat("L2_WhiteTint", new Color(1f, 0.98f, 0.94f, 0f), true, 0f, true);
            ctx.hintMat = SimpleMat("L2_HintGlow", new Color(1f, 0.75f, 0.25f), true);
            ctx.medMat = SimpleMat("L2_MedKit", new Color(0.92f, 0.92f, 0.9f), false, 0.15f);
            ctx.panelMat = SimpleMat("L2_DarkPanel", new Color(0.08f, 0.085f, 0.09f), false);
            ctx.batteryMat = SimpleMat("L2_BatteryCell", new Color(0.95f, 0.7f, 0.1f), false, 1.2f);
            ctx.safeFloorMat = SimpleMat("L2_SafeRoomFloor", new Color(0.55f, 0.47f, 0.38f), false);
            ctx.safeWallMat = SimpleMat("L2_SafeRoomWall", new Color(0.86f, 0.82f, 0.74f), false);

            GameObject root = ctx.levelRoot;
            ctx.systems = new GameObject("Systems").transform;
            ctx.systems.SetParent(root.transform, false);
            ctx.sectionsRoot = new GameObject("Sections").transform;
            ctx.sectionsRoot.SetParent(root.transform, false);

            BuildPlayer(ctx);
            BuildAudio(ctx);
            BuildSafeRoom(ctx);

            // Inventory
            ctx.inventory = Make("Inventory", ctx.systems, Vector3.zero, Quaternion.identity).AddComponent<ConfinedInventory>();

            // Fade (shared Level 1 component)
            GameObject fadeGo = Make("FadeOverlay", ctx.systems, Vector3.zero, Quaternion.identity);
            ctx.fade = fadeGo.AddComponent<FadeOverlay>();
            SerializedObject fso = new SerializedObject(ctx.fade);
            fso.FindProperty("fadeMaterial").objectReferenceValue = ctx.fadeMat;
            fso.FindProperty("quadDistance").floatValue = 0.2f;
            fso.FindProperty("quadSize").floatValue = 2f;
            fso.ApplyModifiedPropertiesWithoutUndo();

            // Fall handling (shared Level 1 component): one option, "Checkpoint", moved by the director per section.
            GameObject fallGo = Make("FallDeath", ctx.systems, Vector3.zero, Quaternion.identity);
            FallDeath fall = fallGo.AddComponent<FallDeath>();
            Transform cp = Make("Checkpoint", fallGo.transform, U(0f, 2.2f, 0f), Face(0f, 1f)).transform;
            fall.EditorConfigure(new List<FallDeath.RespawnOption> { new FallDeath.RespawnOption { label = "Checkpoint", point = cp } }, ctx.safeRoomPoint, ctx.fade);
            SerializedObject fdso = new SerializedObject(fall);
            fdso.FindProperty("deathFallHeight").floatValue = 4.5f;
            fdso.FindProperty("killY").floatValue = U(0f, 0f, -20f).y;
            fdso.FindProperty("respawnedMessage").stringValue = "You are back at the checkpoint. Take a slow breath and continue when you are ready.";
            fdso.ApplyModifiedPropertiesWithoutUndo();

            BuildInstructionPanel(ctx);
            BuildDialog(ctx);
            BuildWristHud(ctx);
            BuildWhiteTint(ctx);
            Log.AppendLine("Systems: player rig, audio, safe room, inventory, fade, fall handling, instruction panel, dialog, wrist HUD, whiteout.");
        }

        // ------------------------------------------------------------------ player

        private static void BuildPlayer(BuildContext ctx)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(XrOriginPrefab);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ctx.levelRoot.scene);
            inst.transform.position = U(0f, 2.2f, 0f);
            inst.transform.rotation = Face(0f, 1f);

            Transform origin = null;
            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
                if (t.name == "XR Origin (XR Rig)") { origin = t; break; }
            if (origin == null) origin = inst.transform;
            ctx.xrOrigin = origin;

            Camera cam = origin.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                cam.nearClipPlane = 0.03f;
                cam.farClipPlane = 220f;
                ctx.head = cam.transform;
            }
            ctx.leftHand = origin.Find("Camera Offset/Left Controller");
            ctx.rightHand = origin.Find("Camera Offset/Right Controller");
            Transform locomotion = origin.Find("Locomotion");

            PlayerRig rig = origin.GetComponent<PlayerRig>();
            if (rig == null) rig = origin.gameObject.AddComponent<PlayerRig>();
            SerializedObject so = new SerializedObject(rig);
            so.FindProperty("rigRoot").objectReferenceValue = origin;
            if (cam != null) so.FindProperty("headCamera").objectReferenceValue = cam;
            if (locomotion != null) so.FindProperty("locomotionRoot").objectReferenceValue = locomotion.gameObject;
            if (ctx.leftHand != null) so.FindProperty("leftHand").objectReferenceValue = ctx.leftHand;
            if (ctx.rightHand != null) so.FindProperty("rightHand").objectReferenceValue = ctx.rightHand;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (origin.GetComponent<CrouchController>() == null) origin.gameObject.AddComponent<CrouchController>();

            // Oxygen / health (Section 4)
            Make("OxygenVitals", ctx.systems, Vector3.zero, Quaternion.identity).AddComponent<OxygenVitals>();

            // Flashlight on the left hand
            if (ctx.leftHand != null)
            {
                GameObject fl = Make("Flashlight", ctx.leftHand, ctx.leftHand.position, ctx.leftHand.rotation);
                fl.transform.localPosition = new Vector3(0f, -0.015f, 0.06f);
                fl.transform.localRotation = Quaternion.identity;
                GameObject body = Prim(PrimitiveType.Cylinder, "Body", fl.transform, fl.transform.position, fl.transform.rotation * Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(0.028f, 0.06f, 0.028f), SimpleMat("L2_FlashlightBody", new Color(0.12f, 0.12f, 0.13f), false), false);
                body.transform.localPosition = new Vector3(0f, 0f, -0.04f);
                GameObject lens = Prim(PrimitiveType.Cylinder, "Lens", fl.transform, fl.transform.position, fl.transform.rotation * Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(0.03f, 0.004f, 0.03f), SimpleMat("L2_FlashlightLens", new Color(1f, 0.93f, 0.8f), false, 2f), false);
                lens.transform.localPosition = new Vector3(0f, 0f, 0.021f);
                GameObject spotGo = Make("Beam", fl.transform, fl.transform.position, fl.transform.rotation);
                spotGo.transform.localPosition = new Vector3(0f, 0f, 0.03f);
                Light spot = spotGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.spotAngle = 52f;
                spot.innerSpotAngle = 22f;
                spot.range = 11f;
                spot.intensity = 2.6f;
                spot.color = new Color(1f, 0.95f, 0.85f);
                spot.shadows = LightShadows.None;
                spot.lightmapBakeType = LightmapBakeType.Realtime;
                Flashlight f = fl.AddComponent<Flashlight>();
                f.EditorConfigure(spot, lens.GetComponent<Renderer>());
            }

            // Make sure UI can be clicked with the controller rays.
            // (new objects go into the Level02 scene: it is the active scene during the build)
            if (inst.GetComponentInChildren<EventSystem>(true) == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
            if (inst.GetComponentInChildren<XRInteractionManager>(true) == null)
                new GameObject("XR Interaction Manager", typeof(XRInteractionManager));
            Log.AppendLine("Player: XR Origin prefab + PlayerRig + CrouchController + left-hand flashlight.");
        }

        // ------------------------------------------------------------------ audio

        private static void BuildAudio(BuildContext ctx)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Audio")) AssetDatabase.CreateFolder("Assets", "Audio");
            if (!AssetDatabase.IsValidFolder(AudioDir)) AssetDatabase.CreateFolder("Assets/Audio", "Confined");
            string bankPath = AudioDir + "/ConfinedAudioBank.asset";
            ConfinedAudioBank bank = AssetDatabase.LoadAssetAtPath<ConfinedAudioBank>(bankPath);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<ConfinedAudioBank>();
                AssetDatabase.CreateAsset(bank, bankPath);
            }
            // Fill empty slots from files named after the slot (e.g. Assets/Audio/Confined/figureHum.wav).
            int filled = 0, missing = 0;
            StringBuilderList miss = new StringBuilderList();
            foreach (FieldInfo f in typeof(ConfinedAudioBank).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(AudioClip))
                {
                    AudioClip cur = (AudioClip)f.GetValue(bank);
                    if (cur == null) cur = FindClip(f.Name);
                    if (cur != null) { f.SetValue(bank, cur); filled++; } else { missing++; miss.Add(f.Name); }
                }
                else if (f.FieldType == typeof(AudioClip[]))
                {
                    AudioClip[] cur = (AudioClip[])f.GetValue(bank);
                    if (cur == null || cur.Length == 0)
                    {
                        List<AudioClip> list = new List<AudioClip>();
                        foreach (string g in AssetDatabase.FindAssets("t:AudioClip " + f.Name, new[] { AudioDir }))
                        {
                            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g));
                            if (c != null && c.name.StartsWith(f.Name)) list.Add(c);
                        }
                        f.SetValue(bank, list.ToArray());
                    }
                }
            }
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            ctx.bank = bank;
            Log.AppendLine("Audio bank: " + filled + " clips set, " + missing + " empty" + (missing > 0 ? " (" + miss + ")" : ""));

            GameObject go = Make("Audio", ctx.systems, Vector3.zero, Quaternion.identity);
            AudioSource musicA = Src2D(go, "MusicA", true);
            AudioSource musicB = Src2D(go, "MusicB", true);
            AudioSource breathing = Src2D(go, "Breathing", true);
            AudioSource heartbeat = Src2D(go, "Heartbeat", true);
            AudioSource oneShot = Src2D(go, "OneShot2D", false);
            AudioSource steps = Src2D(go, "Footsteps", false);
            ConfinedAudio ca = go.AddComponent<ConfinedAudio>();
            SerializedObject so = new SerializedObject(ca);
            so.FindProperty("bank").objectReferenceValue = bank;
            so.FindProperty("musicA").objectReferenceValue = musicA;
            so.FindProperty("musicB").objectReferenceValue = musicB;
            so.FindProperty("breathing").objectReferenceValue = breathing;
            so.FindProperty("heartbeat").objectReferenceValue = heartbeat;
            so.FindProperty("oneShot2D").objectReferenceValue = oneShot;
            so.FindProperty("footstepSource").objectReferenceValue = steps;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private class StringBuilderList : List<string> { public override string ToString() { return string.Join(", ", this); } }

        private static AudioClip FindClip(string slot)
        {
            foreach (string g in AssetDatabase.FindAssets("t:AudioClip " + slot, new[] { AudioDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == slot) return AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            }
            return null;
        }

        private static AudioSource Src2D(GameObject parent, string name, bool loop)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent.transform, false);
            AudioSource s = g.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        internal static AudioSource Src3D(Transform parent, string name, Vector3 pos, AudioClip clip, float volume, bool loop, bool playOnAwake, float minD = 1.5f, float maxD = 16f)
        {
            GameObject g = Make(name, parent, pos, Quaternion.identity);
            AudioSource s = g.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = playOnAwake && clip != null;
            s.volume = volume;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minD;
            s.maxDistance = maxD;
            s.dopplerLevel = 0f;
            return s;
        }

        // ------------------------------------------------------------------ safe room

        private static void BuildSafeRoom(BuildContext ctx)
        {
            // A warm, plain, quiet room away from the level (pause menu > Leave to safe room).
            Vector3 c = U(0f, -40f, 0f);
            Transform room = Make("SafeRoom", ctx.levelRoot.transform, c, Face(0f, 1f)).transform;
            Quaternion r = room.rotation;
            Prim(PrimitiveType.Cube, "Floor", room, c + Vector3.down * 0.05f, r, new Vector3(6f, 0.1f, 6f), ctx.safeFloorMat, true);
            Prim(PrimitiveType.Cube, "Ceiling", room, c + Vector3.up * 3.05f, r, new Vector3(6f, 0.1f, 6f), ctx.safeWallMat, true);
            Prim(PrimitiveType.Cube, "WallN", room, c + room.forward * 3f + Vector3.up * 1.5f, r, new Vector3(6f, 3f, 0.1f), ctx.safeWallMat, true);
            Prim(PrimitiveType.Cube, "WallS", room, c - room.forward * 3f + Vector3.up * 1.5f, r, new Vector3(6f, 3f, 0.1f), ctx.safeWallMat, true);
            Prim(PrimitiveType.Cube, "WallE", room, c + room.right * 3f + Vector3.up * 1.5f, r, new Vector3(0.1f, 3f, 6f), ctx.safeWallMat, true);
            Prim(PrimitiveType.Cube, "WallW", room, c - room.right * 3f + Vector3.up * 1.5f, r, new Vector3(0.1f, 3f, 6f), ctx.safeWallMat, true);
            Prim(PrimitiveType.Cube, "Bench", room, c + room.forward * 2.2f + Vector3.up * 0.22f, r, new Vector3(1.6f, 0.44f, 0.45f), ctx.safeFloorMat, true);
            // "window" of soft daylight
            Prim(PrimitiveType.Quad, "Window", room, c + room.forward * 2.94f + Vector3.up * 1.7f, r, new Vector3(2.2f, 1.1f, 1f),
                SimpleMat("L2_SafeWindow", new Color(0.75f, 0.88f, 1f), true), false);
            GameObject lg = Make("WarmLight", room, c + Vector3.up * 2.6f, Quaternion.identity);
            Light l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.range = 9f; l.intensity = 1.6f; l.color = new Color(1f, 0.86f, 0.68f); l.shadows = LightShadows.None;
            ctx.safeRoomPoint = Make("SafeRoomPoint", room, c, r).transform;
            if (ctx.bank != null && ctx.bank.forestBirds != null)
                Src3D(room, "Birds", c + room.forward * 2.8f + Vector3.up * 1.8f, ctx.bank.forestBirds, 0.25f, true, true, 2f, 10f);
        }

        // ------------------------------------------------------------------ UI helpers

        internal static Canvas WorldCanvas(string name, Transform parent, Vector2 sizePx, float scale, bool interactive)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Canvas c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = sizePx;
            rt.localScale = Vector3.one * scale;
            if (interactive)
            {
                go.AddComponent<TrackedDeviceGraphicRaycaster>();
                go.AddComponent<GraphicRaycaster>();
            }
            return c;
        }

        internal static Image Panel(Transform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offMin, Vector2 offMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = offMin; rt.offsetMax = offMax;
            Image img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        internal static TextMeshProUGUI Text(Transform parent, string name, string text, float size, TextAlignmentOptions align, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offMin, Vector2 offMax, FontStyles style = FontStyles.Normal)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = offMin; rt.offsetMax = offMax;
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        internal static Button UIButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 offMin, Vector2 offMax, float fontSize, out TextMeshProUGUI labelText)
        {
            Image img = Panel(parent, name, new Color(0.2f, 0.21f, 0.23f, 1f), anchorMin, anchorMax, offMin, offMax);
            Button b = img.gameObject.AddComponent<Button>();
            ColorBlock cb = b.colors;
            cb.normalColor = new Color(0.2f, 0.21f, 0.23f);
            cb.highlightedColor = new Color(0.95f, 0.72f, 0.25f);
            cb.pressedColor = new Color(1f, 0.85f, 0.5f);
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(0.12f, 0.12f, 0.12f, 0.6f);
            b.colors = cb;
            labelText = Text(img.transform, "Label", label, fontSize, TextAlignmentOptions.Center, new Color(0.96f, 0.95f, 0.92f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, FontStyles.Bold);
            return b;
        }

        private static FollowPanel AddFollow(GameObject go, float distance, float heightOffset)
        {
            FollowPanel f = go.AddComponent<FollowPanel>();
            SerializedObject so = new SerializedObject(f);
            so.FindProperty("distance").floatValue = distance;
            so.FindProperty("heightOffset").floatValue = heightOffset;
            so.ApplyModifiedPropertiesWithoutUndo();
            return f;
        }

        // ------------------------------------------------------------------ instruction panel (shared Level 1 component)

        private static void BuildInstructionPanel(BuildContext ctx)
        {
            Canvas c = WorldCanvas("InstructionPanel", ctx.systems, new Vector2(900f, 300f), 0.001f, false);
            c.transform.position = U(0f, 4f, 1.4f);
            CanvasGroup g = c.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f;
            Image bg = Panel(c.transform, "Background", new Color(0.03f, 0.03f, 0.035f, 0.82f), new Vector2(0f, 0.3f), Vector2.one, Vector2.zero, Vector2.zero);
            TextMeshProUGUI body = Text(bg.transform, "Body", "", 34f, TextAlignmentOptions.Center, new Color(0.97f, 0.93f, 0.85f),
                Vector2.zero, Vector2.one, new Vector2(30f, 18f), new Vector2(-30f, -18f));
            GameObject toastGo = new GameObject("Toast", typeof(RectTransform));
            toastGo.transform.SetParent(c.transform, false);
            RectTransform trt = (RectTransform)toastGo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = new Vector2(1f, 0.27f); trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            CanvasGroup tg = toastGo.AddComponent<CanvasGroup>();
            tg.alpha = 0f;
            Image tbg = Panel(toastGo.transform, "ToastBackground", new Color(0.35f, 0.24f, 0.05f, 0.85f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            TextMeshProUGUI toast = Text(tbg.transform, "ToastText", "", 28f, TextAlignmentOptions.Center, Color.white, Vector2.zero, Vector2.one, new Vector2(20f, 6f), new Vector2(-20f, -6f));
            AudioSource voice = c.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 0f;
            InstructionPanel ip = c.gameObject.AddComponent<InstructionPanel>();
            SerializedObject so = new SerializedObject(ip);
            so.FindProperty("bodyText").objectReferenceValue = body;
            so.FindProperty("toastText").objectReferenceValue = toast;
            so.FindProperty("toastGroup").objectReferenceValue = tg;
            so.FindProperty("voiceSource").objectReferenceValue = voice;
            so.ApplyModifiedPropertiesWithoutUndo();
            AddFollow(c.gameObject, 1.7f, -0.35f);
            ip.EditorBake(); // same guide card as Level 1 (replaces the plain layout above)
            ctx.instructions = new InstructionPanelRefs { panel = ip };
        }

        // ------------------------------------------------------------------ dialog

        private static void BuildDialog(BuildContext ctx)
        {
            Canvas c = WorldCanvas("Dialog", ctx.systems, new Vector2(1000f, 640f), 0.001f, true);
            c.transform.position = U(0f, 4f, 1.5f);
            c.sortingOrder = 10;
            c.gameObject.AddComponent<CanvasGroup>();
            Image bg = Panel(c.transform, "Background", new Color(0.04f, 0.04f, 0.05f, 0.94f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Panel(bg.transform, "Accent", new Color(0.95f, 0.7f, 0.2f), new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -8f), Vector2.zero);
            TextMeshProUGUI title = Text(bg.transform, "Title", "", 52f, TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.5f),
                new Vector2(0f, 0.8f), Vector2.one, new Vector2(30f, 0f), new Vector2(-30f, -20f), FontStyles.Bold);
            TextMeshProUGUI body = Text(bg.transform, "Body", "", 30f, TextAlignmentOptions.Center, new Color(0.95f, 0.94f, 0.9f),
                new Vector2(0f, 0.3f), new Vector2(1f, 0.8f), new Vector2(40f, 0f), new Vector2(-40f, 0f));
            Button[] buttons = new Button[4];
            TextMeshProUGUI[] labels = new TextMeshProUGUI[4];
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.03f + i * 0.2425f;
                buttons[i] = UIButton(bg.transform, "Button" + (i + 1), "Option", new Vector2(x0, 0.05f), new Vector2(x0 + 0.2225f, 0.24f), Vector2.zero, Vector2.zero, 32f, out labels[i]);
            }
            AudioSource click = c.gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false; click.spatialBlend = 0f;
            if (ctx.bank != null) click.clip = ctx.bank.buttonClick;
            FollowPanel follow = AddFollow(c.gameObject, 1.25f, -0.1f);
            ConfinedDialog d = c.gameObject.AddComponent<ConfinedDialog>();
            d.EditorConfigure(title, body, buttons, labels, follow, click);
            ctx.dialog = d;
        }

        // ------------------------------------------------------------------ wrist HUD

        private static void BuildWristHud(BuildContext ctx)
        {
            Transform parent = ctx.leftHand != null ? ctx.leftHand : ctx.systems;
            Canvas c = WorldCanvas("WristHud", parent, new Vector2(340f, 200f), 0.00042f, false);
            c.transform.localPosition = new Vector3(0f, 0.035f, -0.085f);
            c.transform.localRotation = Quaternion.Euler(62f, 0f, 0f);
            Image bg = Panel(c.transform, "Background", new Color(0.02f, 0.02f, 0.025f, 0.85f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            TextMeshProUGUI header = Text(bg.transform, "Header", "", 26f, TextAlignmentOptions.TopLeft, new Color(1f, 0.8f, 0.4f),
                new Vector2(0f, 0.78f), Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, -6f), FontStyles.Bold);
            TextMeshProUGUI status = Text(bg.transform, "Status", "", 22f, TextAlignmentOptions.TopLeft, new Color(0.95f, 0.82f, 0.35f),
                new Vector2(0f, 0.48f), new Vector2(1f, 0.78f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            TextMeshProUGUI objective = Text(bg.transform, "Objective", "", 19f, TextAlignmentOptions.TopLeft, new Color(0.92f, 0.92f, 0.9f),
                new Vector2(0f, 0.12f), new Vector2(1f, 0.48f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            objective.textWrappingMode = TextWrappingModes.Normal;
            objective.overflowMode = TextOverflowModes.Ellipsis;
            GameObject o2 = new GameObject("Oxygen", typeof(RectTransform));
            o2.transform.SetParent(bg.transform, false);
            RectTransform ort = (RectTransform)o2.transform;
            ort.anchorMin = new Vector2(0f, 0f); ort.anchorMax = new Vector2(1f, 0.11f); ort.offsetMin = new Vector2(12f, 6f); ort.offsetMax = new Vector2(-12f, 0f);
            Panel(o2.transform, "Track", new Color(0.15f, 0.15f, 0.15f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image fill = Panel(o2.transform, "Fill", new Color(0.35f, 0.85f, 1f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fill.fillAmount = 1f;
            o2.SetActive(false);
            ConfinedWristHud hud = c.gameObject.AddComponent<ConfinedWristHud>();
            hud.EditorConfigure(header, status, objective, fill, o2);
            ctx.hud = hud;
        }

        // ------------------------------------------------------------------ whiteout

        private static void BuildWhiteTint(BuildContext ctx)
        {
            Transform parent = ctx.head != null ? ctx.head : ctx.systems;
            GameObject q = Prim(PrimitiveType.Quad, "Whiteout", parent, parent.position + parent.forward * 0.22f, parent.rotation, new Vector3(2f, 2f, 1f), ctx.tintMat, false);
            q.transform.localPosition = new Vector3(0f, 0f, 0.22f);
            q.transform.localRotation = Quaternion.identity;
            Renderer r = q.GetComponent<Renderer>();
            r.enabled = false;
            ScreenTint st = q.AddComponent<ScreenTint>();
            st.EditorConfigure(r);
            ctx.tint = st;
        }
    }
}
