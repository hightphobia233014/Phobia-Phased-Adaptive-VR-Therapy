using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.Confined
{
    /// <summary>
    /// Small world-space canvas on the left wrist (child of the Left Controller): section, timer,
    /// batteries, health portions, oxygen bar and the current objective. Glance at your wrist, like a watch,
    /// instead of a head-locked HUD (Meta Quest UI guidance).
    /// </summary>
    public class ConfinedWristHud : MonoBehaviour
    {
        [SerializeField] private TMP_Text headerText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text objectiveText;
        [SerializeField] private Image oxygenFill;
        [SerializeField] private GameObject oxygenRoot;
        [SerializeField] private Color normalColor = new Color(0.95f, 0.82f, 0.35f);
        [SerializeField] private Color warnColor = new Color(1f, 0.3f, 0.2f);

        private readonly StringBuilder _sb = new StringBuilder(128);
        private float _next;

        public void SetObjective(string text)
        {
            if (objectiveText != null) objectiveText.text = text;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            ConfinedDirector d = ConfinedDirector.Current;
            if (d == null) return;

            ConfinedSection s = d.GetSection(d.CurrentSection);
            if (headerText != null)
                headerText.text = s != null ? ((int)s.Id + 1) + " / 5   " + s.Title : "";

            _sb.Length = 0;
            if (d.SectionTimed)
            {
                _sb.Append("Time ").Append(ConfinedUtil.FormatTime(d.SectionTimeLeft)).Append("   ");
            }
            ConfinedInventory inv = ConfinedInventory.Instance;
            if (inv != null)
            {
                if (d.CurrentSection == SectionId.TunnelNetwork || (d.CurrentSection == SectionId.Bunker && inv.BatteriesInstalled < inv.BatteriesNeeded))
                    _sb.Append("Batteries ").Append(inv.Batteries + inv.BatteriesInstalled).Append('/').Append(inv.BatteriesNeeded).Append("   ");
                if (d.CurrentSection >= SectionId.Bunker && d.CurrentSection <= SectionId.DamagedTunnel)
                    _sb.Append("Health portions ").Append(inv.Medicines);
            }
            if (s != null && !string.IsNullOrEmpty(s.RouteCue)) _sb.Append("\nFollow: ").Append(s.RouteCue);
            if (statusText != null)
            {
                statusText.text = _sb.ToString();
                statusText.color = d.SectionTimed && d.SectionTimeLeft < 60f ? FearExposure.UI.VRTheme.MapTextColor(warnColor) : FearExposure.UI.VRTheme.TextHigh;
            }

            OxygenVitals v = OxygenVitals.Instance;
            bool showO2 = v != null && v.Active;
            if (oxygenRoot != null && oxygenRoot.activeSelf != showO2) oxygenRoot.SetActive(showO2);
            if (showO2 && oxygenFill != null)
            {
                oxygenFill.fillAmount = v.Health01;
                oxygenFill.color = v.Health01 < 0.3f ? FearExposure.UI.VRTheme.Danger : FearExposure.UI.VRTheme.Accent;
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(TMP_Text h, TMP_Text s, TMP_Text o, Image fill, GameObject o2Root)
        {
            headerText = h; statusText = s; objectiveText = o; oxygenFill = fill; oxygenRoot = o2Root;
        }
#endif
    }
}
