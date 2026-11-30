using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Shared World-Space UI builder adhering strictly to Quest VR ergonomics:
    /// Scale = 0.001, TMP fonts >= 32pt, buttons >= 250x100, TrackedDeviceGraphicRaycaster,
    /// raycastTarget OFF on non-interactive text/panels, zero CanvasScaler.
    /// </summary>
    public static class Level2WorldUIFactory
    {
        public static readonly Color PanelBg = new Color(0.055f, 0.085f, 0.145f, 0.94f);
        public static readonly Color AccentCyan = new Color(0.18f, 0.78f, 0.96f, 1f);
        public static readonly Color AccentEmerald = new Color(0.14f, 0.80f, 0.45f, 1f);
        public static readonly Color AccentAmber = new Color(0.95f, 0.68f, 0.16f, 1f);
        public static readonly Color AccentRed = new Color(0.86f, 0.25f, 0.25f, 1f);
        public static readonly Color ButtonSlate = new Color(0.15f, 0.21f, 0.31f, 1f);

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
            bg.color = PanelBg;
            bg.raycastTarget = false;

            // Clean top accent trim for crisp spatial hierarchy
            GameObject trimGo = new GameObject("TopAccentBar");
            trimGo.transform.SetParent(go.transform, false);
            Image trimImg = trimGo.AddComponent<Image>();
            trimImg.color = AccentCyan;
            trimImg.raycastTarget = false;
            RectTransform trimRt = trimGo.GetComponent<RectTransform>();
            trimRt.anchorMin = new Vector2(0f, 1f);
            trimRt.anchorMax = new Vector2(1f, 1f);
            trimRt.pivot = new Vector2(0.5f, 1f);
            trimRt.anchoredPosition = Vector2.zero;
            trimRt.sizeDelta = new Vector2(0f, 10f);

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
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color ?? Color.white;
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
            img.color = bgColor;
            img.raycastTarget = true;

            Button btn = go.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            btn.colors = cb;

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            TMP_Text txt = CreateLabel(go.transform, "Label", label, Vector2.zero, size - new Vector2(20, 12), fontSize, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
            txt.raycastTarget = false;

            return btn;
        }
    }
}
