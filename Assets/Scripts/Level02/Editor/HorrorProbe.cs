using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Play-mode test driver for the horror pass. Write commands (one per line) to Temp/HorrorProbe.apply while
    /// in Play mode; results go to Logs/HorrorProbe.log and screenshots to Logs/Probe_*.png.
    /// Commands: begin | goto &lt;sectionIndex&gt; | tp x y z yaw | call &lt;object&gt; &lt;Component&gt; &lt;method&gt; | wait s | shot name | state
    /// </summary>
    [InitializeOnLoad]
    public static class HorrorProbe
    {
        private const string Req = "Temp/HorrorProbe.apply";
        private const string LogPath = "Logs/HorrorProbe.log";
        private static readonly Queue<string> _cmds = new Queue<string>();
        private static double _waitUntil, _lastPoll;
        private static readonly StringBuilder _log = new StringBuilder();

        static HorrorProbe()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += (msg, st, type) =>
            {
                if (_cmds.Count == 0 && _waitUntil < EditorApplication.timeSinceStartup) return;
                if (type == LogType.Exception || type == LogType.Error) _log.AppendLine("  [" + type + "] " + msg + "\n" + st.Split('\n').FirstOrDefault());
                else if (msg.Contains("Stalker") || msg.Contains("Horror")) _log.AppendLine("  [log] " + msg);
            };
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (_cmds.Count == 0)
            {
                if (now - _lastPoll < 1.0) return;
                _lastPoll = now;
                if (!File.Exists(Req)) return;
                foreach (string l in File.ReadAllLines(Req)) if (!string.IsNullOrWhiteSpace(l)) _cmds.Enqueue(l.Trim());
                File.Delete(Req);
                _log.Clear();
                _log.AppendLine("=== probe " + DateTime.Now);
                return;
            }
            if (now < _waitUntil) return;
            string c = _cmds.Dequeue();
            try { Run(c); } catch (Exception e) { _log.AppendLine("  FAILED " + c + ": " + e); }
            if (_cmds.Count == 0) { _log.AppendLine("done"); File.WriteAllText(LogPath, _log.ToString()); }
        }

        private static void Run(string c)
        {
            string[] a = c.Split(' ');
            _log.AppendLine("> " + c);
            ConfinedDirector d = ConfinedDirector.Current;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            switch (a[0])
            {
                case "wait": _waitUntil = EditorApplication.timeSinceStartup + float.Parse(a[1]); break;
                case "begin":
                    typeof(ConfinedDirector).GetMethod("BeginGame", F).Invoke(d, new object[] { IntensityMode.Full });
                    break;
                case "goto":
                {
                    SectionId id = (SectionId)int.Parse(a[1]);
                    typeof(ConfinedDirector).GetMethod("TeleportToCheckpoint", F).Invoke(d, new object[] { id });
                    typeof(ConfinedDirector).GetMethod("StartSection", F).Invoke(d, new object[] { id });
                    PlayerRig.Instance?.SetMovementEnabled(true, true);
                    break;
                }
                case "tp":
                    PlayerRig.Instance.TeleportFeetTo(new Vector3(float.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3])), float.Parse(a[4]));
                    break;
                case "call":
                {
                    GameObject go = FindAny(a[1]);
                    if (go == null) { _log.AppendLine("  no object " + a[1]); break; }
                    Component comp = go.GetComponents<Component>().FirstOrDefault(x => x != null && x.GetType().Name == a[2]);
                    if (comp == null) { _log.AppendLine("  no component " + a[2]); break; }
                    MethodInfo m = comp.GetType().GetMethods(F).FirstOrDefault(x => x.Name == a[3] && x.GetParameters().Length == 0);
                    object r = m.Invoke(comp, null);
                    if (r is System.Collections.IEnumerator e && comp is MonoBehaviour mb) mb.StartCoroutine(e);
                    break;
                }
                case "shot":
                    ScreenCapture.CaptureScreenshot("Logs/Probe_" + a[1] + ".png");
                    break;
                case "state": State(d); break;
                case "view":
                {
                    // view name x y z yaw pitch  -> renders a still from a free camera (the simulator's head sits too high)
                    var go = new GameObject("ProbeCam") { hideFlags = HideFlags.HideAndDontSave };
                    Camera cam = go.AddComponent<Camera>();
                    Camera main = Camera.main;
                    if (main != null) { cam.CopyFrom(main); cam.stereoTargetEye = StereoTargetEyeMask.None; }
                    cam.fieldOfView = 80f; cam.nearClipPlane = 0.03f;
                    if (a.Length > 7 && a[7] == "nopost") { var ucd = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam); ucd.renderPostProcessing = false; }
                    if (a.Length > 7 && a[7] == "ambient") _log.AppendLine("  ambient " + RenderSettings.ambientMode + " " + RenderSettings.ambientLight + " sky " + RenderSettings.ambientSkyColor + " fog " + RenderSettings.fog + " cam " + (main != null ? main.name + " pp=" + UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(main).renderPostProcessing + " mask=" + main.cullingMask : "none"));
                    go.transform.SetPositionAndRotation(new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4])), Quaternion.Euler(float.Parse(a[6]), float.Parse(a[5]), 0f));
                    var rt = new RenderTexture(960, 540, 24);
                    if (a.Length > 7 && a[7] == "main" && main != null)
                    {
                        // render through the real player camera (same lights/renderer state the player gets)
                        Vector3 mp = main.transform.position; Quaternion mr = main.transform.rotation; float fov = main.fieldOfView;
                        var eye = main.stereoTargetEye;
                        main.stereoTargetEye = StereoTargetEyeMask.None;
                        main.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                        main.fieldOfView = 80f;
                        main.targetTexture = rt; main.Render(); main.targetTexture = null;
                        main.transform.SetPositionAndRotation(mp, mr); main.fieldOfView = fov; main.stereoTargetEye = eye;
                    }
                    else
                    {
                        cam.targetTexture = rt;
                        cam.Render();
                    }
                    RenderTexture.active = rt;
                    var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes("Logs/View_" + a[1] + ".png", tex.EncodeToPNG());
                    cam.targetTexture = null;
                    UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(go);
                    break;
                }
                case "viewat":
                {
                    // viewat name object dist height : look at an object from in front of it
                    GameObject t = FindAny(a[2]);
                    if (t == null) { _log.AppendLine("  missing " + a[2]); break; }
                    float dist = float.Parse(a[3]), h = float.Parse(a[4]);
                    Vector3 target = t.transform.position + Vector3.up * 1.1f;
                    Vector3 from = t.transform.position + t.transform.forward * dist + Vector3.up * h;
                    Quaternion q = Quaternion.LookRotation(target - from);
                    Vector3 e = q.eulerAngles;
                    Run("view " + a[1] + " " + from.x + " " + from.y + " " + from.z + " " + e.y + " " + e.x);
                    break;
                }
                case "light":
                {
                    Vector3 p = new Vector3(float.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]));
                    UnityEngine.Rendering.SphericalHarmonicsL2 sh;
                    LightProbes.GetInterpolatedProbe(p, null, out sh);
                    _log.AppendLine("  probe L0 rgb=" + sh[0, 0].ToString("F2") + "," + sh[1, 0].ToString("F2") + "," + sh[2, 0].ToString("F2") + " ambientMode=" + RenderSettings.ambientMode + " ambientLight=" + RenderSettings.ambientLight + " intensity=" + RenderSettings.ambientIntensity + " lightmaps=" + LightmapSettings.lightmaps.Length);
                    foreach (string n in new[] { "Floor", "WallLeft", "Ceiling" })
                    {
                        GameObject g = FindAny(n);
                        Renderer r = g != null ? g.GetComponent<Renderer>() : null;
                        if (r != null) _log.AppendLine("  " + n + " lightmapIndex=" + r.lightmapIndex + " scaleOffset=" + r.lightmapScaleOffset + " mat=" + r.sharedMaterial.name + " layer=" + r.gameObject.layer + " rlm=" + r.renderingLayerMask + " probes=" + r.lightProbeUsage + " enabled=" + r.enabled);
                    }
                    foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (Vector3.Distance(l.transform.position, p) < 9f) _log.AppendLine("  light " + l.name + " " + l.type + " i=" + l.intensity + " c=" + l.color + " range=" + l.range + " enabled=" + l.enabled + " bake=" + l.bakingOutput.lightmapBakeType + " mask=" + l.cullingMask + " rl=" + l.renderingLayerMask + " active=" + l.gameObject.activeInHierarchy);
                    break;
                }
                case "probes":
                {
                    LightProbes lp = LightmapSettings.lightProbes;
                    if (lp == null) { _log.AppendLine("  no probes"); break; }
                    Vector3[] pos = lp.positions; var sh = lp.bakedProbes;
                    _log.AppendLine("  probes " + pos.Length);
                    var vals = new List<float>();
                    for (int i = 0; i < pos.Length; i++)
                    {
                        float m = Mathf.Max(sh[i][0, 0], Mathf.Max(sh[i][1, 0], sh[i][2, 0]));
                        vals.Add(m);
                        if (m > float.Parse(a[1])) _log.AppendLine("  hot " + i + " at " + pos[i] + " L0=" + sh[i][0, 0].ToString("F1") + "," + sh[i][1, 0].ToString("F1") + "," + sh[i][2, 0].ToString("F1"));
                    }
                    vals.Sort();
                    _log.AppendLine("  median " + vals[vals.Count / 2] + " p90 " + vals[(int)(vals.Count * 0.9f)] + " max " + vals[vals.Count - 1]);
                    break;
                }
                case "resetsave": LevelProgress.SavedConfinedSection = 0; break;
                case "inside":
                {
                    // inside x y z : active renderers whose bounds contain the point, and what a ray toward -z / +z hits
                    Vector3 p = new Vector3(float.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]));
                    foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        if (r.enabled && r.gameObject.activeInHierarchy && r.bounds.Contains(p))
                            _log.AppendLine("  contains: " + r.name + " parent=" + (r.transform.parent != null ? r.transform.parent.name : "-") + " mat=" + (r.sharedMaterial != null ? r.sharedMaterial.name + "/" + r.sharedMaterial.shader.name : "none") + " size=" + r.bounds.size);
                    break;
                }
                case "vis":
                {
                    GameObject go = FindAny(a[1]);
                    _log.AppendLine("  " + a[1] + (go == null ? " missing" : " active=" + go.activeInHierarchy + " pos=" + go.transform.position + " rot=" + go.transform.eulerAngles));
                    break;
                }
                default: _log.AppendLine("  unknown"); break;
            }
        }

        private static GameObject FindAny(string name)
        {
            return Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.name == name && t.gameObject.scene.IsValid()).Select(t => t.gameObject).FirstOrDefault();
        }

        private static void State(ConfinedDirector d)
        {
            var sb = _log;
            if (d != null) sb.AppendLine("  director running=" + d.Running + " section=" + d.CurrentSection + " timed=" + d.SectionTimed + " left=" + d.SectionTimeLeft.ToString("F1"));
            if (PlayerRig.Instance != null) sb.AppendLine("  feet=" + PlayerRig.Instance.FeetPosition + " head=" + PlayerRig.Instance.Head.position);
            if (HorrorFX.Instance != null) sb.AppendLine("  veil=" + HorrorFX.Instance.VeilAlpha);
            sb.AppendLine("  speedScale=" + CrouchController.GlobalSpeedScale);
            foreach (StalkerNPC n in UnityEngine.Object.FindObjectsByType<StalkerNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Transform vis = n.transform.Find("Avatar");
                sb.AppendLine("  " + n.name + " visible=" + (vis != null && vis.gameObject.activeInHierarchy) + " pos=" + n.transform.position);
            }
            ClockHud ch = UnityEngine.Object.FindAnyObjectByType<ClockHud>();
            if (ch != null)
            {
                CanvasGroup cg = ch.GetComponentInChildren<CanvasGroup>(true);
                sb.AppendLine("  clock alpha=" + (cg != null ? cg.alpha.ToString("F2") : "?") + " at " + ch.transform.position);
            }
            PlayerBody pb = UnityEngine.Object.FindAnyObjectByType<PlayerBody>();
            if (pb != null) sb.AppendLine("  body at " + pb.transform.position + " shown=" + pb.GetComponentsInChildren<Renderer>().Any(r => r.enabled));
        }
    }
}
