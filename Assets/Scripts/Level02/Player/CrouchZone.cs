using System.Collections.Generic;
using UnityEngine;

namespace FearExposure.Confined
{
    public enum TightSpaceKind
    {
        Crouch = 0,   // low beams, 1.0-1.4 m ceilings
        Crawl = 1,    // ducts, pipes, crawlspace under 1 m: grip both hands and pull
        Squeeze = 2   // 0.6 m cracks: turn sideways, movement slows
    }

    /// <summary>
    /// A low or narrow space. While the player's head is inside the box, CrouchController lowers the view to
    /// maxEyeHeight (so seated players crouch / crawl automatically, design doc "Seated mode") and slows movement.
    /// Collider-free box test, like ZoneVolume. Local +Z = the way through (used by Squeeze).
    /// </summary>
    public class CrouchZone : MonoBehaviour
    {
        internal static readonly List<CrouchZone> Active = new List<CrouchZone>();

        [SerializeField] private TightSpaceKind kind = TightSpaceKind.Crouch;
        [SerializeField] private Vector3 center = Vector3.zero;
        [SerializeField] private Vector3 size = new Vector3(1.2f, 2f, 3f);
        [Tooltip("Eye height above the floor of this zone (metres).")]
        [SerializeField] private float maxEyeHeight = 1.1f;
        [SerializeField] private float floorY;
        [SerializeField, Range(0.1f, 1f)] private float speedScale = 0.6f;
        [Tooltip("0..1: how loud breathing / heartbeat get in here.")]
        [SerializeField, Range(0f, 1f)] private float tightness = 0.5f;

        public TightSpaceKind Kind => kind;
        public float MaxEyeWorldY => floorY + maxEyeHeight;
        public float SpeedScale => speedScale;
        public float Tightness => tightness;

        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() { Active.Remove(this); }

        public bool Contains(Vector3 worldPoint)
        {
            Vector3 p = transform.InverseTransformPoint(worldPoint) - center;
            Vector3 h = size * 0.5f;
            return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = kind == TightSpaceKind.Crawl ? new Color(1f, 0.5f, 0.1f) : kind == TightSpaceKind.Squeeze ? Color.red : Color.yellow;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(center, size);
        }

#if UNITY_EDITOR
        public void EditorConfigure(TightSpaceKind k, Vector3 c, Vector3 s, float eye, float floor, float speed, float tight)
        {
            kind = k; center = c; size = s; maxEyeHeight = eye; floorY = floor; speedScale = speed; tightness = tight;
        }
#endif
    }
}
