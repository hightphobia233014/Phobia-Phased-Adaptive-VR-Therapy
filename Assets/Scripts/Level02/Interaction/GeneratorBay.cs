using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 3 generator: "apply all 5 batteries to make it start" (design doc, fail-state table).
    /// Press the battery bay (WorldButton) with the 5 batteries from Section 2 in your pack: they slot in
    /// one by one, the generator coughs into life and the fuse charger releases the MAIN FUSE.
    /// </summary>
    public class GeneratorBay : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private WorldButton bayButton;
        [SerializeField] private GameObject[] slotVisuals = new GameObject[5];
        [SerializeField] private AudioSource runningLoop;
        [SerializeField] private Light statusLight;
        [SerializeField] private Color offColor = new Color(1f, 0.1f, 0.05f);
        [SerializeField] private Color onColor = new Color(0.3f, 1f, 0.4f);
        [SerializeField] private CarryItem fuseToRelease;

        public UnityEvent onGeneratorStarted;

        public SectionId Section => SectionId.Bunker;
        public bool Running { get; private set; }

        private bool _runningAtStart;
        private bool _busy;

        private void Awake()
        {
            SetSlots(0);
            if (statusLight != null) statusLight.color = offColor;
        }

        private void OnEnable() { if (bayButton != null) bayButton.Pressed += OnPressed; }
        private void OnDisable() { if (bayButton != null) bayButton.Pressed -= OnPressed; }

        private void OnPressed()
        {
            if (Running || _busy) return;
            ConfinedInventory inv = ConfinedInventory.Instance;
            ConfinedDirector d = ConfinedDirector.Current;
            if (inv == null) return;
            int have = inv.Batteries + inv.BatteriesInstalled;
            if (have < inv.BatteriesNeeded)
            {
                d?.Toast("The generator needs " + inv.BatteriesNeeded + " batteries. You have " + have + ".", 4f);
                return;
            }
            StartCoroutine(StartRoutine(inv));
        }

        private IEnumerator StartRoutine(ConfinedInventory inv)
        {
            _busy = true;
            int already = inv.BatteriesInstalled;
            inv.InstallBatteries();
            ConfinedAudio a = ConfinedAudio.Instance;
            for (int i = already; i < slotVisuals.Length; i++)
            {
                SetSlots(i + 1);
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.relayClunk, transform.position, 0.8f, 1.5f);
                PlayerRig.Instance?.Pulse(0.2f, 0.05f);
                yield return new WaitForSeconds(0.35f);
            }
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.generatorStart, transform.position, 1f, 3f);
            yield return new WaitForSeconds(1.2f);
            Running = true;
            if (runningLoop != null) runningLoop.Play();
            if (statusLight != null) statusLight.color = onColor;
            if (fuseToRelease != null) fuseToRelease.SetLocked(false);
            ConfinedDirector.Current?.MarkProgress();
            ConfinedDirector.Current?.SetObjective("The generator is running. Take the glowing MAIN FUSE from the workbench and find the CONTROL room.");
            if (onGeneratorStarted != null) onGeneratorStarted.Invoke();
            _busy = false;
        }

        private void SetSlots(int n)
        {
            for (int i = 0; i < slotVisuals.Length; i++)
                if (slotVisuals[i] != null) slotVisuals[i].SetActive(i < n);
        }

        public void CaptureSectionStart() { _runningAtStart = Running; }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _busy = false;
            Running = _runningAtStart;
            SetSlots(Running ? slotVisuals.Length : 0);
            if (runningLoop != null) { if (Running) runningLoop.Play(); else runningLoop.Stop(); }
            if (statusLight != null) statusLight.color = Running ? onColor : offColor;
        }

#if UNITY_EDITOR
        public void EditorConfigure(WorldButton b, GameObject[] slots, AudioSource loop, Light status, CarryItem fuse)
        {
            bayButton = b; slotVisuals = slots; runningLoop = loop; statusLight = status; fuseToRelease = fuse;
        }
#endif
    }
}
