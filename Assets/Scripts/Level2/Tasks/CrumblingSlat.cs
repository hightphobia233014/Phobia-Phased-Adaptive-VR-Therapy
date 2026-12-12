using System.Collections;
using UnityEngine;

namespace FearExposure.Level2
{
    /// <summary>
    /// Individual wooden slat on Task 2's crumbling bridge (T2_Slat_001 .. T2_Slat_199).
    /// Non-static, BoxCollider + top trigger, kinematic Rigidbody until stepped on.
    /// Waits delay - shakeDuration, shakes for ~1s with cracking sound, switches on gravity,
    /// plays street impact audio, and deactivates cleanly (pooled & resettable on respawn).
    /// </summary>
    [DisallowMultipleComponent]
    public class CrumblingSlat : MonoBehaviour
    {
        private BoxCollider _solidCollider;
        private BoxCollider _topTrigger;
        private Rigidbody _rb;

        private Vector3 _initialLocalPos;
        private Quaternion _initialLocalRot;
        private bool _capturedOrigin;

        private float _delaySeconds = 4.0f;
        private float _shakeDuration = 1.0f;
        private float _shakeAmp = 0.028f;
        private float _destroyDelay = 4.5f;

        private bool _armingEnabled;
        private bool _isPreGap;
        private bool _triggered;
        private bool _fallen;
        private Coroutine _fallCoroutine;

        public int SlatIndex { get; private set; }
        public Vector3 RestWorldCenter { get; private set; }
        public bool IsTriggered => _triggered;
        public bool IsPreGap => _isPreGap;

        public void InitializeSlat(int index)
        {
            SlatIndex = index;
            EnsureComponents();
            CaptureOriginIfNeeded();
        }

        private void Awake()
        {
            EnsureComponents();
            CaptureOriginIfNeeded();
        }

        private void CaptureOriginIfNeeded()
        {
            if (_capturedOrigin) return;
            _capturedOrigin = true;
            _initialLocalPos = transform.localPosition;
            _initialLocalRot = transform.localRotation;

            Renderer r = GetComponent<Renderer>();
            RestWorldCenter = r != null ? r.bounds.center : transform.position;
        }

        private void EnsureComponents()
        {
            // Bridge slats MUST never be Static (Spec 1 p.4 / p.7)
            gameObject.isStatic = false;

            if (_solidCollider == null)
            {
                BoxCollider[] boxes = GetComponents<BoxCollider>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (!boxes[i].isTrigger) _solidCollider = boxes[i];
                    else _topTrigger = boxes[i];
                }
                if (_solidCollider == null)
                {
                    _solidCollider = gameObject.AddComponent<BoxCollider>();
                }
            }
            _solidCollider.isTrigger = false;
            if (_topTrigger == null) _topTrigger = gameObject.AddComponent<BoxCollider>();
            FitCollidersToPlank();

            _topTrigger.isTrigger = true;

            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        /// <summary>
        /// Sizes both colliders from the plank's own mesh, every time (they used to be derived from the import
        /// scale, which made the solid box ~1 m tall - a wall at the bridge entry - and the trigger ~40 m wide,
        /// so stepping near the bridge set off every slat at once).
        ///   Solid: the plank's footprint, top flush with the plank, 0.14 m thick downward (no tunnelling).
        ///   Trigger: the same footprint, from the plank's top up to 0.3 m above it.
        /// </summary>
        private void FitCollidersToPlank()
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            Bounds lb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);

            Vector3 localUp = transform.InverseTransformDirection(Vector3.up);
            int up = DominantAxis(localUp);
            float sign = localUp[up] >= 0f ? 1f : -1f;
            float worldPerLocal = Mathf.Max(0.0001f, transform.TransformVector(GetAxisUnit(up)).magnitude);
            float top = sign > 0f ? lb.max[up] : lb.min[up];

            Vector3 size = lb.size;
            Vector3 centre = lb.center;
            size[up] = Mathf.Max(lb.size[up], 0.14f / worldPerLocal);
            centre[up] = top - sign * size[up] * 0.5f;
            _solidCollider.size = size;
            _solidCollider.center = centre;

            Vector3 tSize = lb.size;
            Vector3 tCentre = lb.center;
            tSize[up] = 0.3f / worldPerLocal;
            tCentre[up] = top + sign * tSize[up] * 0.5f;
            _topTrigger.size = tSize;
            _topTrigger.center = tCentre;
        }

#if UNITY_EDITOR
        /// <summary>Editor only: fixes the colliders saved in the scene (same sizes Play mode uses).</summary>
        public void EditorFitColliders() => EnsureComponents();
