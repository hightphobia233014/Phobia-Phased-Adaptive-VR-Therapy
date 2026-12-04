using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FearExposure.Confined
{
    /// <summary>
    /// An item carried in the hand and inserted somewhere (the MAIN FUSE). It can be locked until a condition
    /// is met (the fuse sits in a charging clamp until the generator runs). If it is dropped somewhere it can't
    /// be reached (falls through, or lies still far from the route) it returns to its bench.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public class CarryItem : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.Bunker;
        [SerializeField] private string itemName = "MAIN FUSE";
        [SerializeField] private bool startsLocked = true;
        [SerializeField] private string lockedMessage = "The fuse is clamped in its charger. The generator must be running first.";
        [SerializeField] private float lostBelowY = -5f;
        [SerializeField] private AudioSource humWhenHeld;

        public SectionId Section => section;
        public bool Locked { get; private set; }
        public bool Inserted { get; private set; }
        public bool Held => _grab != null && _grab.isSelected;
        public string ItemName => itemName;

        private XRGrabInteractable _grab;
        private Rigidbody _rb;
        private Vector3 _home;
        private Quaternion _homeRot;
        private bool _lockedAtStart, _insertedAtStart;
        private float _lockMsgAt;
        private bool _everGrabbed;

        private void Awake()
        {
            _grab = GetComponent<XRGrabInteractable>();
            _rb = GetComponent<Rigidbody>();
            _home = transform.position;
            _homeRot = transform.rotation;
            SetLocked(startsLocked);
        }

        private void OnEnable()
        {
            _grab.selectEntered.AddListener(OnGrab);
            _grab.selectExited.AddListener(OnRelease);
            _grab.hoverEntered.AddListener(OnHover);
        }

        private void OnDisable()
        {
            _grab.selectEntered.RemoveListener(OnGrab);
            _grab.selectExited.RemoveListener(OnRelease);
            _grab.hoverEntered.RemoveListener(OnHover);
        }

        public void SetLocked(bool locked)
        {
            Locked = locked;
            if (_grab != null) _grab.enabled = !locked && !Inserted;
            if (_rb != null) _rb.isKinematic = true;
        }

        private void OnHover(HoverEnterEventArgs a)
        {
            if (!Locked || Time.time < _lockMsgAt) return;
            _lockMsgAt = Time.time + 4f;
            ConfinedDirector.Current?.Toast(lockedMessage, 3.5f);
        }

        private void OnGrab(SelectEnterEventArgs a)
        {
            _rb.isKinematic = false;
            if (humWhenHeld != null && !humWhenHeld.isPlaying) humWhenHeld.Play();
            if (!_everGrabbed)
            {
                _everGrabbed = true;
                ConfinedDirector.Current?.MarkProgress();
            }
        }

        private void OnRelease(SelectExitEventArgs a)
        {
            if (humWhenHeld != null) humWhenHeld.Stop();
        }

        /// <summary>Called by ItemSocket: the item is now part of the machine.</summary>
        public void MarkInserted()
        {
            Inserted = true;
            if (_grab.isSelected && _grab.interactionManager != null && _grab.firstInteractorSelecting != null)
                _grab.interactionManager.SelectExit(_grab.firstInteractorSelecting, _grab);
            _grab.enabled = false;
            _rb.isKinematic = true;
            if (humWhenHeld != null) humWhenHeld.Stop();
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Inserted || Held) return;
            if (transform.position.y < _home.y + lostBelowY) ReturnHome();
        }

        public void ReturnHome()
        {
            _rb.isKinematic = true;
            transform.SetPositionAndRotation(_home, _homeRot);
        }

        public void CaptureSectionStart() { _lockedAtStart = Locked; _insertedAtStart = Inserted; }

        public void RestoreSectionStart()
        {
            Inserted = _insertedAtStart;
            gameObject.SetActive(!Inserted);
            ReturnHome();
            SetLocked(_lockedAtStart);
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, string n, bool locked, AudioSource hum)
        {
            section = s; itemName = n; startsLocked = locked; humWhenHeld = hum;
        }
#endif
    }
}
