using UnityEngine;
using UnityEngine.Events;

namespace FearExposure.Confined
{
    /// <summary>
    /// "Bring the item to the socket and release" (design doc, Insert). A trigger box: when the expected
    /// CarryItem's collider is inside (held or dropped), it is taken, the pre-placed "inserted" visual is shown
    /// and onInserted fires (PWR lamp, buttons glow). Restores on section restart.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ItemSocket : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.Bunker;
        [SerializeField] private CarryItem expected;
        [SerializeField] private GameObject insertedVisual;
        [SerializeField] private string insertedMessage = "Fuse inserted. Power restored to the console.";

        public UnityEvent onInserted;

        public SectionId Section => section;
        public bool Filled { get; private set; }

        private bool _filledAtStart;

        private void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
            if (insertedVisual != null) insertedVisual.SetActive(false);
        }

        private void OnTriggerEnter(Collider other) { TryTake(other); }
        private void OnTriggerStay(Collider other) { TryTake(other); }

        private void TryTake(Collider other)
        {
            if (Filled || expected == null || expected.Inserted || expected.Locked) return;
            if (other.attachedRigidbody == null || other.attachedRigidbody.gameObject != expected.gameObject) return;
            Fill(true);
        }

        private void Fill(bool fromPlayer)
        {
            Filled = true;
            expected.MarkInserted();
            if (insertedVisual != null) insertedVisual.SetActive(true);
            ConfinedAudio a = ConfinedAudio.Instance;
            if (fromPlayer && a != null && a.Bank != null) a.PlayAt(a.Bank.relayClunk, transform.position, 1f, 1f);
            FearExposure.Level1.PlayerRig.Instance?.Pulse(0.5f, 0.12f);
            ConfinedDirector.Current?.MarkProgress();
            if (!string.IsNullOrEmpty(insertedMessage)) ConfinedDirector.Current?.Toast(insertedMessage, 4f);
            if (onInserted != null) onInserted.Invoke();
        }

        public void CaptureSectionStart() { _filledAtStart = Filled; }

        public void RestoreSectionStart()
        {
            Filled = _filledAtStart;
            if (insertedVisual != null) insertedVisual.SetActive(Filled);
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, CarryItem item, GameObject visual, string msg)
        {
            section = s; expected = item; insertedVisual = visual; insertedMessage = msg;
        }
#endif
    }
}
