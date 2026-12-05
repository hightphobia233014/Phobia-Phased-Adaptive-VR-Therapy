using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FearExposure.Level1;
using FearExposure.Confined;

namespace FearExposure.Level2.EditorTools
{
    /// <summary>
    /// Tools > Game Flow > Check Level-01 -> Part 2 -> Level02.
    /// Read-only check of the whole run: Build Profiles order, each scene's director wiring, and solid ground
    /// (a collider in the same scene) under every place the player can be put: the start, spawn / respawn /
    /// checkpoint points, the safe room and the Level02 briefing room. Writes Logs/GameFlowCheck.log.
    /// Also runs the one-shot "Temp/FlowPass.request" (celebration pass on Part 2, Level02 rebuild, then this check).
    /// </summary>
    public static class GameFlowCheck
    {
        private static readonly string[] Order = { "Level-01", "Level-01-pt2", "Level02" };
        private static readonly string[] Paths = { "Assets/Scenes/Level-01.unity", "Assets/Scenes/Level-01-pt2.unity", "Assets/Scenes/Level02.unity" };

        private static int _errors, _warnings;

        [MenuItem("Tools/Game Flow/Check Level-01 -> Part 2 -> Level02", priority = 20)]
        public static void RunFromMenu()
        {
            string log = Run();
            EditorUtility.DisplayDialog("Game flow check", _errors + " error(s), " + _warnings + " warning(s).\n\nDetails: Logs/GameFlowCheck.log", "OK");
            Debug.Log(log);
        }

        public static string Run()
        {
            _errors = 0; _warnings = 0;
            StringBuilder log = new StringBuilder();
            log.AppendLine("=== Game flow check " + DateTime.Now + " ===");
            CheckBuildOrder(log);
            for (int i = 0; i < Paths.Length; i++)
            {
                if (!File.Exists(Paths[i])) { Err(log, Paths[i] + " is missing."); continue; }
                int idx = i;
                ReadScene(Paths[i], s => CheckScene(idx, s, log), log);
            }
            log.AppendLine();
            log.AppendLine("RESULT: " + _errors + " error(s), " + _warnings + " warning(s).");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/GameFlowCheck.log", log.ToString());
            return log.ToString();
        }

        // ------------------------------------------------------------------ build order

        private static void CheckBuildOrder(StringBuilder log)
        {
            log.AppendLine("\n-- Build Profiles scene list");
            EditorBuildSettingsScene[] list = EditorBuildSettings.scenes;
            int last = -1;
            for (int i = 0; i < Order.Length; i++)
            {
                int found = -1;
                for (int j = 0; j < list.Length; j++)
                    if (list[j].enabled && Path.GetFileNameWithoutExtension(list[j].path) == Order[i]) { found = j; break; }
                if (found < 0) { Err(log, Order[i] + " is not in the enabled scene list."); continue; }
                log.AppendLine("  " + Order[i] + " at index " + found);
                if (found < last) Warn(log, Order[i] + " comes before the previous level in the list (only matters for the build-index fallback).");
                last = found;
            }
        }

        // ------------------------------------------------------------------ per scene

