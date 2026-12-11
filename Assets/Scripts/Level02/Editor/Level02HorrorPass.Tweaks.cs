using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02HorrorPass
    {
        // ================================================================== follow-up tweaks: CRTs, exit door, stairs

        private static void BuildTweaks()
        {
            _log.AppendLine("\n--- tweaks");
            BuildMatrixScreens();
            BuildExitDoorGrip();
            BuildStairLighting();
            BuildTutorialLighting();
        }

        /// <summary>The four control-room CRTs get live green code rain that tears and flashes red errors.</summary>
        private static void BuildMatrixScreens()
        {
            Transform g = Group("S3_MatrixScreens");
            Material black = LitMaterial("L2_CRTBlack", new Color(0.01f, 0.02f, 0.01f), 0.9f, null, null, new Color(0.0f, 0.05f, 0.015f));
            int n = 0;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < 4; i++)
            {
                Transform scr = Find("CR_CRT" + i + "_Screen");
                if (scr == null) continue;
                Renderer r = scr.GetComponent<Renderer>();
                if (r != null) { Undo.RecordObject(r, "crt"); r.sharedMaterial = black; }
                Bounds b = r != null ? r.bounds : new Bounds(scr.position, new Vector3(0.01f, 0.33f, 0.42f));

                // the screens face -x (the player stands on the -x side looking +x)
                GameObject cv = new GameObject("CRT" + i + "_Matrix", typeof(RectTransform), typeof(Canvas));
                Undo.RegisterCreatedObjectUndo(cv, "matrix");
                cv.transform.SetParent(g, false);
                cv.transform.SetPositionAndRotation(new Vector3(b.min.x - 0.004f, b.center.y, b.center.z), Quaternion.Euler(0f, 90f, 0f));
                cv.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                RectTransform rt = (RectTransform)cv.transform;
                rt.sizeDelta = new Vector2(b.size.z * 1000f, b.size.y * 1000f);
                cv.transform.localScale = Vector3.one * 0.001f;

                Image bg = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
                Undo.RegisterCreatedObjectUndo(bg.gameObject, "bg");
                bg.transform.SetParent(cv.transform, false);
                bg.rectTransform.sizeDelta = rt.sizeDelta;
                bg.color = new Color(0f, 0.035f, 0.01f, 1f);
                bg.raycastTarget = false;

                TextMeshProUGUI t = new GameObject("Code", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                Undo.RegisterCreatedObjectUndo(t.gameObject, "code");
                t.transform.SetParent(cv.transform, false);
                t.rectTransform.sizeDelta = rt.sizeDelta - new Vector2(16f, 12f);
                t.fontSize = 24f; t.lineSpacing = -18f;
                t.alignment = TextAlignmentOptions.TopLeft; t.color = new Color(0.25f, 1f, 0.4f);
                t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Truncate;
                t.richText = true; t.raycastTarget = false;
                t.text = "<mspace=0.6em>BOOT...";

                MatrixScreen m = cv.AddComponent<MatrixScreen>();
                m.EditorConfigure(t, t.rectTransform);
                EditorUtility.SetDirty(m);
                sum += b.center; n++;
            }
            if (n > 0)
            {
                Light l = PointLight(g, "CRT_Glow", sum / n + new Vector3(-0.6f, 0.1f, 0f), new Color(0.3f, 1f, 0.45f), 0.9f, 3.2f);
                _log.AppendLine("  " + n + " CRTs now run matrix code rain with glitches + green glow " + l.name);
            }
            else _log.AppendLine("  WARN: no CR_CRT*_Screen found");
        }

        /// <summary>The final door opens when the player points at it and presses grip (or trigger), or touches it.</summary>
        private static void BuildExitDoorGrip()
        {
            Transform leaf = Find("ExitDoor_Leaf");
            Transform exitGo = Find("ExitPushDoor");
            ExitPushDoor door = exitGo != null ? exitGo.GetComponent<ExitPushDoor>() : null;
            if (leaf == null || door == null) { _log.AppendLine("  WARN: exit door not found"); return; }
            Transform g = Group("S5_ExitDoorGrip");
            Bounds lb = RendererBounds(leaf.gameObject);

            // door-sized target on the player's (+z) side of the leaf
            GameObject panel = Make("ExitDoor_GripTarget", g, new Vector3(lb.center.x, lb.center.y, lb.max.z + 0.05f), Quaternion.identity);
            BoxCollider bc = panel.AddComponent<BoxCollider>();
            bc.size = new Vector3(lb.size.x, lb.size.y, 0.08f);
            panel.AddComponent<XRSimpleInteractable>();
            WorldButton wb = panel.AddComponent<WorldButton>();
            SerializedObject so = new SerializedObject(wb);
            so.FindProperty("alwaysInteractable").boolValue = true;
            so.FindProperty("startInteractable").boolValue = true;
            so.FindProperty("touchRadius").floatValue = 0.75f;
            so.ApplyModifiedPropertiesWithoutUndo();
            Undo.RecordObject(door, "exit");
            door.EditorSetExtraTriggers(new[] { wb });
            EditorUtility.SetDirty(door);

            // light the door so it reads as the way out
            PointLight(g, "ExitDoor_Spot", new Vector3(lb.center.x, lb.max.y + 0.25f, lb.max.z + 0.9f), new Color(1f, 0.85f, 0.6f), 4f, 4.5f);
            Renderer leafR = leaf.GetComponent<Renderer>();
            if (leafR != null)
            {
                Undo.RecordObject(leafR, "door");
                leafR.sharedMaterial = LitMaterial("L2_ExitDoorPaint", new Color(0.32f, 0.42f, 0.36f), 0.35f, null, null, new Color(0.1f, 0.14f, 0.12f));
            }

            // clearer guide, raised to eye level above the push bar
            Transform hint = Find("PushBarHint");
            if (hint != null)
            {
                Undo.RecordObject(hint, "hint");
                hint.position = new Vector3(lb.center.x, lb.max.y - 0.45f, lb.max.z + 0.14f);
                RectTransform hr = hint as RectTransform;
                if (hr != null && hr.rect.width > 0f) hint.localScale = Vector3.one * (1.2f / hr.rect.width); // 1.2 m wide, absolute so reruns don't grow it
                foreach (TMP_Text t in hint.GetComponentsInChildren<TMP_Text>(true))
                {
                    Undo.RecordObject(t, "hint");
                    t.text = "POINT AT THE DOOR\nAND PRESS GRIP";
                    t.enableAutoSizing = true; t.fontSizeMin = 8f; t.fontSizeMax = 60f;
                    t.color = new Color(1f, 0.85f, 0.3f);
                    EditorUtility.SetDirty(t);
                }
            }
            _log.AppendLine("  exit door: door-sized grip/ray target (or touch within 0.75 m) opens it; door lit; hint reworded");
        }

        /// <summary>Glowing step edges and a lamp per flight and landing on the stair up to the exit.</summary>
        private static void BuildStairLighting()
        {
            Transform g = Group("S5_StairLights");
            Material glow = LitMaterial("L2_StairNoseGlow", new Color(1f, 0.78f, 0.15f), 0.4f, null, null, new Color(1f, 0.7f, 0.1f) * 1.6f);
            int noses = 0;
            foreach (Transform t in _byName.Where(kv => kv.Key.StartsWith("Flight") && kv.Key.Contains("TreadNose")).Select(kv => kv.Value))
            {
                Renderer r = t.GetComponent<Renderer>();
                if (r == null) continue;
                Undo.RecordObject(r, "nose");
                r.sharedMaterial = glow;
                noses++;
            }
            Color warm = new Color(1f, 0.82f, 0.6f);
            PointLight(g, "Stair_F1", new Vector3(8.75f, 2.9f, -211.5f), warm, 1.6f, 4.5f);
            PointLight(g, "Stair_L1", new Vector3(10f, 4.2f, -215.2f), warm, 1.6f, 4.5f);
            PointLight(g, "Stair_F2", new Vector3(11.25f, 5.2f, -211.5f), warm, 1.6f, 4.5f);
            PointLight(g, "Stair_L2", new Vector3(10f, 6.6f, -208.1f), warm, 1.6f, 4.5f);
            PointLight(g, "Stair_F3", new Vector3(8.75f, 7.6f, -211.5f), warm, 1.6f, 4.5f);
            _log.AppendLine("  stairs: " + noses + " step edges glow, 5 lamps over flights and landings");
        }

        /// <summary>Brighter, neutral-white tutorial room. Stays at 3 lamps so the step highlight lights still fit
        /// URP's 4-lights-per-object limit on Quest.</summary>
        private static void BuildTutorialLighting()
        {
            Transform room = Find("BriefingRoom");
            if (room == null) { _log.AppendLine("  WARN: no BriefingRoom"); return; }
            int lamps = 0;
            foreach (Light l in room.GetComponentsInChildren<Light>(true))
            {
                if (!l.name.StartsWith("WarmLight")) continue;
                Undo.RecordObject(l, "lamp");
                l.color = new Color(1f, 0.95f, 0.88f);
                l.intensity = 5.5f; l.range = 11f;
                l.shadows = LightShadows.None;
                Undo.RecordObject(l.transform, "lamp");
                Vector3 p = l.transform.position; p.y = 2.5f; l.transform.position = p;
                Transform fix = l.transform.Find("Fixture");
                if (fix != null) { Undo.RecordObject(fix, "fixture"); Vector3 f = fix.position; f.y = 2.98f; fix.position = f; }
                lamps++;
            }
            // the ceiling borrows red-tinted baked probes; light it from its own panels instead
            Transform ceil = room.Find("Ceiling");
            Material ceilM = AssetDatabase.LoadAssetAtPath<Material>(GenDir + "/L2_TutCeilingTex.mat");
            if (ceilM != null) { ceilM.SetColor("_EmissionColor", new Color(1.3f, 1.33f, 1.4f) * 0.6f); EditorUtility.SetDirty(ceilM); }
            foreach (Transform c in new[] { ceil, room.Find("Vestibule_Ceiling") })
            {
                Renderer r = c != null ? c.GetComponent<Renderer>() : null;
                if (r == null) continue;
                Undo.RecordObject(r, "ceil");
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            }
            Material fixM = AssetDatabase.LoadAssetAtPath<Material>("Assets/Env/ConfinedSpaces/Materials/L2_TutFixture.mat");
            if (fixM != null && fixM.HasProperty("_EmissionColor")) { fixM.EnableKeyword("_EMISSION"); fixM.SetColor("_EmissionColor", new Color(1f, 0.96f, 0.9f) * 3f); EditorUtility.SetDirty(fixM); }
            // the real light source: a neutral hand-made light probe for the room and the player's hands inside it
            RoomAmbient amb = room.GetComponent<RoomAmbient>();
            if (amb == null) amb = Undo.AddComponent<RoomAmbient>(room.gameObject);
            SerializedObject so = new SerializedObject(amb);
            so.FindProperty("ambient").colorValue = new Color(0.85f, 0.86f, 0.9f);
            so.FindProperty("ceilingIntensity").floatValue = 1.3f;
            so.ApplyModifiedProperties();
            _log.AppendLine("  tutorial room: RoomAmbient (neutral probe lighting, realtime point lights are off in the Quest URP config); " + lamps + " lamps neutral white, brighter, lowered; ceiling self-lit, brighter fixtures and wall panels");
        }

        private static Light PointLight(Transform parent, string name, Vector3 pos, Color c, float intensity, float range)
        {
            GameObject go = Make(name, parent, pos, Quaternion.identity);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }
    }
}
