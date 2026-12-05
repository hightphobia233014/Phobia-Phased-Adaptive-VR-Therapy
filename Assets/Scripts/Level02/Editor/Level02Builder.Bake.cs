using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Level 02 > Bake Lighting (Quest).
    /// The builder leaves every light realtime so the scene works straight away. For Quest, the steady lamps in
    /// S1–S4 should be baked: this tool switches them to Baked, keeps every light a script drives (flicker, scares,
    /// figure dimming, beacons, daylight, the flashlight) and all S5 lights realtime, adds light probes so moving
    /// objects (doors, lever, pickups, hands) pick up the baked light, then starts an async bake.
    /// Re-runnable. Re-running "Build Scene" replaces the scene and undoes the bake.
    /// </summary>
    public static partial class Level02Builder
    {
        private const string ProbeRootName = "LightProbes";

        [MenuItem("Level 02/Bake Lighting (Quest)", priority = 2)]
        public static void BakeLightingMenu()
        {
            if (Lightmapping.isRunning)
            {
                EditorUtility.DisplayDialog("Bake Lighting", "A bake is already running.", "OK");
                return;
            }
            Scene s = SceneManager.GetActiveScene();
            if (s.path != ScenePath)
            {
                if (!EditorUtility.DisplayDialog("Bake Lighting",
                        "This opens " + ScenePath + ", switches the steady lamps in sections 1–4 to Baked, adds light probes " +
                        "and starts a lighting bake (it runs in the background and can take several minutes).", "Open and bake", "Cancel"))
                    return;
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                s = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            BakeLighting(s);
        }

        public static void BakeLighting(Scene s)
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("=== Level02 bake prep " + System.DateTime.Now + " ===");

            // Lights that scripts switch, dim or flicker must stay realtime.
            HashSet<Light> keep = new HashSet<Light>();
            foreach (GameObject root in s.GetRootGameObjects())
            {
                foreach (ConfinedSection sec in root.GetComponentsInChildren<ConfinedSection>(true))
                {
                    SerializedProperty p = new SerializedObject(sec).FindProperty("realtimeLights");
                    if (p == null) continue;
                    for (int i = 0; i < p.arraySize; i++)
                    {
                        Light l = p.GetArrayElementAtIndex(i).objectReferenceValue as Light;
                        if (l != null) keep.Add(l);
                    }
                }
                foreach (PlayerRig rig in root.GetComponentsInChildren<PlayerRig>(true))
                    foreach (Light l in rig.GetComponentsInChildren<Light>(true)) keep.Add(l);
            }

            Physics.SyncTransforms();
            int baked = 0, realtime = 0;
            Dictionary<int, List<Vector3>> probePoints = new Dictionary<int, List<Vector3>>();
            Transform levelRoot = null;
            foreach (GameObject root in s.GetRootGameObjects())
            {
                if (root.name == "[Level02]") levelRoot = root.transform;
                foreach (Light l in root.GetComponentsInChildren<Light>(true))
                {
                    int sec = SectionOf(l.transform);
                    bool bake = sec >= 0 && sec < 4 && !keep.Contains(l) && l.type != LightType.Directional;
                    Undo.RecordObject(l, "Bake prep");
                    l.lightmapBakeType = bake ? LightmapBakeType.Baked : LightmapBakeType.Realtime;
                    if (bake) { l.shadows = LightShadows.Soft; baked++; } else realtime++;
                    if (sec >= 0)
                    {
                        if (!probePoints.TryGetValue(sec, out List<Vector3> pts)) probePoints[sec] = pts = new List<Vector3>();
                        AddProbePoints(pts, l.transform.position);
                    }
                }
            }
            log.AppendLine("Lights: " + baked + " baked (S1–S4 steady lamps), " + realtime + " kept realtime (scripted, flashlight, S5).");

            // Section 5 is outside: cover its ground with a coarse probe grid.
            foreach (GameObject root in s.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Env_" + SectionKeys[4])
                    {
                        Bounds b = RendererBounds(t);
                        if (!probePoints.TryGetValue(4, out List<Vector3> pts5)) probePoints[4] = pts5 = new List<Vector3>();
                        AddGroundGrid(pts5, b, 12f);
                    }

            // Light probes, one group per section, around every lamp (lamps sit in the walkable spaces).
            if (levelRoot != null)
            {
                Transform old = levelRoot.Find(ProbeRootName);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                GameObject probeRoot = new GameObject(ProbeRootName);
                Undo.RegisterCreatedObjectUndo(probeRoot, "Light probes");
                probeRoot.transform.SetParent(levelRoot, false);
                int total = 0;
                foreach (KeyValuePair<int, List<Vector3>> kv in probePoints)
                {
                    GameObject g = new GameObject("Probes_" + SectionKeys[kv.Key]);
                    g.transform.SetParent(probeRoot.transform, false);
                    LightProbeGroup grp = g.AddComponent<LightProbeGroup>();
                    List<Vector3> pts = Dedupe(kv.Value, 0.75f);
                    for (int i = 0; i < pts.Count; i++) pts[i] = g.transform.InverseTransformPoint(pts[i]);
                    grp.probePositions = pts.ToArray();
                    total += grp.probePositions.Length;
                }
                log.AppendLine("Light probes: " + total + " in " + probePoints.Count + " groups.");
            }
            else log.AppendLine("WARN: [Level02] root not found, no light probes added.");

            Lightmapping.lightingSettings = GetLightingSettings();
            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);

            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Lightmapping.bakeCompleted += OnBakeCompleted;
            bool started = Lightmapping.BakeAsync();
            log.AppendLine(started ? "Bake started (progress bar bottom right). The scene saves itself when it finishes." : "WARN: bake did not start.");
            System.IO.File.WriteAllText("Logs/Level02Bake.log", log.ToString());
            Debug.Log("[Level02Builder] " + log);
        }

        private static void OnBakeCompleted()
        {
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Scene s = SceneManager.GetActiveScene();
            if (s.path == ScenePath)
            {
                EditorSceneManager.SaveScene(s);
                System.IO.File.AppendAllText("Logs/Level02Bake.log", "Bake finished " + System.DateTime.Now + ", scene saved.\n");
                Debug.Log("[Level02Builder] Lighting bake finished, Level02 saved.");
            }
        }

        /// <summary>Section index from the Env_&lt;key&gt; wrapper or the Sx gameplay folder, -1 if none.</summary>
        private static int SectionOf(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                for (int i = 0; i < SectionKeys.Length; i++)
                {
                    if (p.name == "Env_" + SectionKeys[i]) return i;
                    if (p.name.StartsWith("S" + (i + 1) + "_") && p.parent != null && p.parent.name == "Sections") return i;
                }
            }
            return -1;
        }

        private static void AddProbePoints(List<Vector3> pts, Vector3 lamp)
        {
            // Never at the lamp itself: a probe sitting on a baked point light (or inside its glowing fixture)
            // bakes to a huge value, and everything that interpolates from it renders pure white.
            // Probes go in the walkable space under the lamp instead: just above the floor and at head height.
            if (Physics.Raycast(lamp + Vector3.down * 0.2f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                pts.Add(hit.point + Vector3.up * 0.4f);
                float h = lamp.y - hit.point.y;
                if (h > 2.0f) pts.Add(hit.point + Vector3.up * Mathf.Min(1.6f, h - 0.6f));
            }
        }

        /// <summary>Outdoor section: a coarse grid of probes over the ground so outdoor objects never
        /// interpolate from tunnel probes far away.</summary>
        private static void AddGroundGrid(List<Vector3> pts, Bounds b, float step)
        {
            for (float x = b.min.x; x <= b.max.x; x += step)
                for (float z = b.min.z; z <= b.max.z; z += step)
                {
                    Vector3 top = new Vector3(x, b.max.y + 2f, z);
                    if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, b.size.y + 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    pts.Add(hit.point + Vector3.up * 0.5f);
                    pts.Add(hit.point + Vector3.up * 3f);
                }
        }

        private static List<Vector3> Dedupe(List<Vector3> src, float minDist)
        {
            List<Vector3> r = new List<Vector3>(src.Count);
            float d2 = minDist * minDist;
            foreach (Vector3 p in src)
            {
                bool near = false;
                for (int i = 0; i < r.Count && !near; i++) near = (r[i] - p).sqrMagnitude < d2;
                if (!near) r.Add(p);
            }
            return r;
        }
    }
}