        private static void CheckScene(int index, Scene s, StringBuilder log)
        {
            log.AppendLine("\n-- " + s.path);
            Physics.SyncTransforms();
            List<KeyValuePair<string, Vector3>> points = new List<KeyValuePair<string, Vector3>>();

            XROrigin origin = Find<XROrigin>(s);
            if (origin == null) Err(log, "no XR Origin.");
            else points.Add(new KeyValuePair<string, Vector3>("Player start (XR Origin)", origin.transform.position));

            FallDeath fall = Find<FallDeath>(s);
            if (fall != null)
            {
                SerializedProperty opts = new SerializedObject(fall).FindProperty("options");
                for (int i = 0; opts != null && i < opts.arraySize; i++)
                {
                    SerializedProperty o = opts.GetArrayElementAtIndex(i);
                    Transform p = o.FindPropertyRelative("point").objectReferenceValue as Transform;
                    string label = o.FindPropertyRelative("label").stringValue;
                    if (p == null) Err(log, "FallDeath option '" + label + "' has no point.");
                    else points.Add(new KeyValuePair<string, Vector3>("FallDeath respawn '" + label + "'", p.position));
                }
            }

            if (index == 0)
            {
                Level1Director d = Find<Level1Director>(s);
                if (d == null) Err(log, "no Level1Director.");
                else
                {
                    ValidationReport rep = d.BuildReport();
                    foreach (string e in rep.Errors) Err(log, "Level1 setup: " + e);
                    foreach (string w in rep.Warnings) Warn(log, "Level1 setup: " + w);
                    log.AppendLine("  Level1Director report: " + rep.Errors.Count + " error(s), " + rep.Warnings.Count + " warning(s).");
                }
                CompletionScreen cs = Find<CompletionScreen>(s);
                if (cs == null) Warn(log, "no CompletionScreen (the director falls back to loading Part 2 directly).");
                else
                {
                    string next = new SerializedObject(cs).FindProperty("nextSceneName").stringValue;
                    string resolved = next == "Level-02" ? CompletionScreen.PartTwoScene : next;
                    log.AppendLine("  CompletionScreen next scene: '" + next + "' -> loads '" + resolved + "'");
                    if (resolved != CompletionScreen.PartTwoScene) Warn(log, "CompletionScreen goes to '" + resolved + "', not Part 2.");
                }
            }
            else if (index == 1)
            {
                Level2Director d = Find<Level2Director>(s);
                if (d == null) Err(log, "no Level2Director.");
                else
                {
                    UnityEngine.Object cel = new SerializedObject(d).FindProperty("celebration").objectReferenceValue;
                    if (cel == null) Warn(log, "Level2Director.celebration is empty (run Level 1 Part 2 > Add Completion Celebration).");
                    else log.AppendLine("  Celebration wired: " + cel.name + ", next scene '" + new SerializedObject(cel).FindProperty("nextSceneName").stringValue + "'");
                }
                SafetyHarnessSystem harness = Find<SafetyHarnessSystem>(s);
                if (harness == null) Warn(log, "no SafetyHarnessSystem (falls between tasks are not caught).");
                else log.AppendLine("  Safety harness: guard between tasks = " + new SerializedObject(harness).FindProperty("guardBetweenTasks").boolValue);
                foreach (Transform t in AllTransforms(s))
                {
                    string n = t.name.ToLowerInvariant();
                    if ((n.Contains("spawn") || n.Contains("checkpoint") || n.Contains("respawn") || n.Contains("landing")) && t.GetComponent<Renderer>() == null)
                        points.Add(new KeyValuePair<string, Vector3>("'" + PathOf(t) + "'", t.position));
                }
            }
            else
            {
                ConfinedDirector d = Find<ConfinedDirector>(s);
                if (d == null) Err(log, "no ConfinedDirector.");
                else
                {
                    SerializedObject so = new SerializedObject(d);
                    ConfinedTutorial tut = so.FindProperty("tutorial").objectReferenceValue as ConfinedTutorial;
                    if (tut == null) Warn(log, "no briefing room wired (players start straight in Section 1).");
                    else if (tut.SpawnPoint == null) Err(log, "briefing room has no spawn point.");
                    else points.Add(new KeyValuePair<string, Vector3>("Briefing room spawn", tut.SpawnPoint.position));
                    Transform safe = so.FindProperty("safeRoomPoint").objectReferenceValue as Transform;
                    if (safe != null) points.Add(new KeyValuePair<string, Vector3>("Safe room", safe.position));
                    SerializedProperty secs = so.FindProperty("sections");
                    for (int i = 0; i < secs.arraySize; i++)
                    {
                        ConfinedSection sec = secs.GetArrayElementAtIndex(i).objectReferenceValue as ConfinedSection;
                        if (sec == null) { Err(log, "sections[" + i + "] is empty."); continue; }
                        if (sec.Checkpoint == null) Err(log, sec.name + " has no checkpoint.");
                        else points.Add(new KeyValuePair<string, Vector3>(sec.name + " checkpoint", sec.Checkpoint.position));
                    }
                }
                Material sky = RenderSettings.skybox;
                log.AppendLine("  Skybox: " + (sky != null ? sky.name + " (" + sky.shader.name + ")" : "none"));
            }

            log.AppendLine("  Ground under player positions (collider in this scene within 3 m below):");
            foreach (KeyValuePair<string, Vector3> p in points) CheckGround(s, p.Key, p.Value, log);
        }

