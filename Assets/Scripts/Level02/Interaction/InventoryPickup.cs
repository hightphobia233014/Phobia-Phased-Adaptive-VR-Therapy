using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FearExposure.Confined
{
    /// <summary>
    /// A battery (Section 2) or health portion (Section 3 med cupboard). Grab it (grip, near or by ray) and it goes
    /// into the worker's pack: the object disappears and the wrist HUD counts it. Restores on section restart.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class InventoryPickup : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private PickupKind kind = PickupKind.Battery;
        [SerializeField] private SectionId section = SectionId.TunnelNetwork;
        [SerializeField] private string pickupMessage = "Battery collected";
        [Tooltip("Optional glow light that marks the item in the dark.")]
        [SerializeField] private Light markerLight;

        public SectionId Section => section;
        public PickupKind Kind => kind;

        private XRGrabInteractable _grab;
        private bool _taken;
        private bool _takenAtStart;
        private Vector3 _home;
        private Quaternion _homeRot;

        private void Awake()
        {
            _grab = GetComponent<XRGrabInteractable>();
            _home = transform.position;
            _homeRot = transform.rotation;
        }

        private void OnEnable() { _grab.selectEntered.AddListener(OnGrab); }
        private void OnDisable() { _grab.selectEntered.RemoveListener(OnGrab); }

        private void OnGrab(SelectEnterEventArgs args)
        {
            if (_taken) return;
            _taken = true;
            ConfinedInventory.Instance?.Add(kind);
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.pickup, transform.position, 0.8f, 1f);
            ConfinedDirector d = ConfinedDirector.Current;
            if (d != null)
            {
                d.MarkProgress();
                ConfinedInventory inv = ConfinedInventory.Instance;
                string count = "";
                if (inv != null && kind == PickupKind.Battery) count = "  (" + (inv.Batteries + inv.BatteriesInstalled) + "/" + inv.BatteriesNeeded + ")";
                if (inv != null && kind == PickupKind.Medicine) count = "  (" + inv.Medicines + ")";
                d.Toast(pickupMessage + count, 2.5f);
            }
            FearExposure.Level1.PlayerRig.Instance?.Pulse(0.25f, 0.08f);
            // Let XRI finish the select before hiding the object.
            Invoke(nameof(Hide), 0.05f);
        }

        private void Hide()
        {
            if (_grab.isSelected && _grab.interactionManager != null && _grab.firstInteractorSelecting != null)
                _grab.interactionManager.SelectExit(_grab.firstInteractorSelecting, _grab);
            gameObject.SetActive(false);
            if (markerLight != null) markerLight.enabled = false;
        }

        public void CaptureSectionStart() { _takenAtStart = _taken; }

        public void RestoreSectionStart()
        {
            if (_takenAtStart) return;
            _taken = false;
            transform.SetPositionAndRotation(_home, _homeRot);
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            gameObject.SetActive(true);
            if (markerLight != null) markerLight.enabled = true;
        }

#if UNITY_EDITOR
        public void EditorConfigure(PickupKind k, SectionId s, string msg, Light marker)
        {
            kind = k; section = s; pickupMessage = msg; markerLight = marker;
        }
#endif
    }
}
