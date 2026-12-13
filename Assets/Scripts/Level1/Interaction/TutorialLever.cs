using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FearExposure.Level1
{
    /// <summary>
    /// A practice lever for the controls tutorial. Hold GRIP on the handle (touch it, or point at it) and move your
    /// hand down / toward you to pull it. Pulling the TRIGGER while pointing at it also pulls it, so nobody gets stuck.
    /// The lever's +Z axis must face the player: the arm tips toward +Z when pulled.
    /// </summary>
    public class TutorialLever : MonoBehaviour
    {
        [Header("Parts")]
        [SerializeField] private XRSimpleInteractable handle;
        [Tooltip("Rotates around its local X axis. The arm and handle are its children.")]
        [SerializeField] private Transform pivot;
        [Tooltip("Small lamp on the base: red until the lever is pulled, then green.")]
        [SerializeField] private Renderer lamp;

        [Header("Motion")]
        [SerializeField] private float upAngle = -25f;
        [SerializeField] private float downAngle = 65f;
        [Tooltip("How far (m) the hand has to travel down / toward you for a full pull.")]
        [SerializeField] private float pullDistance = 0.25f;
        [SerializeField, Range(0.5f, 1f)] private float pulledAt = 0.85f;
        [SerializeField] private float springBackSpeed = 2f;
        [SerializeField] private float triggerPullSpeed = 1.6f;

        [Header("Feedback")]
        [SerializeField] private Color lampOff = new Color(0.85f, 0.2f, 0.15f, 1f);
        [SerializeField] private Color lampOn = new Color(0.25f, 1f, 0.4f, 1f);
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip pulledClip;

        public event Action Pulled;
        public bool IsPulled { get; private set; }

        private IXRSelectInteractor _holder;
        private Vector3 _startHand;
        private float _startT;
        private float _t;
        private bool _autoPull;
        private Material _lampMat;

        private void Awake()
        {
            if (lamp != null)
            {
                _lampMat = MaterialUtil.Clone(lamp.sharedMaterial);
                if (_lampMat != null) lamp.sharedMaterial = _lampMat;
            }
            Apply();
        }

        private void OnEnable()
        {
            if (handle == null) return;
            handle.selectEntered.AddListener(OnSelect);
            handle.selectExited.AddListener(OnDeselect);
            handle.activated.AddListener(OnActivate);
        }

        private void OnDisable()
        {
            if (handle == null) return;
            handle.selectEntered.RemoveListener(OnSelect);
            handle.selectExited.RemoveListener(OnDeselect);
            handle.activated.RemoveListener(OnActivate);
            _holder = null;
        }

        private void OnDestroy()
        {
            if (_lampMat != null) Destroy(_lampMat);
        }

        /// <summary>Puts the lever back up (not pulled).</summary>
        public void ResetLever()
        {
            IsPulled = false;
            _autoPull = false;
            _holder = null;
            _t = 0f;
            Apply();
        }

        private void OnSelect(SelectEnterEventArgs args)
        {
            if (IsPulled) return;
            _holder = args.interactorObject;
            _startHand = HandPosition();
            _startT = _t;
            PlayerRig.Instance?.Pulse(0.2f, 0.06f);
        }

        private void OnDeselect(SelectExitEventArgs args)
        {
            if (args.interactorObject == _holder) _holder = null;
        }

        private void OnActivate(ActivateEventArgs args)
        {
            if (!IsPulled) _autoPull = true;
        }

        private Vector3 HandPosition()
        {
            if (_holder == null) return Vector3.zero;
            Transform attach = _holder.GetAttachTransform(handle);
            return attach != null ? attach.position : _holder.transform.position;
        }

        private void Update()
        {
            if (!IsPulled)
            {
                if (_holder != null)
                {
                    Vector3 delta = HandPosition() - _startHand;
                    Vector3 towardPlayer = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    float travel = -delta.y + Mathf.Max(0f, Vector3.Dot(delta, towardPlayer));
                    _t = Mathf.Clamp01(_startT + travel / Mathf.Max(0.05f, pullDistance));
                }
                else if (_autoPull)
                {
                    _t = Mathf.MoveTowards(_t, 1f, Time.deltaTime * triggerPullSpeed);
                }
                else
                {
                    _t = Mathf.MoveTowards(_t, 0f, Time.deltaTime * springBackSpeed);
                }

                if (_t >= pulledAt) CompletePull();
            }
            Apply();
        }

        private void CompletePull()
        {
            IsPulled = true;
            _autoPull = false;
            _t = 1f;
            if (audioSource != null && pulledClip != null) audioSource.PlayOneShot(pulledClip);
            PlayerRig.Instance?.Pulse(0.5f, 0.15f);
            Pulled?.Invoke();
        }

        private void Apply()
        {
            if (pivot != null) pivot.localRotation = Quaternion.Euler(Mathf.Lerp(upAngle, downAngle, _t), 0f, 0f);
            if (_lampMat != null) MaterialUtil.SetColor(_lampMat, IsPulled ? lampOn : lampOff);
        }

        public void Validate(ValidationReport report)
        {
            report.Require(handle, "Lever Handle", this);
            report.Require(pivot, "Lever Pivot", this);
        }
    }
}