        private static void CheckGround(Scene s, string label, Vector3 pos, StringBuilder log)
        {
            RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 0.5f, Vector3.down, 3.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit best = default; bool ok = false;
            foreach (RaycastHit h in hits)
            {
                if (h.collider.gameObject.scene != s || h.collider is CharacterController) continue;
                if (h.collider.GetComponentInParent<XROrigin>() != null) continue;
                if (!ok || h.distance < best.distance) { best = h; ok = true; } // first surface the feet would land on
            }
            if (!ok) { Err(log, label + " at " + pos.ToString("F2") + ": NO ground below."); return; }
            float gap = pos.y - best.point.y;
            string line = "    OK  " + label + ": '" + best.collider.name + "' " + gap.ToString("F2") + " m below";
            if (gap > 1.0f) Warn(log, label + ": ground is " + gap.ToString("F2") + " m below (player drops on spawn).");
            else if (gap < -0.3f) Warn(log, label + ": point is " + (-gap).ToString("F2") + " m inside the floor.");
            else log.AppendLine(line);
        }

        // ------------------------------------------------------------------ helpers

        internal static void ReadScene(string path, Action<Scene> work, StringBuilder log)
        {
            Scene s = SceneManager.GetSceneByPath(path);
            bool opened = false;
            if (!s.IsValid() || !s.isLoaded)
            {
                s = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                opened = true;
            }
            try { work(s); }
            catch (Exception e) { Err(log, "check failed: " + e.Message); Debug.LogException(e); }
            finally { if (opened && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(s, true); }
        }

        private static T Find<T>(Scene s) where T : Component
        {
            foreach (GameObject root in s.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        private static IEnumerable<Transform> AllTransforms(Scene s)
        {
            foreach (GameObject root in s.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    yield return t;
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            for (Transform x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
            return p;
        }

        private static void Err(StringBuilder log, string m) { _errors++; log.AppendLine("  ERROR: " + m); }
        private static void Warn(StringBuilder log, string m) { _warnings++; log.AppendLine("  WARNING: " + m); }

        // ------------------------------------------------------------------ one-shot request

        [InitializeOnLoadMethod]
        private static void CheckRequest()
        {
            const string req = "Temp/FlowPass.request";
            if (!File.Exists(req)) return;
            string what = File.ReadAllText(req);
            File.Delete(req);
            EditorApplication.CallbackFunction run = null;
            run = () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += run; return; }
                StringBuilder log = new StringBuilder();
                log.AppendLine("=== Flow pass " + DateTime.Now + " (" + what.Trim() + ") ===");
                try
                {
                    if (what.Contains("celebration")) { SkylineFlowTools.ApplyFromMenu(); log.AppendLine("celebration pass: see Logs/SkylinePart2Flow.log"); }
                    if (what.Contains("briefing")) { FearExposure.Confined.EditorTools.Level02Builder.AddBriefingAndSky(); log.AppendLine("Level02 briefing room + sky: see Logs/Level02Briefing.log"); }
                    if (what.Contains("rebuild-level02")) { FearExposure.Confined.EditorTools.Level02Builder.Build(); log.AppendLine("Level02 rebuilt: see Logs/Level02Build.log"); }
                    if (what.Contains("check")) log.AppendLine(Run());
                }
                catch (Exception e) { log.AppendLine("FAILED: " + e); Debug.LogException(e); }
                File.WriteAllText("Logs/FlowPass.log", log.ToString());
            };
            EditorApplication.delayCall += run;
        }
    }
}
// 1796470442
// 1796470956
// 1796474427