#endif

        private static int DominantAxis(Vector3 v)
        {
            float ax = Mathf.Abs(v.x), ay = Mathf.Abs(v.y), az = Mathf.Abs(v.z);
            if (ay >= ax && ay >= az) return 1;
            if (az >= ax && az >= ay) return 2;
            return 0;
        }

        private static Vector3 GetAxisUnit(int axis)
        {
            if (axis == 0) return Vector3.right;
            if (axis == 1) return Vector3.up;
            return Vector3.forward;
        }

        public void ConfigureDifficulty(float delaySeconds, float shakeSeconds, float shakeAmp, float destroyAfterSeconds, bool isMissingGap)
        {
            _delaySeconds = Mathf.Max(0.4f, delaySeconds);
            _shakeDuration = Mathf.Clamp(shakeSeconds, 0.2f, _delaySeconds);
            _shakeAmp = shakeAmp;
            _destroyDelay = destroyAfterSeconds;
            ResetSlat(isMissingGap);
        }

        public void SetArmingEnabled(bool enabledArming)
        {
            _armingEnabled = enabledArming;
        }

        public void ResetSlat(bool missingGap)
        {
            if (_fallCoroutine != null)
            {
                StopCoroutine(_fallCoroutine);
                _fallCoroutine = null;
            }
            CaptureOriginIfNeeded();

            _isPreGap = missingGap;
            _triggered = false;
            _fallen = false;

            if (_rb != null)
            {
                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                _rb.isKinematic = true;
                _rb.useGravity = false;
                _rb.interpolation = RigidbodyInterpolation.None;
            }

            transform.localPosition = _initialLocalPos;
            transform.localRotation = _initialLocalRot;

            if (_solidCollider != null) _solidCollider.enabled = !missingGap;
            if (_topTrigger != null) _topTrigger.enabled = !missingGap;

            gameObject.SetActive(!missingGap);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_armingEnabled || _triggered || _isPreGap) return;
            if (other.GetComponentInParent<FearExposure.Level1.PlayerRig>() != null)
                NotifySteppedOn();
        }

        public void NotifySteppedOn()
        {
            if (!_armingEnabled || _triggered || _isPreGap || !gameObject.activeInHierarchy) return;
            _triggered = true;
            _fallCoroutine = StartCoroutine(FallRoutine());
        }

        private IEnumerator FallRoutine()
        {
            float waitBeforeShake = Mathf.Max(0f, _delaySeconds - _shakeDuration);
            if (waitBeforeShake > 0f)
                yield return new WaitForSeconds(waitBeforeShake);

            TherapyAudioController.Instance?.PlaySlatCrack(RestWorldCenter);

            float shakeElapsed = 0f;
            while (shakeElapsed < _shakeDuration)
            {
                shakeElapsed += Time.deltaTime;
                Vector3 jitter = new Vector3(
                    Mathf.Sin(shakeElapsed * 55f) * _shakeAmp * 0.45f,
                    Mathf.Cos(shakeElapsed * 68f) * _shakeAmp,
                    Mathf.Sin(shakeElapsed * 47f) * _shakeAmp * 0.35f);
                transform.localPosition = _initialLocalPos + jitter;
                transform.localRotation = _initialLocalRot * Quaternion.Euler(
                    Mathf.Sin(shakeElapsed * 50f) * 3.5f,
                    0f,
                    Mathf.Cos(shakeElapsed * 42f) * 3.0f);
                yield return null;
            }

            // Drop away physically toward street far below.
            // Both colliders go off BEFORE the body turns dynamic: a falling slat that still had its solid box
            // spun into its neighbours / the hand ropes / support cables, got wedged on its edge and was left
            // standing upright in the gap ("plank got fallen and then stand"). With no collider it can only
            // fall clear; it comes back only through ResetSlat (task start / restart).
            _fallen = true;
            transform.localPosition = _initialLocalPos;
            transform.localRotation = _initialLocalRot;
            if (_topTrigger != null) _topTrigger.enabled = false;
            if (_solidCollider != null) _solidCollider.enabled = false;
            if (_rb != null)
            {
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.linearVelocity = Vector3.down * 0.6f;
                _rb.AddTorque(new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-0.8f, 0.8f), Random.Range(-1.4f, 1.4f)), ForceMode.Impulse);
            }

            // Distant street impact cue after ~2.8s of falling 400m
            yield return new WaitForSeconds(Mathf.Min(2.8f, _destroyDelay));
            TherapyAudioController.Instance?.PlayDistantSlatHit(RestWorldCenter + Vector3.down * 35f);

            float rem = _destroyDelay - Mathf.Min(2.8f, _destroyDelay);
            if (rem > 0f) yield return new WaitForSeconds(rem);

            if (_fallen)
            {
                if (_solidCollider != null) _solidCollider.enabled = false;
                gameObject.SetActive(false);
            }
        }
    }
}
