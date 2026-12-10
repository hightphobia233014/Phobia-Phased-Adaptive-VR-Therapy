using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Level02 prop swap: the five white primitive statues -> Angel_Statue model, the S4 trap ladder -> Rusty_Wall_Ladder model.
    /// Models were decimated and their procedural Blender materials baked to textures outside Unity (Blender, see the
    /// *_report.json next to each FBX). This tool sets up the importers (ASTC, mipmaps, no read/write), builds the URP Lit
    /// materials and prefabs, and swaps the scene objects as real saved GameObjects. One Undo step (Edit > Undo).
    /// Menu: Tools > Level02 > Prop Swap. Also runs from Temp/PropSwap.inspect / Temp/PropSwap.apply when the editor is idle.
    /// Log: Logs/PropSwap.log.
    /// </summary>
    public static class Level02PropSwap
    {
        private const string ScenePath = "Assets/Scenes/Level02.unity";
        private const string LogPath = "Logs/PropSwap.log";
        private const string AngelDir = "Assets/Env/ConfinedSpaces/Models/AngelStatue";
        private const string LadderDir = "Assets/Env/ConfinedSpaces/Models/RustyLadder";

        // Old statues were 2.225 m tall on a 0.68 m plinth; the angel is 2.53 m to the head on a 1.05 m pedestal.
        private const float StatueScale = 0.85f, StatueMinScale = 0.7f;
        // Climbable rungs of the new ladder (Blender heights, metres). Rung 07 is missing in the model and the rungs above
        // the gap stay non-climbable, so the trap still works: the only way on from the gap is the rotten CrumblingHold.
        private static readonly float[] ClimbRungHeights = { 0.30f, 0.60f, 0.8985f, 1.1825f, 1.50f, 1.80f };
        private const float RungDepth = 0.17f, RungHalfWidth = 0.23f, RailX = 0.23f;

        private static StringBuilder _log;
        private static double _nextPoll;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 2.0;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists("Temp/PropSwap.inspect")) { File.Delete("Temp/PropSwap.inspect"); Inspect(); }
            if (File.Exists("Temp/PropSwap.apply")) { File.Delete("Temp/PropSwap.apply"); Apply(); }
            if (File.Exists("Temp/PropSwap.preview")) { File.Delete("Temp/PropSwap.preview"); Previews(); }
        }

        // ================================================================== apply

        [MenuItem("Tools/Level02/Prop Swap/Apply (statues + ladder)")]
        public static void Apply()
        {
            _log = new StringBuilder("=== PropSwap apply " + System.DateTime.Now + " ===\n");
            try
            {
                Scene s = SceneManager.GetActiveScene();
                if (s.path != ScenePath) { _log.AppendLine("SKIPPED: open " + ScenePath + " first (active: " + s.path + ")."); return; }
                if (s.isDirty) { _log.AppendLine("SKIPPED: Level02 has unsaved changes. Save it and run again."); return; }

                AssetDatabase.Refresh();
                Material angelMat = SetupModel(AngelDir, "AngelStatue", 1024);
                Material ladderMat = SetupModel(LadderDir, "RustyLadder", 1024);
                GameObject angelPrefab = BuildStatuePrefab(angelMat);
                GameObject ladderPrefab = BuildLadderPrefab(ladderMat);

                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Level02 prop swap (statues + ladder)");
                int group = Undo.GetCurrentGroup();

                var all = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
                var statues = all.Where(t => Regex.IsMatch(t.name, @"^Statue\d+$") && t.Find(t.name + "_Robe") != null).ToList();
                var ladder = all.Where(t => t.name.StartsWith("Ladder_") && t.parent != null && t.parent.name == "Model"
                                            && t.parent.parent != null && t.parent.parent.name == "Env_S4_DamagedTunnel").ToList();
                var doomed = new HashSet<Object>();
                foreach (Transform t in statues.Concat(ladder))
                    foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) { doomed.Add(c.gameObject); foreach (var k in c.GetComponents<Component>()) doomed.Add(k); }
                if (ReportReferences(s, doomed) > 0) { _log.AppendLine("ABORTED: other objects reference the old statues/ladder (listed above). Nothing changed in the scene."); return; }

                SwapStatues(s, statues, angelPrefab);
                SwapLadder(s, ladder, ladderPrefab);

                Undo.CollapseUndoOperations(group);
                EditorSceneManager.MarkSceneDirty(s);
                EditorSceneManager.SaveScene(s);
                _log.AppendLine("\nScene saved. Edit > Undo reverts the whole swap in this editor session (then save).");
            }
            catch (System.Exception e) { _log.AppendLine("FAILED: " + e); Debug.LogException(e); }
            finally
            {
                File.WriteAllText(LogPath, _log.ToString());
                Debug.Log("[PropSwap] " + _log);
            }
        }

        // ------------------------------------------------------------------ importers + material

        private static Material SetupModel(string dir, string name, int maxSize)
        {
            string fbx = dir + "/" + name + ".fbx";
            string baseTex = dir + "/" + name + "_BaseColor.png", nrmTex = dir + "/" + name + "_Normal.png", msTex = dir + "/" + name + "_MetallicSmoothness.png";
            bool hasMetal = File.Exists(msTex);

            SetupTexture(baseTex, false, true, maxSize, TextureImporterFormat.ASTC_6x6);
            SetupTexture(nrmTex, true, false, maxSize, TextureImporterFormat.ASTC_5x5);
            if (hasMetal) SetupTexture(msTex, false, false, maxSize, TextureImporterFormat.ASTC_6x6);

            string matPath = dir + "/M_" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = Shader.Find("Universal Render Pipeline/Lit");
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseTex));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nrmTex));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
            if (hasMetal)
            {
                mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(msTex));
                mat.SetFloat("_SmoothnessTextureChannel", 0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                mat.SetFloat("_Metallic", 1f);
            }
            else
            {
                mat.SetTexture("_MetallicGlossMap", null);
                mat.SetFloat("_SmoothnessTextureChannel", 1f);   // smoothness from albedo alpha
                mat.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 0f);
            }
            mat.SetFloat("_Smoothness", 1f);   // scale on the baked smoothness
            mat.SetFloat("_Surface", 0f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.globalScale = 1f; mi.useFileScale = true;
            mi.importCameras = false; mi.importLights = false; mi.importVisibility = false;
            mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
            mi.isReadable = false; mi.addCollider = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.optimizeMeshPolygons = true; mi.optimizeMeshVertices = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.generateSecondaryUV = false;
            mi.importBlendShapes = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_" + name), mat);
            mi.SaveAndReimport();
            AssetDatabase.SaveAssets();

            long texBytes = 0;
            foreach (string p in new[] { baseTex, nrmTex, msTex })
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex == null) continue;
                long b = AstcBytes(tex.width, tex.height, p == nrmTex ? 5 : 6, true);
                texBytes += b;
                _log.AppendLine($"  {Path.GetFileName(p)} {tex.width}x{tex.height} -> Quest ASTC {(p == nrmTex ? "5x5" : "6x6")} + mips ~{b / 1024f:F0} KB (editor {Profiler(tex) / 1024f:F0} KB)");
            }
            _log.AppendLine($"{name}: texture memory on Quest ~{texBytes / 1024f / 1024f:F2} MB, material {matPath}");
            return mat;
        }

        private static long Profiler(Texture t) => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);

        private static long AstcBytes(int w, int h, int block, bool mips)
        {
            long total = 0;
            do
            {
                total += (long)((w + block - 1) / block) * ((h + block - 1) / block) * 16;
                w = Mathf.Max(1, w / 2); h = Mathf.Max(1, h / 2);
            } while (mips && (w > 1 || h > 1));
            return total + 16;
        }

        private static void SetupTexture(string path, bool normal, bool srgb, int maxSize, TextureImporterFormat astc)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) throw new System.Exception("missing texture " + path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.isReadable = false;
            ti.maxTextureSize = maxSize;
            ti.anisoLevel = 2;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = maxSize; android.format = astc;
            android.compressionQuality = 50;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        // ------------------------------------------------------------------ prefabs

        /// Yaw that turns the model so its "Front" marker (Blender -Y) points to the prefab's local -Z.
        private static Quaternion FrontToMinusZ(GameObject model)
        {
            Transform f = model.transform.Find("Front");
            if (f == null) { _log.AppendLine("  (no Front marker, yaw 0)"); return Quaternion.identity; }
            Vector3 d = model.transform.TransformPoint(f.localPosition) - model.transform.position; d.y = 0f;
            float yaw = Vector3.SignedAngle(d.normalized, Vector3.back, Vector3.up);
            _log.AppendLine($"  Front marker at {d:F2} -> model yaw {yaw:F0}");
            return Quaternion.Euler(0f, yaw, 0f);
        }

        private static void SetupLods(GameObject inst, float[] heights)
        {
            var lg = inst.GetComponentInChildren<LODGroup>();
            if (lg == null) { _log.AppendLine("  WARNING: no LODGroup on " + inst.name); return; }
            LOD[] lods = lg.GetLODs();
            for (int i = 0; i < lods.Length && i < heights.Length; i++) lods[i].screenRelativeTransitionHeight = heights[i];
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            lg.RecalculateBounds();
            _log.AppendLine("  LODs: " + string.Join(" | ", lods.Select((l, i) => $"LOD{i} {l.renderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3)} tris >{l.screenRelativeTransitionHeight:P0}")));
        }

        private static void SetStatic(GameObject root, StaticEditorFlags f)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, f);
        }

        private const StaticEditorFlags PropStatic = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

        private static GameObject BuildStatuePrefab(Material mat)
        {
            _log.AppendLine("\n--- AngelStatue prefab");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AngelDir + "/AngelStatue.fbx");
            var root = new GameObject("AngelStatue");
            try
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.transform.SetParent(root.transform, false);
                inst.transform.localRotation = FrontToMinusZ(inst);
                inst.name = "AngelStatue_Model";
                SetupLods(inst, new[] { 0.30f, 0.10f, 0.015f });
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = r.name.EndsWith("_LOD0") ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveGI = ReceiveGI.LightProbes;
                }
                // colliders: pedestal box + figure box (cheap, the old statues used 10 mesh colliders each)
                var ped = root.AddComponent<BoxCollider>(); ped.center = new Vector3(0, 0.35f, 0); ped.size = new Vector3(1.05f, 0.70f, 1.05f);
                var fig = root.AddComponent<BoxCollider>(); fig.center = new Vector3(0, 1.55f, 0); fig.size = new Vector3(0.80f, 1.70f, 0.62f);
                SetStatic(root, PropStatic);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, AngelDir + "/AngelStatue.prefab");
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildLadderPrefab(Material mat)
        {
            _log.AppendLine("\n--- RustyLadder prefab");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(LadderDir + "/RustyLadder.fbx");
            var root = new GameObject("RustyLadder");
            try
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.transform.SetParent(root.transform, false);
                inst.transform.localRotation = FrontToMinusZ(inst);
                inst.name = "RustyLadder_Model";
                SetupLods(inst, new[] { 0.12f, 0.01f });
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = r.name.EndsWith("_LOD0") ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveGI = ReceiveGI.LightProbes;
                }
                // rails (front of the ladder = local -Z, wall plane = local z 0)
                foreach (float x in new[] { -RailX, RailX })
                {
                    var rail = root.AddComponent<BoxCollider>();
                    rail.center = new Vector3(x, 1.6f, -0.165f); rail.size = new Vector3(0.03f, 3.2f, 0.1f);
                }
                SetStatic(root, PropStatic);
                return PrefabUtility.SaveAsPrefabAsset(root, LadderDir + "/RustyLadder.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ------------------------------------------------------------------ scene swap

        private static void SwapStatues(Scene s, List<Transform> statues, GameObject prefab)
        {
            _log.AppendLine($"\n--- statues: {statues.Count} found");
            foreach (Transform old in statues.OrderBy(t => t.name))
            {
                Transform parent = old.parent; int sib = old.GetSiblingIndex();
                Vector3 pos = old.position; Quaternion rot = old.rotation; string name = old.name;
                int oldTris = old.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).Sum(f => f.sharedMesh.triangles.Length / 3);
                int oldCols = old.GetComponentsInChildren<Collider>(true).Length;

                var ignore = new HashSet<Collider>(old.GetComponentsInChildren<Collider>(true));
                Undo.DestroyObjectImmediate(old.gameObject);

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, s);
                Undo.RegisterCreatedObjectUndo(go, "Place " + name);
                go.name = name;
                go.transform.SetParent(parent, false);
                go.transform.SetSiblingIndex(sib);
                go.transform.SetPositionAndRotation(pos, rot);

                // biggest scale (<= StatueScale) whose pedestal + figure boxes do not hit walls/props around it
                float scale = StatueScale;
                for (; scale >= StatueMinScale - 0.001f; scale -= 0.05f)
                {
                    go.transform.localScale = Vector3.one * scale;
                    Physics.SyncTransforms();
                    var hits = Hits(go, ignore);
                    if (hits.Count == 0) break;
                    if (scale - 0.05f < StatueMinScale - 0.001f) { _log.AppendLine("  " + name + " still touches: " + string.Join(", ", hits)); break; }
                }
                go.transform.localScale = Vector3.one * Mathf.Max(scale, StatueMinScale);
                Physics.SyncTransforms();
                // floor candles ring the pedestal out to ~0.9 m (no colliders): warn if they would poke into a wall
                float k = go.transform.localScale.x;
                var ring = Physics.OverlapBox(go.transform.TransformPoint(new Vector3(0, 0.15f, -0.2f)), new Vector3(0.93f, 0.12f, 0.7f) * k,
                                              go.transform.rotation, ~0, QueryTriggerInteraction.Ignore)
                                  .Where(h => h.transform != go.transform && !h.transform.IsChildOf(go.transform) && h.bounds.max.y > pos.y + 0.05f)
                                  .Select(h => h.name).Distinct().ToList();
                if (ring.Count > 0) _log.AppendLine("  " + name + " floor candles may touch: " + string.Join(", ", ring));
                _log.AppendLine($"  {name} at {pos:F2} yaw {rot.eulerAngles.y:F0}: old {oldTris} tris / {oldCols} mesh colliders -> angel scale {go.transform.localScale.x:F2} (height {2.68f * go.transform.localScale.x:F2} m incl. halo, base {1.05f * go.transform.localScale.x:F2} m)");
            }
        }

        private static List<string> Hits(GameObject go, HashSet<Collider> ignore)
        {
            var res = new List<string>();
            foreach (var bc in go.GetComponents<BoxCollider>())
            {
                Vector3 c = go.transform.TransformPoint(bc.center);
                Vector3 half = Vector3.Scale(bc.size, go.transform.lossyScale) * 0.5f;
                half.y -= 0.02f; c.y += 0.01f;   // do not count the floor it stands on
                foreach (var h in Physics.OverlapBox(c, half, go.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
                    if (h.transform != go.transform && !h.transform.IsChildOf(go.transform) && !ignore.Contains(h)) res.Add(h.name);
            }
            return res.Distinct().ToList();
        }

        private static void SwapLadder(Scene s, List<Transform> parts, GameObject prefab)
        {
            _log.AppendLine($"\n--- ladder: {parts.Count} old parts: {string.Join(", ", parts.Select(p => p.name))}");
            Transform rung0 = parts.FirstOrDefault(p => p.name == "Ladder_Rung0");
            Transform rail0 = parts.FirstOrDefault(p => p.name == "Ladder_Rail0"), rail1 = parts.FirstOrDefault(p => p.name == "Ladder_Rail1");
            if (rung0 == null || rail0 == null || rail1 == null) { _log.AppendLine("  SKIPPED: old ladder not found (already swapped?)"); return; }
            Transform parent = rung0.parent;
            int sib = rail0.GetSiblingIndex();
            int oldTris = parts.SelectMany(p => p.GetComponentsInChildren<MeshFilter>(true)).Where(f => f.sharedMesh).Sum(f => f.sharedMesh.triangles.Length / 3);

            // wall behind the ladder: ray from in front of the rails back toward them
            Vector3 mid = (rail0.position + rail1.position) * 0.5f;
            var ignore = new HashSet<Collider>(parts.SelectMany(p => p.GetComponentsInChildren<Collider>(true)));
            Vector3 wallNormal = Vector3.forward; float wallZ = mid.z - 0.05f;
            Vector3 probe = new Vector3(mid.x, 1.5f, mid.z + 1.0f);
            var wallHit = Physics.RaycastAll(probe, Vector3.back, 3f, ~0, QueryTriggerInteraction.Ignore)
                                 .Where(h => !ignore.Contains(h.collider) && !h.collider.GetComponent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing.ClimbInteractable>())
                                 .OrderBy(h => h.distance).FirstOrDefault();
            if (wallHit.collider != null)
            {
                wallNormal = wallHit.normal; wallNormal.y = 0; wallNormal.Normalize(); wallZ = wallHit.point.z;
                _log.AppendLine($"  wall '{wallHit.collider.name}' at z {wallHit.point.z:F3}, normal {wallHit.normal:F2}");
            }
            else _log.AppendLine("  WARNING: no wall collider found behind the ladder; using rail plane - 5 cm");
            // top of the wall (where the hooks hang): ray down just in front of the wall face, from high up
            foreach (var h in Physics.RaycastAll(new Vector3(mid.x, 8f, wallZ - 0.05f * wallNormal.z), Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(4))
                _log.AppendLine($"  down-ray hit '{h.collider.name}' at y {h.point.y:F2}");
            foreach (var h in Physics.RaycastAll(new Vector3(mid.x, 8f, wallZ + 0.3f * wallNormal.z), Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(4))
                _log.AppendLine($"  down-ray (30 cm out) hit '{h.collider.name}' at y {h.point.y:F2}");

            Vector3 basePos = new Vector3(mid.x, 0f, wallZ);   // old rails stood on y 0
            Quaternion rot = Quaternion.LookRotation(-wallNormal, Vector3.up);   // prefab front (-Z) along the wall normal

            // copy the climb setup of an old rung before it goes
            var tmpl = new GameObject("RungTemplate_tmp");
            ComponentUtility.CopyComponent(rung0.GetComponent<Rigidbody>()); ComponentUtility.PasteComponentAsNew(tmpl);
            var oldClimb = rung0.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "ClimbInteractable");
            if (oldClimb != null) { ComponentUtility.CopyComponent(oldClimb); ComponentUtility.PasteComponentAsNew(tmpl); }

            foreach (Transform p in parts) if (p != null) Undo.DestroyObjectImmediate(p.gameObject);

            var group = new GameObject("Ladder_Rusty");
            Undo.RegisterCreatedObjectUndo(group, "Place rusty ladder");
            group.transform.SetParent(parent, false);
            group.transform.SetSiblingIndex(Mathf.Min(sib, parent.childCount - 1));
            group.transform.SetPositionAndRotation(basePos, rot);

            var lad = (GameObject)PrefabUtility.InstantiatePrefab(prefab, s);
            Undo.RegisterCreatedObjectUndo(lad, "Place rusty ladder model");
            lad.transform.SetParent(group.transform, false);
            lad.name = "RustyLadder";

            for (int i = 0; i < ClimbRungHeights.Length; i++)
            {
                var r = new GameObject("Ladder_Rung" + (i + 1).ToString("00"));
                Undo.RegisterCreatedObjectUndo(r, "Rung");
                r.transform.SetParent(group.transform, false);
                r.transform.localPosition = new Vector3(0f, ClimbRungHeights[i], -RungDepth);
                var bc = r.AddComponent<BoxCollider>();
                bc.size = new Vector3(RungHalfWidth * 2f, 0.035f + 0.04f, 0.035f + 0.04f);   // same 4 cm grab padding as before
                Rigidbody rb = r.GetComponent<Rigidbody>(); if (rb == null) rb = r.AddComponent<Rigidbody>();
                ComponentUtility.CopyComponent(tmpl.GetComponent<Rigidbody>()); ComponentUtility.PasteComponentValues(rb);
                var climbType = oldClimb != null ? oldClimb.GetType() : null;
                if (climbType != null)
                {
                    Component c = r.GetComponent(climbType); if (c == null) c = r.AddComponent(climbType);
                    ComponentUtility.CopyComponent(tmpl.GetComponent(climbType)); ComponentUtility.PasteComponentValues(c);
                }
                GameObjectUtility.SetStaticEditorFlags(r, 0);
            }
            Object.DestroyImmediate(tmpl);
            Physics.SyncTransforms();
            int newTris = lad.GetComponentsInChildren<LODGroup>()[0].GetLODs()[0].renderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            _log.AppendLine($"  placed Ladder_Rusty at {basePos:F3} yaw {rot.eulerAngles.y:F0}: old {oldTris} tris -> {newTris} tris (LOD0); climbable rungs 01-06 (0.30-1.80 m), rung 07 missing, 08-10 not climbable");
        }

        private static int ReportReferences(Scene s, HashSet<Object> doomed)
        {
            int n = 0;
            foreach (var root in s.GetRootGameObjects())
                foreach (var comp in root.GetComponentsInChildren<Component>(true))
                {
                    if (comp == null || doomed.Contains(comp) || comp is Transform) continue;
                    var so = new SerializedObject(comp); var it = so.GetIterator();
                    while (it.Next(true))
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null && doomed.Contains(it.objectReferenceValue))
                        { _log.AppendLine($"  REF: {comp.gameObject.name}.{comp.GetType().Name}.{it.propertyPath} -> {it.objectReferenceValue.name}"); n++; }
                }
            _log.AppendLine($"references from other objects to the removed statues/ladder: {n}");
            return n;
        }

        // ================================================================== preview renders (Logs/PropSwapPreview)

        [MenuItem("Tools/Level02/Prop Swap/Render Previews")]
        public static void Previews()
        {
            Directory.CreateDirectory("Logs/PropSwapPreview");
            Scene s = SceneManager.GetActiveScene();
            var targets = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                           .Where(t => Regex.IsMatch(t.name, @"^Statue\d+$") || t.name == "Ladder_Rusty").ToList();
            var camGo = new GameObject("PropSwapPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 60; cam.nearClipPlane = 0.05f;
            var light = new GameObject("PropSwapPreviewLight") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Light>();
            light.type = LightType.Point; light.range = 8; light.intensity = 3;
            var rt = new RenderTexture(960, 960, 24); cam.targetTexture = rt;
            try
            {
                foreach (Transform t in targets)
                {
                    bool lad = t.name == "Ladder_Rusty";
                    Vector3 fwd = -t.forward;   // prefab front is local -Z
                    float dist = lad ? 2.6f : 2.4f;
                    for (int v = 0; v < 2; v++)
                    {
                        Vector3 dir = v == 0 ? fwd : Quaternion.Euler(0, 40, 0) * fwd;
                        Vector3 look = t.position + Vector3.up * (lad ? 1.7f : 1.2f);
                        cam.transform.position = look + dir * dist + Vector3.up * (lad ? 0.0f : 0.3f);
                        cam.transform.LookAt(look);
                        light.transform.position = cam.transform.position + Vector3.up * 0.3f;
                        cam.Render();
                        RenderTexture.active = rt;
                        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                        File.WriteAllBytes($"Logs/PropSwapPreview/{t.name}_{v}.png", tex.EncodeToPNG());
                        Object.DestroyImmediate(tex);
                    }
                }
            }
            finally
            {
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
                Object.DestroyImmediate(camGo); Object.DestroyImmediate(light.gameObject);
            }
            File.WriteAllText("Logs/PropSwapPreview/done.txt", System.DateTime.Now.ToString());
        }

        // ================================================================== inspect

        [MenuItem("Tools/Level02/Prop Swap/Inspect")]
        public static void Inspect()
        {
            _log = new StringBuilder("=== PropSwap inspect " + System.DateTime.Now + " ===\n");
            try
            {
                Scene s = SceneManager.GetActiveScene();
                _log.AppendLine("Active scene: " + s.path + " dirty=" + s.isDirty);
                var all = s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
                foreach (Transform t in all)
                {
                    string n = t.name;
                    bool statueRoot = Regex.IsMatch(n, @"^Statue\d+$") || n == "Ladder_Rusty";
                    bool ladder = n.StartsWith("Ladder_") || n == "CrumblingHold";
                    if (!statueRoot && !ladder) continue;
                    Dump(t, statueRoot);
                }
            }
            catch (System.Exception e) { _log.AppendLine("FAILED: " + e); }
            File.WriteAllText(LogPath, _log.ToString());
            Debug.Log("[PropSwap] inspect written to " + LogPath);
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static void Dump(Transform t, bool children)
        {
            var go = t.gameObject;
            _log.AppendLine($"\n{PathOf(t)} active={go.activeSelf} static={GameObjectUtility.GetStaticEditorFlags(go)}");
            _log.AppendLine($"  pos={t.position:F3} rot={t.rotation.eulerAngles:F1} lscale={t.localScale:F3}");
            _log.AppendLine("  comps=" + string.Join(",", go.GetComponents<Component>().Select(c => c == null ? "MISSING" : c.GetType().Name)));
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                _log.AppendLine($"  bounds c={b.center:F3} size={b.size:F3} mats={string.Join(",", rs.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct())}");
            }
            if (children)
                foreach (Transform c in t)
                    _log.AppendLine($"    child {c.name} lpos={c.localPosition:F3} comps={string.Join(",", c.GetComponents<Component>().Select(x => x == null ? "MISSING" : x.GetType().Name))}");
        }
    }
}
