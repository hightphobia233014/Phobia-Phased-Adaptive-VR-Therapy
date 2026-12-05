using UnityEngine;
using UnityEngine.InputSystem;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 "Damaged Tunnel": the air is bad, health drains steadily. Press A (or Q) to take one of the
    /// health portions carried from the Section 3 med cupboard. At zero health the section fails and restarts.
    /// </summary>
    public class OxygenVitals : MonoBehaviour, ISectionResettable
    {
        public static OxygenVitals Instance { get; private set; }

        [SerializeField] private SectionId activeIn = SectionId.DamagedTunnel;
        [SerializeField] private float maxHealth = 100f;
        [Tooltip("Health lost per second (Full). Calm mode uses 60 % of this.")]
        [SerializeField] private float drainPerSecond = 0.6f;
        [SerializeField] private float potionHeal = 40f;
        [SerializeField] private InputAction usePotion = new InputAction("UsePotion", InputActionType.Button);

        public bool Active { get; private set; }
        public float Health { get; private set; }
        public float Health01 => maxHealth > 0f ? Health / maxHealth : 0f;
        public SectionId Section => activeIn;

        private bool _warned;

        private void Awake()
        {
            Instance = this;
            Health = maxHealth;
            if (usePotion.bindings.Count == 0)
            {
                usePotion.AddBinding("<XRController>{RightHand}/primaryButton");
                usePotion.AddBinding("<Keyboard>/q");
            }
        }

        private void OnEnable()
        {
            usePotion.Enable();
            if (ConfinedDirector.Current != null) ConfinedDirector.Current.SectionStarted += OnSection;
        }

        private void Start()
        {
            if (ConfinedDirector.Current != null)
            {
                ConfinedDirector.Current.SectionStarted -= OnSection;
                ConfinedDirector.Current.SectionStarted += OnSection;
            }
        }

        private void OnDisable()
        {
            usePotion.Disable();
            if (ConfinedDirector.Current != null) ConfinedDirector.Current.SectionStarted -= OnSection;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void OnSection(SectionId id)
        {
            Active = id == activeIn;
            if (Active)
            {
                Health = maxHealth;
                _warned = false;
                ConfinedDirector.Current?.Toast(FearExposure.UI.InputHints.Pick("The air is thin here. Your health is draining.\nPress A on your right controller to take a health portion.", "The air is thin here. Your health is draining.\nPress Q to take a health portion."), 6f);
            }
            else if (ConfinedAudio.Instance != null) ConfinedAudio.Instance.Stress = 0f;
        }

        private void Update()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            if (!Active || d == null || d.Paused || d.Busy || d.InSafeRoom) return;

            float rate = drainPerSecond * (d.Mode == IntensityMode.Calm ? 0.6f : 1f);
            Health = Mathf.Max(0f, Health - rate * Time.deltaTime);
            if (ConfinedAudio.Instance != null) ConfinedAudio.Instance.Stress = Mathf.Clamp01(1f - Health01) * 0.9f;

            if (usePotion.WasPressedThisFrame()) TryUsePotion();

            if (!_warned && Health01 < 0.3f)
            {
                _warned = true;
                ConfinedInventory inv = ConfinedInventory.Instance;
                d.Toast(inv != null && inv.Medicines > 0 ? FearExposure.UI.InputHints.Pick("Health low - press A to take a health portion.", "Health low - press Q to take a health portion.") : "Health low and no health portions left. Hurry to the exit!", 5f);
                PlayerRig.Instance?.Pulse(0.4f, 0.2f);
            }
            if (Health <= 0f)
            {
                Active = false;
                d.FailSection("You ran out of air. Health portions from the med bay keep you going.");
            }
        }

        public void TryUsePotion()
        {
            ConfinedInventory inv = ConfinedInventory.Instance;
            if (inv == null) return;
            if (Health >= maxHealth - 1f) { ConfinedDirector.Current?.Toast("Your health is full. Save the portion for later.", 2.5f); return; }
            if (!inv.UseMedicine())
            {
                ConfinedDirector.Current?.Toast("No health portions left.", 2.5f);
                return;
            }
            Health = Mathf.Min(maxHealth, Health + potionHeal);
            _warned = false;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.Play2D(a.Bank.drinkPotion, 0.8f);
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            Health = maxHealth;
            Active = ConfinedDirector.Current != null && ConfinedDirector.Current.CurrentSection == activeIn;
            _warned = false;
        }
    }
}
