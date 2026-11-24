using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// Keeps a world-space canvas in front of the player, comfortably, like a floating tablet
    /// ("lazy follow" - the comfortable VR pattern).
    ///
    /// It now follows the head in ALL directions: turn left/right OR look up/down and, once you look
    /// past the dead zone, the panel glides back into view. (The old version only followed yaw and
    /// stayed at eye height, so looking down at the drop left the instructions behind.)
    /// The panel never locks rigidly to the head, which would cause motion sickness.
    /// Put on a World Space Canvas root.
    /// </summary>
    public class FollowPanel : MonoBehaviour
    {
        [SerializeField] private float distance = 1.8f;
        [Tooltip("Height relative to the eyes. Negative = slightly below eye level (more comfortable).")]
        [SerializeField] private float heightOffset = -0.2f;
        [SerializeField] private float smoothTime = 0.5f;
        [Tooltip("Degrees you can look left/right away before the panel starts moving back to you.")]
        [SerializeField] private float angleDeadZone = 25f;
        [SerializeField] private float distanceTolerance = 0.7f;

        [Header("Look up / down")]
        [Tooltip("ON = the panel also follows when you look up or down.")]
        [SerializeField] private bool followPitch = true;
        [Tooltip("Degrees you can look up/down away from the panel before it follows.")]
        [SerializeField] private float verticalDeadZone = 22f;
        [Tooltip("Furthest the panel will go above the horizon (degrees).")]
        [SerializeField] private float maxPitchUp = 45f;
        [Tooltip("Furthest the panel will go below the horizon (degrees). Keep it under 70 so it never sits under your feet.")]
        [SerializeField] private float maxPitchDown = 60f;

        private Vector3 _velocity;
        private bool _recentering;

        private void OnEnable()
        {
            Snap();
        }

        /// <summary>Instantly place the panel in front of the player.</summary>
        public void Snap()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            transform.position = TargetPosition(rig.Head);
            FaceHead(rig.Head);
            _velocity = Vector3.zero;
            _recentering = false;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            if (v.sqrMagnitude < 0.0001f) return Vector3.forward;
            return v.normalized;
        }

        /// <summary>Head pitch in degrees: positive = looking down.</summary>
        private static float PitchDown(Vector3 dir)
        {
            return Mathf.Asin(Mathf.Clamp(-dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        private Vector3 TargetPosition(Transform head)
        {
            Vector3 flat = Flat(head.forward);
            float pitch = 0f;
            if (followPitch) pitch = Mathf.Clamp(PitchDown(head.forward), -maxPitchUp, maxPitchDown);

            Vector3 right = Vector3.Cross(Vector3.up, flat);
            Vector3 dir = Quaternion.AngleAxis(pitch, right) * flat;
            // The comfort offset fades out as the panel moves up/down, so it stays centred in view.
            float offset = heightOffset * Mathf.Cos(pitch * Mathf.Deg2Rad);
            return head.position + dir * distance + Vector3.up * offset;
        }

        private void LateUpdate()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            Transform head = rig.Head;

            Vector3 toPanel = transform.position - head.position;
            Vector3 flatToPanel = toPanel;
            flatToPanel.y = 0f;
            Vector3 flatForward = head.forward;
            flatForward.y = 0f;

            float yawAngle = 0f;
            if (flatToPanel.sqrMagnitude > 0.0001f && flatForward.sqrMagnitude > 0.0001f)
                yawAngle = Vector3.Angle(flatForward, flatToPanel);

            float pitchAngle = 0f;
            if (followPitch && toPanel.sqrMagnitude > 0.0001f)
            {
                float headPitch = Mathf.Clamp(PitchDown(head.forward), -maxPitchUp, maxPitchDown);
                pitchAngle = Mathf.Abs(headPitch - PitchDown(toPanel));
            }

            float dist = toPanel.magnitude;

            if (yawAngle > angleDeadZone || pitchAngle > verticalDeadZone || Mathf.Abs(dist - distance) > distanceTolerance)
                _recentering = true;

            if (_recentering)
            {
                Vector3 target = TargetPosition(head);
                transform.position = Vector3.SmoothDamp(transform.position, target, ref _velocity, smoothTime);
                if (yawAngle < 4f && pitchAngle < 4f && (target - transform.position).sqrMagnitude < 0.01f)
                    _recentering = false;
            }
            FaceHead(head);
        }

        private void FaceHead(Transform head)
        {
            Vector3 look = transform.position - head.position;
            if (!followPitch) look.y = 0f;
            if (look.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        }
    }
}
