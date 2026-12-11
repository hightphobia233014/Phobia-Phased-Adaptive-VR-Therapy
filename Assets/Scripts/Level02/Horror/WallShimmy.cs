using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 squeeze between two walls (after the green-light crawlspace): the player turns to face the
    /// wall, puts both hands flat on it, and shuffles sideways with the left stick (left / right, or A / D on
    /// the keyboard). The body tilts into each step and the arms/hands of the player's body stay pressed to
    /// the wall. Leaving either end of the gap gives normal walking back.
    /// </summary>
    public class WallShimmy : MonoBehaviour
    {
        [SerializeField] private ZoneVolume zone;
        [Tooltip("Direction the player faces while in the gap (toward the wall).")]
        [SerializeField] private Vector3 faceWall = Vector3.right;
        [SerializeField] private float speed = 0.45f;
        [SerializeField] private float leanDegrees = 5f;
        [SerializeField] private string prompt = "Too tight to walk. Hands flat on the wall - push the LEFT STICK left / right to shuffle sideways.";
        [SerializeField] private InputAction move = new InputAction("ShimmyMove", InputActionType.Value);

        public bool Active { get; private set; }

        private float _lean, _phase;
        private float _cooldown;

        private void Awake()
        {
            if (move.bindings.Count == 0)
            {
                move.AddBinding("<XRController>{LeftHand}/primary2DAxis");
                move.AddBinding("<XRController>{LeftHand}/thumbstick");
                move.AddCompositeBinding("2DVector").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s");
            }
        }

        private void OnEnable() { move.Enable(); }
        private void OnDisable() { move.Disable(); if (Active) End(); }

        private void Update()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            PlayerRig rig = PlayerRig.Instance;
            if (d == null || rig == null || rig.Head == null || zone == null) return;
            bool inside = d.Running && !d.Busy && !d.Paused && d.CurrentSection == SectionId.DamagedTunnel && zone.Contains(rig.FeetPosition + Vector3.up * 0.5f);
            if (inside && !Active && Time.time > _cooldown) StartCoroutine(Begin(rig));
            else if (!inside && Active) End();
            if (!Active) return;

            Vector3 wall = faceWall; wall.y = 0f; wall.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, wall);         // player's right while facing the wall
            float x = Mathf.Clamp(move.ReadValue<Vector2>().x, -1f, 1f);
            if (Mathf.Abs(x) < 0.15f) x = 0f;
            if (rig.Controller != null && rig.Controller.enabled && x != 0f)
                rig.Controller.Move(right * x * speed * Time.deltaTime + Vector3.down * 0.5f * Time.deltaTime);
            _phase += Mathf.Abs(x) * Time.deltaTime * 5f;
            _lean = Mathf.MoveTowards(_lean, -x * leanDegrees + Mathf.Sin(_phase) * 1.2f * Mathf.Abs(x), Time.deltaTime * 20f);
            HorrorFX.Instance?.SetLean(_lean);
            if (x != 0f && Random.value < Time.deltaTime * 1.5f)
            {
                ConfinedAudio a = ConfinedAudio.Instance;
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.scrape, rig.Head.position + wall * 0.3f, 0.35f, 1f);
            }
            PlaceHands(rig, wall, right, x);
        }

        private IEnumerator Begin(PlayerRig rig)
        {
            Active = true;
            CrouchController.ExternalControl = true;
            rig.SetMovementEnabled(false, false);
            Vector3 wall = faceWall; wall.y = 0f;
            float yaw = Quaternion.LookRotation(wall.normalized).eulerAngles.y;
            HorrorFX fx = HorrorFX.Instance;
            fx?.Veil(1f, 0.15f);
            yield return new WaitForSeconds(0.16f);
            rig.TeleportFeetTo(rig.FeetPosition, yaw);
            fx?.Veil(0f, 0.25f);
            if (PlayerBody.Instance != null) PlayerBody.Instance.ForceShow = true;
            ConfinedDirector.Current?.Toast(prompt, 6f);
            rig.Pulse(0.3f, 0.1f);
        }

        private void End()
        {
            Active = false;
            _cooldown = Time.time + 1.5f;
            CrouchController.ExternalControl = false;
            HorrorFX.Instance?.SetLean(0f);
            _lean = 0f;
            if (PlayerBody.Instance != null) { PlayerBody.Instance.ClearHandTargets(); PlayerBody.Instance.ForceShow = false; }
            PlayerRig.Instance?.SetMovementEnabled(true, true);
        }

        private void PlaceHands(PlayerRig rig, Vector3 wall, Vector3 right, float x)
        {
            PlayerBody body = PlayerBody.Instance;
            if (body == null) return;
            Vector3 head = rig.Head.position;
            float dist = 0.35f;
            if (Physics.Raycast(head, wall, out RaycastHit hit, 0.9f, ~0, QueryTriggerInteraction.Ignore)) dist = Mathf.Max(0.18f, hit.distance - 0.03f);
            Vector3 onWall = head + wall * dist - Vector3.up * 0.25f;
            // hands walk along the wall: the leading hand reaches, the other follows
            float step = Mathf.Sin(_phase) * 0.08f;
            Vector3 l = onWall - right * (0.3f - step) + Vector3.up * 0.05f;
            Vector3 r = onWall + right * (0.3f + step);
            // palm flat on the wall, fingers up: a virtual controller whose palm side points at the wall
            Quaternion lRot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, wall));
            Quaternion rRot = Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, -wall));
            body.SetHandTargets(l, lRot, r, rRot);
        }

#if UNITY_EDITOR
        public void EditorConfigure(ZoneVolume z, Vector3 face) { zone = z; faceWall = face; }
#endif
    }
}
