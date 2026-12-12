using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// End of Section 4: the fallen beam, the low beam + bent pipe and the collapsed panel are cleared with a
    /// short parkour move instead of fiddly walking. Walk into the marked spot facing the obstacle and the body
    /// vaults / slides / climbs over it along a smooth arc; the player's own body (legs, arms, hands planting on
    /// the obstacle) is visible during the move. Movement returns at the landing point.
    /// </summary>
    public class ParkourVault : MonoBehaviour
    {
        public enum Move { Vault = 0, Slide = 1, Climb = 2 }

        [SerializeField] private Move move = Move.Vault;
        [SerializeField] private ZoneVolume zone;
        [Tooltip("Feet path: start, top / under point(s), landing. World floor points.")]
        [SerializeField] private Transform[] path;
        [Tooltip("Where the hands plant (top of the obstacle).")]
        [SerializeField] private Transform handPlant;
        [SerializeField] private float seconds = 1.1f;
        [SerializeField] private float arcHeight = 0.55f;
#pragma warning disable 0414
        [Tooltip("No longer used: the slide keeps the feet on the floor (kept so the saved scene value still loads).")]
        [SerializeField] private float slideDrop = 0.75f;
#pragma warning restore 0414

        private bool _busy;
        private float _cooldown;
        /// <summary>True while any ParkourVault is moving the body (one move at a time).</summary>
        public static bool AnyBusy { get; private set; }

        private void OnEnable() { if (zone != null) zone.Entered += OnZone; }
        private void OnDisable()
        {
            if (zone != null) zone.Entered -= OnZone;
            if (_busy) { AnyBusy = false; _busy = false; CrouchController.ExternalControl = false; }
        }

        private void Update()
        {
            if (zone != null && zone.PlayerInside) OnZone();
        }

        private void OnZone()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            PlayerRig rig = PlayerRig.Instance;
            if (_busy || AnyBusy || Time.time < _cooldown || PassageAssist.Gliding || CrouchController.ExternalControl) return;
            if (d == null || !d.Running || d.Busy || d.Paused || d.CurrentSection != SectionId.DamagedTunnel || rig == null || rig.Head == null) return;
            if (path == null || path.Length < 2 || path[0] == null || path[path.Length - 1] == null) return;
            Vector3 travel = path[path.Length - 1].position - path[0].position; travel.y = 0f;
            Vector3 look = rig.Head.forward; look.y = 0f;
            if (Vector3.Dot(travel.normalized, look.normalized) < 0.2f) return;   // only when heading over it
            Vector3 from = rig.FeetPosition - path[0].position; from.y = 0f;
            if (Vector3.Dot(from, travel.normalized) > 0.3f) return;               // already past the start: no move backwards
            StartCoroutine(Run(rig));
        }

        private IEnumerator Run(PlayerRig rig)
        {
            _busy = true;
            AnyBusy = true;
            CrouchController.ExternalControl = true;
            rig.SetMovementEnabled(false, true);
            rig.SetCharacterControllerEnabled(false);
            PlayerBody body = PlayerBody.Instance;
            if (body != null) { body.ForceShow = true; body.SetPose(move == Move.Slide, move != Move.Slide); }
            HorrorFX fx = HorrorFX.Instance;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null && a.Bank.footsteps != null && a.Bank.footsteps.Length > 0) a.Play2D(a.Bank.footsteps[0], 0.6f);

            Vector3 start = rig.FeetPosition;
            Vector3 end = path[path.Length - 1].position;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.2f, seconds);
                float e = Mathf.SmoothStep(0f, 1f, t);
                Vector3 p = Along(start, e);
                float lift = 0f;
                if (move == Move.Vault || move == Move.Climb) lift = Mathf.Sin(e * Mathf.PI) * arcHeight;
                // Slide: feet stay on the floor; the Duck_Beam crouch zone lowers the view under the beams.
                // (Sinking the rig here pushed the already-lowered view through the floor.)
                Vector3 feet = p + Vector3.up * lift;
                Vector3 cur = rig.FeetPosition;
                rig.RigRoot.position += feet - cur;
                if (body != null)
                {
                    body.SetFloorOverride(move == Move.Slide ? p.y : feet.y);
                    if (handPlant != null && move != Move.Slide && e > 0.15f && e < 0.7f)
                    {
                        Vector3 right = Vector3.Cross(Vector3.up, (end - start).normalized);
                        Quaternion down = Quaternion.LookRotation((end - start).normalized, Vector3.up) * Quaternion.Euler(70f, 0f, 0f);
                        body.SetHandTargets(handPlant.position - right * 0.22f, down, handPlant.position + right * 0.22f, down);
                    }
                    else body.ClearHandTargets();
                }
                yield return null;
            }
            Vector3 final = rig.FeetPosition;
            rig.RigRoot.position += end - final;
            Physics.SyncTransforms();
            // never hand the body back inside debris: step forward (or slightly back) to the nearest clear spot
            Vector3 safe = PassageAssist.FindClearFeet(rig, rig.FeetPosition, end - start, 1.2f);
            rig.RigRoot.position += safe - rig.FeetPosition;
            Physics.SyncTransforms();
            if (fx != null) fx.Shake(0.15f, 0.25f);
            rig.Pulse(0.4f, 0.12f);
            if (a != null && a.Bank != null && a.Bank.footsteps != null && a.Bank.footsteps.Length > 1) a.Play2D(a.Bank.footsteps[1], 0.8f);
            rig.SetCharacterControllerEnabled(true);
            if (body != null) { body.ClearHandTargets(); body.SetFloorOverride(null); body.SetPose(false, false); body.ForceShow = false; }
            CrouchController.ExternalControl = false;
            rig.SetMovementEnabled(true, true);
            AnyBusy = false;
            _cooldown = Time.time + 1.5f;
            _busy = false;
            yield break;
        }

        /// <summary>Point along the path (first point replaced by where the player actually stands).</summary>
        private Vector3 Along(Vector3 start, float e)
        {
            float total = Vector3.Distance(start, path[Mathf.Min(1, path.Length - 1)].position);
            for (int i = 2; i < path.Length; i++) total += Vector3.Distance(path[i - 1].position, path[i].position);
            float d = e * total;
            Vector3 a = start;
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 b = path[i].position;
                float seg = Vector3.Distance(a, b);
                if (d <= seg || i == path.Length - 1) return Vector3.Lerp(a, b, seg > 0f ? Mathf.Clamp01(d / seg) : 1f);
                d -= seg;
                a = b;
            }
            return path[path.Length - 1].position;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Move m, ZoneVolume z, Transform[] p, Transform hand, float secs, float arc)
        {
            move = m; zone = z; path = p; handPlant = hand; seconds = secs; arcHeight = arc;
        }
#endif
    }
}
