using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FearExposure.Level1;

namespace FearExposure.Level2.EditorTools
{
    /// <summary>
    /// Phobia VR > Level 1 Part 2: Bridge Fall + Zipline Grip Hands.
    /// Wires the Level-01-pt2 scene objects used by:
    ///  - Task 2 wooden bridge: fall to the street, "die", task restarts (Task2CrumblingBridge.fallToGroundAndRestart
    ///    on, SafetyHarnessSystem has its FallCinematic).
    ///  - Task 3 zipline: the player's Left/Right Hand Model (+ their grip bones) assigned on ZiplineMagneticHands,
    ///    so the hands are shown closed round the handle for the whole ride.
    /// Every change is recorded with Undo; the scene is saved. Safe to run again.
    /// </summary>
    public static class BridgeZiplineFixTools
    {
        private const string PartTwoPath = "Assets/Scenes/Level-01-pt2.unity";

        [MenuItem("Phobia VR/Level 1 Part 2: Bridge Fall + Zipline Grip Hands", priority = 21)]
        public static void Apply()
        {
            Scene scene = SceneManager.GetSceneByPath(PartTwoPath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(PartTwoPath, OpenSceneMode.Single);
            }

            var log = new StringBuilder();
            Undo.SetCurrentGroupName("Bridge Fall + Zipline Grip Hands");
            int group = Undo.GetCurrentGroup();

            WireBridge(scene, log);
            WireHarness(scene, log);
            WireZiplineHands(scene, log);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BridgeZiplineFixTools]\n" + log);
            EditorUtility.DisplayDialog("Bridge Fall + Zipline Grip Hands", log.ToString(), "OK");
        }

        private static T Find<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        private static Transform FindByName(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            return null;
        }

        private static void WireBridge(Scene scene, StringBuilder log)
        {
            Task2CrumblingBridge bridge = Find<Task2CrumblingBridge>(scene);
            if (bridge == null) { log.AppendLine("! Task2CrumblingBridge not found (Task2_CrumblingBridge)."); return; }
            var so = new SerializedObject(bridge);
            SerializedProperty p = so.FindProperty("fallToGroundAndRestart");
            if (p != null) p.boolValue = true;
            so.ApplyModifiedProperties();
            log.AppendLine("✓ Task 2 bridge: falling off drops you to the street and restarts the task.");

            int slats = 0;
            foreach (CrumblingSlat s in Object.FindObjectsByType<CrumblingSlat>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s.gameObject.scene != scene) continue;
                Rigidbody rb = s.GetComponent<Rigidbody>();
                if (rb == null) continue;
                Undo.RecordObject(rb, "Slat Rigidbody");
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.interpolation = RigidbodyInterpolation.None;
                slats++;
            }
            log.AppendLine($"✓ {slats} bridge slats checked (kinematic until they drop; colliders switch off when they fall).");
        }

        private static void WireHarness(Scene scene, StringBuilder log)
        {
            SafetyHarnessSystem harness = Find<SafetyHarnessSystem>(scene);
            if (harness == null) { log.AppendLine("! SafetyHarnessSystem not found."); return; }
            var so = new SerializedObject(harness);
            SerializedProperty p = so.FindProperty("fallCinematic");
            if (p != null && p.objectReferenceValue == null)
            {
                FallCinematic cine = Find<FallCinematic>(scene);
                if (cine != null)
                {
                    p.objectReferenceValue = cine;
                    so.ApplyModifiedProperties();
                    log.AppendLine("✓ SafetyHarnessSystem: FallCinematic assigned.");
                }
                else log.AppendLine("! No FallCinematic in the scene: the fall will only fade to black. Run Level 1 > Skyline Audio > Apply first.");
            }
            else log.AppendLine("✓ SafetyHarnessSystem already has its FallCinematic.");
        }

        private static void WireZiplineHands(Scene scene, StringBuilder log)
        {
            Task3Zipline zip = Find<Task3Zipline>(scene);
            if (zip == null) { log.AppendLine("! Task3Zipline not found (Task3_Zipline)."); return; }

            ZiplineMagneticHands hands = zip.GetComponent<ZiplineMagneticHands>();
            if (hands == null)
            {
                hands = Undo.AddComponent<ZiplineMagneticHands>(zip.gameObject);
                log.AppendLine("✓ Added ZiplineMagneticHands to Task3_Zipline.");
            }
            Undo.RecordObject(zip, "Zipline Hands");
            zip.EditorSetMagneticHands(hands);

            Transform left = FindByName(scene, "Left Hand Model");
            Transform right = FindByName(scene, "Right Hand Model");
            PlayerRig rig = Find<PlayerRig>(scene);
            if (rig != null)
            {
                var rso = new SerializedObject(rig);
                if (left == null) left = ZiplineMagneticHands.FindModel(rso.FindProperty("leftHand")?.objectReferenceValue as Transform);
                if (right == null) right = ZiplineMagneticHands.FindModel(rso.FindProperty("rightHand")?.objectReferenceValue as Transform);
            }

            Transform lg = ZiplineMagneticHands.FindGripBone(left);
            Transform rg = ZiplineMagneticHands.FindGripBone(right);
            Undo.RecordObject(hands, "Zipline Hands");
            hands.EditorSetHands(left, right, lg, rg);
            EditorUtility.SetDirty(hands);

            log.AppendLine(left != null ? $"✓ Left hand: {left.name} (grip bone: {(lg != null ? lg.name : "none, model origin used")})" : "! Left hand model not found: it will be looked up at runtime.");
            log.AppendLine(right != null ? $"✓ Right hand: {right.name} (grip bone: {(rg != null ? rg.name : "none, model origin used")})" : "! Right hand model not found: it will be looked up at runtime.");
            log.AppendLine("✓ Zipline: both hands are shown closed round the handle for the whole ride.");
        }
    }
}
