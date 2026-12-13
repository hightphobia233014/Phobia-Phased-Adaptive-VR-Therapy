using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace FearExposure.Level1
{
    /// <summary>
    /// Something the player must LOOK at for a moment ("identify the building", "find the red object").
    /// Counts time while the head points within Cone Angle of the target (or vertical beam segment), then fires Completed.
    /// A step arms the target when it wants it to count. Optional Gate Zone: only counts
    /// while the player stands inside that zone.
    /// </summary>
    public class LookTarget : MonoBehaviour
    {
        private static readonly List<LookTarget> s_ActiveTargets = new List<LookTarget>(16);
        public static IReadOnlyList<LookTarget> ActiveTargets => s_ActiveTargets;

        [Tooltip("Point to look at. Empty = this object.")]
        [SerializeField] private Transform aimPoint;
        [SerializeField] private float dwellSeconds = 1.5f;
        [Tooltip("How far (degrees) the head direction may be from the target. Bigger = easier.")]
        [SerializeField] private float coneAngle = 10f;
        [SerializeField] private float maxDistance = 1000f;
        [Tooltip("Vertical span (m) above Aim Point for tall beam targets so looking anywhere along the beam registers.")]
        [SerializeField] private float verticalSpan = 0f;
        [Tooltip("Optional: the target only counts while the player stands in this zone.")]
        [SerializeField] private ZoneVolume gateZone;
        [Tooltip("Off = progress drains slowly when looking away (forgiving). On = progress resets.")]
        [SerializeField] private bool resetWhenLookingAway;
        [Tooltip("On = looking only gets the target READY; it is identified only when Confirm() is called (e.g. trigger press) while still looking at it.")]
        [SerializeField] private bool requireConfirm;

        public UnityEvent onCompleted;

        public event Action<LookTarget> Completed;
        public event Action<float> ProgressChanged;
        public event Action<bool> GazeStateChanged;

        public bool IsArmed { get; private set; }
        public bool IsCompleted { get; private set; }
        public float Progress { get; private set; }
        public float DwellSeconds => dwellSeconds;
        public float ConeAngle => coneAngle;
        public float MaxDistance => maxDistance;
        public float VerticalSpan => verticalSpan;
        public ZoneVolume GateZone => gateZone;
        public float CurrentSeconds => _seconds;
        public float CurrentAngle { get; private set; }
        public Vector3 ClosestAimPoint { get; private set; }
        public bool IsCurrentlyGazed { get; private set; }
        public bool IsInGateZone => gateZone == null || gateZone.PlayerInside;
        public bool RequireConfirm => requireConfirm;
        /// <summary>True while a confirm-mode target has been looked at long enough and is still in view.</summary>
        public bool IsReadyToConfirm => requireConfirm && IsArmed && !IsCompleted && IsCurrentlyGazed && Progress >= 1f;

        private float _seconds;

        public void SetVerticalSpan(float span)
        {
            verticalSpan = Mathf.Max(0f, span);
        }

        public void SetRequireConfirm(bool on)
        {
            requireConfirm = on;
        }

        /// <summary>
        /// Identifies a confirm-mode target. Only succeeds while the player is looking at it and the
        /// look has been held long enough. Returns false otherwise (nothing changes).
        /// </summary>
        public bool Confirm()
        {
            if (!IsReadyToConfirm) return false;
            CompleteNow();
            return true;
        }

        public void SetGateZone(ZoneVolume zone)
        {
            gateZone = zone;
        }

        /// <summary>Relaxes gaze acceptance thresholds at runtime without overwriting looser values.</summary>
        public void ConfigureGaze(float minConeAngle, float targetDwellSeconds = -1f, float minVerticalSpan = -1f)
        {
            coneAngle = Mathf.Max(coneAngle, minConeAngle);
            if (targetDwellSeconds > 0f)
            {
                dwellSeconds = Mathf.Min(dwellSeconds, targetDwellSeconds);
            }
            if (minVerticalSpan >= 0f)
            {
                verticalSpan = Mathf.Max(verticalSpan, minVerticalSpan);
            }
        }

        private void RegisterActive(bool active)
        {
            if (active)
            {
                if (!s_ActiveTargets.Contains(this)) s_ActiveTargets.Add(this);
            }
            else
            {
                s_ActiveTargets.Remove(this);
            }
        }

        public void Arm()
        {
            if (!IsCompleted)
            {
                IsArmed = true;
                RegisterActive(true);
            }
        }

        public void Disarm()
        {
            IsArmed = false;
            RegisterActive(false);
            SetGazed(false);
        }

        public void ResetTarget()
        {
            IsArmed = false;
            IsCompleted = false;
            Progress = 0f;
            _seconds = 0f;
            RegisterActive(false);
            SetGazed(false);
        }

        private void OnDisable()
        {
            IsArmed = false;
            RegisterActive(false);
            SetGazed(false);
        }

        private void SetGazed(bool gazed)
        {
            if (IsCurrentlyGazed != gazed)
            {
                IsCurrentlyGazed = gazed;
                GazeStateChanged?.Invoke(gazed);
            }
        }

        private void Update()
        {
            if (!IsArmed || IsCompleted)
            {
                SetGazed(false);
                return;
            }
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null)
            {
                SetGazed(false);
                return;
            }

            Transform head = rig.Head;
            Transform aim = aimPoint != null ? aimPoint : transform;
            Vector3 basePos = aim.position;
            ClosestAimPoint = ComputeClosestPoint(head.position, head.forward, basePos);
            Vector3 to = ClosestAimPoint - head.position;
            CurrentAngle = Vector3.Angle(head.forward, to);

            bool gazed = IsLookedAt(rig);
            SetGazed(gazed);

            if (gazed) _seconds += Time.deltaTime;
            else if (resetWhenLookingAway) _seconds = 0f;
            else _seconds = Mathf.Max(0f, _seconds - Time.deltaTime * 0.5f);

            float p = Mathf.Clamp01(_seconds / Mathf.Max(0.05f, dwellSeconds));
            if (!Mathf.Approximately(p, Progress))
            {
                Progress = p;
                ProgressChanged?.Invoke(p);
            }

            if (p >= 1f)
            {
                // Confirm mode: never completes on its own. Hold at "ready" until Confirm() is called.
                if (requireConfirm)
                {
                    _seconds = Mathf.Min(_seconds, dwellSeconds);
                    return;
                }
                CompleteNow();
            }
        }

        private void CompleteNow()
        {
            IsCompleted = true;
            IsArmed = false;
            RegisterActive(false);
            SetGazed(false);
            Completed?.Invoke(this);
            onCompleted?.Invoke();
        }

        private Vector3 ComputeClosestPoint(Vector3 eyePos, Vector3 gazeDir, Vector3 basePos)
        {
            if (verticalSpan <= 0.05f) return basePos;

            float horizLenSq = gazeDir.x * gazeDir.x + gazeDir.z * gazeDir.z;
            if (horizLenSq < 1e-4f)
            {
                float uVert = gazeDir.y >= 0f ? verticalSpan : 0f;
                return basePos + Vector3.up * uVert;
            }

            float dotHoriz = gazeDir.x * (basePos.x - eyePos.x) + gazeDir.z * (basePos.z - eyePos.z);
            float tRay = Mathf.Max(0.1f, dotHoriz / horizLenSq);
            float idealY = eyePos.y + gazeDir.y * tRay;
            float u = Mathf.Clamp(idealY - basePos.y, 0f, verticalSpan);
            return basePos + Vector3.up * u;
        }

        public bool IsLookedAt(PlayerRig rig)
        {
            if (gateZone != null && !gateZone.PlayerInside) return false;
            Transform head = rig.Head;
            Transform aim = aimPoint != null ? aimPoint : transform;
            ClosestAimPoint = ComputeClosestPoint(head.position, head.forward, aim.position);
            Vector3 to = ClosestAimPoint - head.position;
            float dist = to.magnitude;
            if (dist < 0.01f || dist > maxDistance) return false;
            return Vector3.Angle(head.forward, to) <= coneAngle;
        }

        private void OnDrawGizmos()
        {
            Transform aim = aimPoint != null ? aimPoint : transform;
            Gizmos.color = IsCompleted ? Color.green : new Color(1f, 0.85f, 0.1f, 1f);
            Gizmos.DrawWireSphere(aim.position, 0.6f);
            if (verticalSpan > 0.1f)
            {
                Vector3 top = aim.position + Vector3.up * verticalSpan;
                Gizmos.DrawLine(aim.position, top);
                Gizmos.DrawWireSphere(top, 0.6f);
            }
        }
    }
}
