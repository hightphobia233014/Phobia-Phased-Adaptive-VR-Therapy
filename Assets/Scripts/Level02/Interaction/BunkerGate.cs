using System.Collections;
using UnityEngine;
using UnityEngine.XR.Content.Interaction;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// End of Section 2: the heavy bunker door. Pull the lever on the control box; it only opens with all
    /// 5 batteries collected ("Collect all 5 batteries or the gate won't open"). The beacon turns green and
    /// the door swings into Section 3.
    /// </summary>
    public class BunkerGate : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private WorldButton leverButton;
        [Tooltip("Pull lever (grab and pull down). When set, the old press button is not used.")]
        [SerializeField] private XRLever pullLever;
        [SerializeField] private Transform leverHandle;
        [SerializeField] private HingedDoor door;
        [SerializeField] private Light beacon;
        [SerializeField] private Renderer beaconRenderer;

        public SectionId Section => SectionId.TunnelNetwork;

        private bool _open;
        private Quaternion _leverRest;
        private MaterialPropertyBlock _mpb;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (leverHandle != null) _leverRest = leverHandle.localRotation;
            SetBeacon(new Color(1f, 0.1f, 0.05f));
        }

        private void OnEnable()
        {
            if (pullLever != null) pullLever.onLeverActivate.AddListener(OnPulled);
            else if (leverButton != null) leverButton.Pressed += OnLever;
        }

        private void OnDisable()
        {
            if (pullLever != null) pullLever.onLeverActivate.RemoveListener(OnPulled);
            else if (leverButton != null) leverButton.Pressed -= OnLever;
        }

        private void OnPulled()
        {
            if (_open) return;
            HorrorFX fx = HorrorFX.Instance;
            if (fx != null && fx.Bank != null) fx.At(fx.Bank.leverPull, transform.position, 1f, 2f);
            ConfinedInventory inv = ConfinedInventory.Instance;
            bool full = inv != null && inv.Batteries >= inv.BatteriesNeeded;
            if (!full)
            {
                // not enough power: the lever slams back up
                pullLever.value = false;
                if (fx != null && fx.Bank != null) fx.At(fx.Bank.leverClank, transform.position, 1f, 2f);
            }
            else if (fx != null && fx.Bank != null) fx.At(fx.Bank.powerUp, transform.position, 0.8f, 3f);
            FearExposure.Level1.PlayerRig.Instance?.Pulse(full ? 0.6f : 0.4f, 0.2f);
            OnLever();
        }

        private void OnLever()
        {
            if (_open) return;
            ConfinedInventory inv = ConfinedInventory.Instance;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (pullLever == null) StartCoroutine(LeverWiggle(inv != null && inv.Batteries >= inv.BatteriesNeeded));
            if (inv == null || inv.Batteries < inv.BatteriesNeeded)
            {
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.buzzerWrong, transform.position, 0.8f, 2f);
                int have = inv != null ? inv.Batteries : 0;
                ConfinedDirector.Current?.Toast("The lever snaps back. The gate needs all 5 batteries - you have " + have + ".", 4f);
                return;
            }
            _open = true;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.relayClunk, transform.position, 1f, 2f);
            SetBeacon(new Color(0.2f, 1f, 0.3f));
            if (door != null) door.Open();
            ConfinedDirector.Current?.MarkProgress();
            ConfinedDirector.Current?.SetObjective("The bunker door is open. Step inside.");
        }

        private IEnumerator LeverWiggle(bool full)
        {
            if (leverHandle == null) yield break;
            Quaternion down = _leverRest * Quaternion.AngleAxis(full ? 70f : 20f, Vector3.right);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.3f) { leverHandle.localRotation = Quaternion.Slerp(_leverRest, down, t); yield return null; }
            if (full) yield break;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.3f) { leverHandle.localRotation = Quaternion.Slerp(down, _leverRest, t); yield return null; }
            leverHandle.localRotation = _leverRest;
        }

        private void SetBeacon(Color c)
        {
            if (beacon != null) beacon.color = c;
            if (beaconRenderer == null) return;
            beaconRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColor, c);
            _mpb.SetColor(EmissionColor, c * 3f);
            beaconRenderer.SetPropertyBlock(_mpb);
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _open = false;
            if (door != null) door.SetImmediate(false);
            if (leverHandle != null && pullLever == null) leverHandle.localRotation = _leverRest;
            if (pullLever != null) pullLever.value = false;
            SetBeacon(new Color(1f, 0.1f, 0.05f));
        }

#if UNITY_EDITOR
        public void EditorSetPullLever(XRLever l) { pullLever = l; }

        public void EditorConfigure(WorldButton b, Transform lever, HingedDoor d, Light l, Renderer r)
        {
            leverButton = b; leverHandle = lever; door = d; beacon = l; beaconRenderer = r;
        }
#endif
    }
}
