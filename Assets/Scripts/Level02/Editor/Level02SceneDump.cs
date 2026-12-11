using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FearExposure.Confined.EditorTools
{
    /// <summary>
    /// Writes the open scene's hierarchy (path, active, world position, renderer bounds, components) to Logs/SceneDump.txt.
    /// Read-only. Menu: Tools > Level02 > Dump Scene. Also runs from Temp/SceneDump.request when the editor is idle.
    /// </summary>
    public static class Level02SceneDump
    {
        private static double _next;

        [InitializeOnLoadMethod]
        private static void Hook() { EditorApplication.update -= Poll; EditorApplication.update += Poll; }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists("Temp/SceneDump.request")) { File.Delete("Temp/SceneDump.request"); Dump(); }
        }

        [MenuItem("Tools/Level02/Dump Scene")]
        public static void Dump()
        {
            StringBuilder sb = new StringBuilder();
            Scene s = SceneManager.GetActiveScene();
            sb.AppendLine("scene " + s.path + " dirty=" + s.isDirty);
            foreach (GameObject r in s.GetRootGameObjects()) Walk(r.transform, "", sb);
            File.WriteAllText("Logs/SceneDump.txt", sb.ToString());
            Debug.Log("[SceneDump] wrote Logs/SceneDump.txt");
        }

        private static void Walk(Transform t, string prefix, StringBuilder sb)
        {
            string path = prefix + "/" + t.name;
            Vector3 p = t.position;
            sb.Append(path).Append(t.gameObject.activeSelf ? "" : " [off]")
              .Append(" p=").Append(p.x.ToString("0.00")).Append(',').Append(p.y.ToString("0.00")).Append(',').Append(p.z.ToString("0.00"))
              .Append(" r=").Append(t.eulerAngles.y.ToString("0"));
            Renderer rd = t.GetComponent<Renderer>();
            if (rd != null)
            {
                Bounds b = rd.bounds;
                sb.Append(" b=").Append(b.center.x.ToString("0.0")).Append(',').Append(b.center.y.ToString("0.0")).Append(',').Append(b.center.z.ToString("0.0"))
                  .Append(" s=").Append(b.size.x.ToString("0.00")).Append(',').Append(b.size.y.ToString("0.00")).Append(',').Append(b.size.z.ToString("0.00"));
                if (rd.sharedMaterial != null) sb.Append(" m=").Append(rd.sharedMaterial.name);
            }
            sb.Append(" {");
            foreach (Component c in t.GetComponents<Component>())
            {
                if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer) continue;
                sb.Append(c.GetType().Name).Append(' ');
            }
            sb.AppendLine("}");
            for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), path, sb);
        }
    }
}
