using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FearExposure.Level1;
using FearExposure.UI;

namespace FearExposure.Level2
{
    /// <summary>
    /// Shared World-Space UI builder adhering strictly to Quest VR ergonomics:
    /// Scale = 0.001, TMP fonts >= 32pt, buttons >= 250x100, TrackedDeviceGraphicRaycaster,
    /// raycastTarget OFF on non-interactive text/panels, zero CanvasScaler.
    /// </summary>
    public static class Level2WorldUIFactory
    {
        // Kept for existing callers; all values now come from the shared VRTheme palette.
        public static readonly Color PanelBg = VRTheme.Backdrop;
        public static readonly Color AccentCyan = VRTheme.Accent;
        public static readonly Color AccentEmerald = VRTheme.Accent;
        public static readonly Color AccentAmber = VRTheme.Warning;
        public static readonly Color AccentRed = VRTheme.Danger;
        public static readonly Color ButtonSlate = VRTheme.Surface;

        public static Canvas CreateWorldCanvas(string name, Transform parent, Vector2 sizePx, bool interactive = true)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * 0.001f;

            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = sizePx;

            if (interactive)
            {
                go.AddComponent<TrackedDeviceGraphicRaycaster>();
            }

            Image bg = go.AddComponent<Image>();
            VRTheme.Panel(bg);

            return canvas;
        }

        public static void PlaceInFrontOfPlayer(Transform panelTransform, float distance = 1.9f, float verticalOffset = 0.05f)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            Vector3 fwd = rig.Head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();

            Vector3 pos = rig.Head.position + fwd * distance + Vector3.up * verticalOffset;
            panelTransform.position = pos;
            panelTransform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        }

        /// <summary>
        /// Gently recenters an active interactive panel in front of the player if they walk far away
        /// or look away >70 deg for >1.4s so panels never get lost behind the player in VR/Simulator.
        /// </summary>
        public static void MaintainComfortableFacing(Transform panelTransform, ref float strayTimer, float distance = 1.9f, float verticalOffset = 0.02f)
        {
            if (panelTransform == null) return;
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            Vector3 toPanel = panelTransform.position - rig.Head.position;
            float distSq = toPanel.sqrMagnitude;
            Vector3 headFlat = rig.Head.forward; headFlat.y = 0f;
            Vector3 panelFlat = toPanel; panelFlat.y = 0f;

            bool tooFar = distSq > 3.6f * 3.6f || distSq < 0.65f * 0.65f;
            bool lookedAway = headFlat.sqrMagnitude > 0.01f && panelFlat.sqrMagnitude > 0.01f &&
                              Vector3.Angle(headFlat, panelFlat) > 72f;

            if (tooFar || lookedAway)
            {
                strayTimer += Time.unscaledDeltaTime;
                if (strayTimer >= 1.4f)
                {
                    strayTimer = 0f;
                    PlaceInFrontOfPlayer(panelTransform, distance, verticalOffset);
                }
            }
            else
            {
                strayTimer = 0f;
            }
        }

        public static TMP_Text CreateLabel(
            Transform parent,
            string name,
            string text,
            Vector2 anchoredPos,
            Vector2 size,
            float fontSize,
            TextAlignmentOptions align = TextAlignmentOptions.Center,
            Color? color = null,
            FontStyles style = FontStyles.Normal)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = Mathf.Max(fontSize, VRTheme.MinReadableSize);
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color.HasValue ? VRTheme.MapTextColor(color.Value) : VRTheme.TextHigh;
            VRTheme.SetFont(tmp, (style & FontStyles.Bold) != 0 || fontSize >= 44f);
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return tmp;
        }

        public static Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            float fontSize = 36f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            Image img = go.AddComponent<Image>();
            img.raycastTarget = true;
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            TMP_Text txt = CreateLabel(go.transform, "Label", label, Vector2.zero, size - new Vector2(20, 12), fontSize, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
            txt.raycastTarget = false;
            VRTheme.StyleButton(btn, VRTheme.GuessKind(bgColor, label));
            return btn;
        }
    }
}
