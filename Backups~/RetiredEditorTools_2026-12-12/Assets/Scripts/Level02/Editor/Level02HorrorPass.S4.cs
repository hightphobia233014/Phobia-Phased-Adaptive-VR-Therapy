using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    public static partial class Level02HorrorPass
    {
        private const string Anim = "Assets/Standard Assets/Characters/ThirdPersonCharacter/Animation/";
        private const string EthanPath = "Assets/Standard Assets/Characters/ThirdPersonCharacter/Models/Ethan.fbx";
        private const string BodyPath = "Assets/VR Body/Models/Ch32_nonPBR.fbx";
        private const string BodyTex = "Assets/VR Body/Ch32_nonPBR.fbm/";

        // ================================================================== Section 4: the collapsing tunnel

        private static void BuildSection4(StalkerNPC npc)
        {
            _log.AppendLine("\n--- S4 collapsing tunnel");
            Transform g = Group("S4_Collapse");
            HorrorAudioBank bank = AssetDatabase.LoadAssetAtPath<HorrorAudioBank>(AudioDir + "/HorrorAudioBank.asset");

            // falling rocks
            Transform rubble = Find("Crawl_Rubble1");
            MeshFilter rmf = rubble != null ? rubble.GetComponent<MeshFilter>() : null;
            Renderer rr = rubble != null ? rubble.GetComponent<Renderer>() : null;
            Mesh rockMesh = rmf != null ? rmf.sharedMesh : null;
            Material rockMat = rr != null ? rr.sharedMaterial : null;
            var falls = new List<RockFall>();
            falls.Add(Rocks(g, "Rocks_Entry", new Vector3(10f, 0f, -149.3f), new Vector3(3f, 2.6f, 1.2f), new Vector3(10f, 0f, -150.6f), 1.0f, 4, rockMesh, rockMat));
            falls.Add(Rocks(g, "Rocks_ClimbRoom", new Vector3(2.5f, 0f, -160.2f), new Vector3(3.5f, 3f, 1.6f), new Vector3(3.6f, 0f, -161.4f), 1.2f, 4, rockMesh, rockMat));
            falls.Add(Rocks(g, "Rocks_Descent", new Vector3(11.4f, 0f, -180.4f), new Vector3(3f, 2.6f, 1.2f), new Vector3(12.3f, 0f, -181.6f), 0.9f, 4, rockMesh, rockMat));
            falls.Add(Rocks(g, "Rocks_Obstacles", Vector3.zero, Vector3.zero, new Vector3(10.9f, 0f, -187.8f), 0.8f, 3, rockMesh, rockMat));
            falls.Add(Rocks(g, "Rocks_PipeHall", Vector3.zero, Vector3.zero, new Vector3(9.2f, 0f, -147.9f), 0.9f, 3, rockMesh, rockMat));

            // quakes: constant tremor + heavy shakes, more and more often as the clock runs down
            GameObject q = Make("CollapseQuakes", g, new Vector3(6f, 1f, -165f), Quaternion.identity);
            AudioSource rumble = Source(q.transform, "RumbleLoop", bank != null ? bank.quakeRumbleLoop : null, true, 0f, false);
            rumble.volume = 0.35f;
            q.AddComponent<CollapseQuakes>().EditorConfigure(rumble, falls.ToArray());
            _log.AppendLine("  quakes + " + falls.Count + " rock falls (" + falls.Sum(f => f.transform.childCount) + " rocks)");

            // the pipe: water flowing toward the player, debris, rushing water, cracks
            Transform waterT = Find("Water_Pipe");
            Transform[] flow = {
                Point(g, "Flow_0_FarEnd", new Vector3(2.0f, 0.12f, -158.9f)),
                Point(g, "Flow_1_Bend", new Vector3(2.1f, 0.12f, -152.7f)),
                Point(g, "Flow_2_Mouth", new Vector3(8.6f, 0.12f, -152.4f)) };
            Transform debT = Find("Crawl_SagSlab0");
            Renderer debR = debT != null ? debT.GetComponent<Renderer>() : null;
            Material deb = debR != null ? debR.sharedMaterial : rockMat;
            var floaters = new List<Transform>();
            Vector3[] sizes = { new Vector3(0.32f, 0.03f, 0.09f), new Vector3(0.08f, 0.08f, 0.22f), new Vector3(0.22f, 0.025f, 0.14f), new Vector3(0.4f, 0.035f, 0.07f), new Vector3(0.12f, 0.05f, 0.12f) };
            for (int i = 0; i < sizes.Length; i++)
            {
                GameObject f = GameObject.CreatePrimitive(i == 1 ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(f, "floater");
                f.name = "Floater" + i;
                Object.DestroyImmediate(f.GetComponent<Collider>());
                f.transform.SetParent(g, false);
                f.transform.position = flow[0].position;
                f.transform.localScale = i == 1 ? new Vector3(0.08f, 0.11f, 0.08f) : sizes[i];
                if (deb != null) f.GetComponent<Renderer>().sharedMaterial = deb;
                f.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                floaters.Add(f.transform);
            }
            GameObject pf = Make("PipeFlow", g, new Vector3(4f, 0.4f, -152.7f), Quaternion.identity);
            AudioSource rush = Source(pf.transform, "WaterRush", bank != null ? bank.waterRushLoop : null, true, 1f, false);
            rush.minDistance = 1f; rush.maxDistance = 9f; rush.volume = 0.7f;
            CrouchZone[] pipeZones = StartsWith("Crawl_Pipe").Select(t => t.GetComponent<CrouchZone>()).Where(z => z != null).ToArray();
            pf.AddComponent<PipeFlow>().EditorConfigure(waterT != null ? waterT.GetComponent<Renderer>() : null, flow, floaters.ToArray(), rush, pipeZones);
            _log.AppendLine("  pipe flow: " + floaters.Count + " floaters, " + pipeZones.Length + " pipe zones for cracks");

            // the shining ladder that falls, then the shining bricks
            Transform ladder = Find("Ladder_Rusty");
            if (ladder != null)
            {
                var rungs = new List<ClimbInteractable>();
                foreach (Transform r in ladder.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Ladder_Rung")))
                {
                    ClimbInteractable ci = r.GetComponent<ClimbInteractable>();
                    if (ci == null) ci = Undo.AddComponent<ClimbInteractable>(r.gameObject);
                    rungs.Add(ci);
                }
                Renderer[] lr = ladder.GetComponentsInChildren<Renderer>(true);
                Renderer[] bricks = StartsWith("Hold_Block").Concat(StartsWith("Hold_Mark")).Select(t => t.GetComponent<Renderer>()).Where(r => r != null).ToArray();
                Light lg = GlowLight(g, "LadderGlow", ladder.position + new Vector3(0f, 1.4f, 0.55f), new Color(1f, 0.72f, 0.3f), 2.6f);
                Light bg = GlowLight(g, "BrickGlow", new Vector3(2.8f, 2.7f, -162.55f), new Color(1f, 0.85f, 0.2f), 3f);
                GameObject fl = Make("FallingLadder", g, ladder.position, Quaternion.identity);
                fl.AddComponent<FallingLadder>().EditorConfigure(ladder, rungs.ToArray(), lr, bricks, lg, bg, Vector3.forward);
                SetLabel("ClimbHint", "Climb up to the ledge");
                _log.AppendLine("  falling ladder: " + rungs.Count + " climbable rungs, " + bricks.Length + " brick renderers glow after the fall");
            }
            else _log.AppendLine("  WARNING: Ladder_Rusty not found");

            // reading the wall: he is down in the water, watching, laughing
            Transform wall = Find("Wall_DontLookDown");
            if (wall != null)
            {
                Vector3 spotPos = new Vector3(2.8f, 0.14f, -160.2f);
                Vector3 look = new Vector3(2f, 0f, -164f) - spotPos; look.y = 0f;
                Transform spot = Make("WatchSpot", g, spotPos, Quaternion.LookRotation(look)).transform;
                Make("WallReadWatch", g, wall.position, Quaternion.identity).AddComponent<NpcGazeTrigger>()
                    .EditorConfigure(SectionId.DamagedTunnel, npc, wall, spot);
                _log.AppendLine("  NPC_S4 watch: appears below in the water when the wall is read");
            }

            // after the squeeze, at the top of the steps: he laughs and runs ahead toward Section 5
            DisableFigure("Figure_S4_Apparition", "Figure_S4");
            Transform ft = Find("Figure_S4_Trigger");
            if (ft != null)
            {
                Transform[] run = { Point(g, "StairRun_0", new Vector3(11.4f, 0f, -180.0f)), Point(g, "StairRun_1", new Vector3(10.4f, 0f, -182.6f)), Point(g, "StairRun_2", new Vector3(10.2f, 0f, -185.5f)) };
                Make("StairRun", g, run[0].position, Quaternion.identity).AddComponent<NpcRunTrigger>()
                    .EditorConfigure(SectionId.DamagedTunnel, npc, ft.GetComponent<ZoneVolume>(), run, 0.5f);
            }

            // the squeeze between the walls: face the wall, hands on it, shuffle sideways
            ZoneVolume sz = Zone(g, "Shimmy_Zone", new Vector3(12.35f, 3.6f, -169.1f), new Vector3(1.7f, 2.4f, 7.6f));
            Make("WallShimmy", g, sz.transform.position, Quaternion.identity).AddComponent<WallShimmy>().EditorConfigure(sz, Vector3.right);

            // parkour over the last obstacles
            Vault(g, "Vault_Beam", ParkourVault.Move.Vault, new Vector3(10f, 0f, -183.05f),
                new[] { new Vector3(10f, 0f, -183.2f), new Vector3(10f, 0.05f, -183.9f), new Vector3(10f, 0f, -184.75f) }, new Vector3(10f, 0.44f, -183.9f), 1.0f, 0.5f);
            Vault(g, "Slide_Beams", ParkourVault.Move.Slide, new Vector3(10f, 0f, -185.55f),
                new[] { new Vector3(10f, 0f, -185.6f), new Vector3(10f, 0f, -186.5f), new Vector3(9.75f, 0f, -188.9f), new Vector3(9.6f, 0f, -189.85f) }, null, 1.5f, 0f);
            float top = 0.6f;
            foreach (Transform m in StartsWith("Obst_Mound")) top = Mathf.Max(top, RendererBounds(m.gameObject).max.y);
            top = Mathf.Min(top + 0.05f, 1.0f);
            Vault(g, "Climb_Panel", ParkourVault.Move.Climb, new Vector3(9.6f, 0f, -190.05f),
                new[] { new Vector3(9.6f, 0f, -189.95f), new Vector3(9.85f, top, -190.6f), new Vector3(10.0f, 0f, -191.7f) }, new Vector3(9.9f, top, -190.6f), 1.3f, 0.35f);
            _log.AppendLine("  wall shimmy zone, 3 parkour moves (vault beam, slide under beams, climb panel; panel top " + top.ToString("F2") + ")");
        }

        private static void Vault(Transform g, string name, ParkourVault.Move move, Vector3 zoneFloor, Vector3[] path, Vector3? hand, float secs, float arc)
        {
            ZoneVolume z = Zone(g, name + "_Zone", zoneFloor, new Vector3(2.4f, 2.4f, 0.45f));
            Transform[] pts = new Transform[path.Length];
            for (int i = 0; i < path.Length; i++) pts[i] = Point(z.transform, name + "_P" + i, path[i]);
            Transform h = hand.HasValue ? Point(z.transform, name + "_Hands", hand.Value) : null;
            Make(name, g, zoneFloor, Quaternion.identity).AddComponent<ParkourVault>().EditorConfigure(move, z, pts, h, secs, arc);
        }

        private static Light GlowLight(Transform parent, string name, Vector3 pos, Color c, float range)
        {
            GameObject go = Make(name, parent, pos, Quaternion.identity);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = 0f; l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        private static RockFall Rocks(Transform g, string name, Vector3 zoneFloor, Vector3 zoneSize, Vector3 area, float spread, int count, Mesh mesh, Material mat)
        {
            GameObject root = Make(name, g, area, Quaternion.identity);
            ZoneVolume z = zoneSize.sqrMagnitude > 0f ? Zone(g, name + "_Zone", zoneFloor, zoneSize) : null;
            float floor = FloorAt(area, area.y);
            float ceil = CeilingAt(new Vector3(area.x, floor, area.z), floor + 3f);
            var bodies = new List<Rigidbody>();
            Random.InitState(name.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                GameObject r;
                if (mesh != null)
                {
                    r = new GameObject("Rock" + i, typeof(MeshFilter), typeof(MeshRenderer));
                    r.GetComponent<MeshFilter>().sharedMesh = mesh;
                    if (mat != null) r.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }
                else r = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Undo.RegisterCreatedObjectUndo(r, "rock");
                r.name = "Rock" + i;
                r.transform.SetParent(root.transform, false);
                float s = Random.Range(0.7f, 1.35f);
                r.transform.localScale = Vector3.one * s;
                r.transform.rotation = Random.rotationUniform;
                r.transform.position = new Vector3(area.x + Random.Range(-spread, spread), Mathf.Max(floor + 1.6f, ceil - 0.35f), area.z + Random.Range(-spread, spread));
                foreach (Collider c in r.GetComponents<Collider>()) Object.DestroyImmediate(c);
                SphereCollider sc = r.AddComponent<SphereCollider>();
                sc.radius = mesh != null ? Mathf.Max(0.05f, mesh.bounds.extents.magnitude * 0.6f) : 0.5f;
                Rigidbody rb = r.AddComponent<Rigidbody>();
                rb.mass = 25f; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                r.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bodies.Add(rb);
            }
            RockFall rf = root.AddComponent<RockFall>();
            rf.EditorConfigure(z, bodies.ToArray());
            return rf;
        }

        // ================================================================== animator shared by the man and the player's body

        private static RuntimeAnimatorController BuildAnimator()
        {
            _log.AppendLine("\n--- animator");
            string path = GenDir + "/HumanoidHorror.controller";
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            c.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            c.AddParameter("Jump", AnimatorControllerParameterType.Bool);
            AnimationClip idle = ClipFrom(Anim + "HumanoidIdle.fbx", "Idle");
            AnimationClip walk = ClipFrom(Anim + "HumanoidWalk.fbx", "Walk");
            AnimationClip run = ClipFrom(Anim + "HumanoidRun.fbx", "Run");
            AnimationClip crouch = ClipFrom(Anim + "HumanoidCrouch.fbx", "CrouchIdle") ?? ClipFrom(Anim + "HumanoidCrouch.fbx", "Crouch");
            AnimationClip air = ClipFrom(Anim + "HumanoidMidAir.fbx", "MidAir") ?? ClipFrom(Anim + "HumanoidJumpAndFall.fbx", "Jump");

            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState loco = c.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            if (idle != null) tree.AddChild(idle, 0f);
            if (walk != null) tree.AddChild(walk, 1f);
            if (run != null) tree.AddChild(run, 2f);
            sm.defaultState = loco;
            AnimatorState cs = sm.AddState("Crouch");
            cs.motion = crouch;
            AnimatorState js = sm.AddState("Jump");
            js.motion = air;
            Transition(loco, cs, "Crouch", true); Transition(cs, loco, "Crouch", false);
            Transition(loco, js, "Jump", true); Transition(js, loco, "Jump", false);
            Transition(cs, js, "Jump", true);
            AnimatorControllerLayer[] layers = c.layers;
            layers[0].iKPass = true;
            c.layers = layers;
            EditorUtility.SetDirty(c);
            _log.AppendLine("  " + path + ": idle " + N(idle) + ", walk " + N(walk) + ", run " + N(run) + ", crouch " + N(crouch) + ", air " + N(air));
            return c;
        }

        private static string N(Object o) { return o != null ? o.name : "MISSING"; }

        private static void Transition(AnimatorState from, AnimatorState to, string param, bool when)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false; t.duration = 0.15f;
            t.AddCondition(when ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
        }

        private static AnimationClip ClipFrom(string fbx, string key)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name.Length)
                .FirstOrDefault(c => c.name.Contains(key));
        }

        // ================================================================== the mysterious man

        private static StalkerNPC BuildNpc(string name, SectionId section, StalkerNPC.Behaviour behaviour, Vector3 pos, RuntimeAnimatorController ctrl)
        {
            GameObject root = Make(name, _root, pos, Quaternion.identity);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(EthanPath);
            GameObject av = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            Undo.RegisterCreatedObjectUndo(av, "avatar");
            av.name = "Avatar";
            av.transform.localPosition = Vector3.zero;
            av.transform.localRotation = Quaternion.identity;
            av.transform.localScale = new Vector3(0.9f, 1.13f, 0.9f);     // too tall, too thin
            StripLightsAndStatic(av);
            RemoveColliders(av);
            Animator anim = av.GetComponent<Animator>();
            if (anim == null) anim = av.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            Texture nrm = AssetDatabase.LoadAssetAtPath<Texture>("Assets/Standard Assets/Characters/ThirdPersonCharacter/Textures/EthanNormals.png");
            Material skin = LitMaterial("M_StalkerSkin", new Color(0.035f, 0.033f, 0.04f), 0.82f, null, nrm);
            foreach (Renderer r in av.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(skin, r.sharedMaterials.Length).ToArray();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = false; smr.quality = SkinQuality.Bone2; }
            }
            Transform head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head != null)
            {
                Material eyes = LitMaterial("M_StalkerEyes", new Color(1f, 0.1f, 0.05f), 0.9f, null, null, new Color(6f, 0.5f, 0.2f));
                for (int s = -1; s <= 1; s += 2)
                {
                    GameObject e = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Undo.RegisterCreatedObjectUndo(e, "eye");
                    e.name = s < 0 ? "Eye_L" : "Eye_R";
                    Object.DestroyImmediate(e.GetComponent<Collider>());
                    e.GetComponent<Renderer>().sharedMaterial = eyes;
                    e.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    e.transform.position = head.position + root.transform.forward * 0.095f + Vector3.up * 0.045f + root.transform.right * (0.034f * s);
                    e.transform.localScale = new Vector3(0.026f, 0.018f, 0.012f);
                    e.transform.SetParent(head, true);
                }
            }
            AudioSource steps = Source(root.transform, "Steps", null, true, 1f, false);
            steps.minDistance = 2f; steps.maxDistance = 18f; steps.volume = 0.9f;
            StalkerNPC npc = root.AddComponent<StalkerNPC>();
            npc.EditorConfigure(section, behaviour, av, anim, head, steps, new Transform[0]);
            if (behaviour != StalkerNPC.Behaviour.Wander)
            {
                var so = new SerializedObject(npc);
                so.FindProperty("laughInDark").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            av.SetActive(false);
            int tris = av.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(r => r.sharedMesh != null ? r.sharedMesh.triangles.Length / 3 : 0);
            _log.AppendLine("  " + name + ": Ethan avatar, black wet skin, glowing eyes, " + tris + " tris, head " + (head != null ? head.name : "NOT FOUND"));
            return npc;
        }

        // ================================================================== the player's own body (Section 4)

        private static void BuildPlayerBody(RuntimeAnimatorController ctrl)
        {
            _log.AppendLine("\n--- player body");
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath);
            if (model == null) { _log.AppendLine("  WARNING: " + BodyPath + " missing"); return; }
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { BodyTex.TrimEnd('/') }))
            {
                var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                if (ti == null) continue;
                bool changed = ti.maxTextureSize != 1024;
                ti.maxTextureSize = 1024;
                TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                if (!android.overridden || android.maxTextureSize != 1024 || android.format != TextureImporterFormat.ASTC_6x6)
                {
                    android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.ASTC_6x6;
                    ti.SetPlatformTextureSettings(android); changed = true;
                }
                if (changed) ti.SaveAndReimport();
            }
            Texture diff = AssetDatabase.LoadAssetAtPath<Texture>(BodyTex + "Ch32_1001_Diffuse.png");
            Texture nrm = AssetDatabase.LoadAssetAtPath<Texture>(BodyTex + "Ch32_1001_Normal.png");
            Material mat = LitMaterial("M_PlayerBody", Color.white, 0.35f, diff, nrm);

            GameObject av = (GameObject)PrefabUtility.InstantiatePrefab(model, _root);
            Undo.RegisterCreatedObjectUndo(av, "body");
            av.name = "PlayerBody";
            av.transform.SetPositionAndRotation(new Vector3(10f, 0f, -147.4f), Quaternion.Euler(0f, 180f, 0f));
            StripLightsAndStatic(av);
            RemoveColliders(av);
            foreach (MonoBehaviour mb in av.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            Animator anim = av.GetComponent<Animator>();
            if (anim == null) anim = av.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Renderer[] body = av.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in body)
            {
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = true; smr.quality = SkinQuality.Bone2; }
            }
            Transform rig = Find("Complete XR Origin Set Up Variant");
            Renderer[] hands = rig != null
                ? rig.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("hands:")).Cast<Renderer>().ToArray()
                : new Renderer[0];
            PlayerBody pb = av.AddComponent<PlayerBody>();
            pb.EditorConfigure(av.transform, body, hands);
            int tris = av.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(r => r.sharedMesh != null ? r.sharedMesh.triangles.Length / 3 : 0);
            _log.AppendLine("  Ch32 body (1024 ASTC textures), " + tris + " tris, IK arms; hides " + hands.Length + " controller hand meshes while shown; humanoid " + anim.isHuman);
        }
    }
}
