using TMPro;
using UnityEngine;

namespace FearExposure.UI
{
    /// <summary>
    /// The shared UI assets (fonts and the rounded-rectangle sprite) used by <see cref="VRTheme"/>.
    /// Lives at Assets/UI/Theme/Resources/VRThemeAssets.asset, created by UI > Apply VR Theme.
    /// </summary>
    public class VRThemeAssets : ScriptableObject
    {
        [Tooltip("Body text (Inter Regular, dynamic SDF).")]
        public TMP_FontAsset regular;
        [Tooltip("Headings and button labels (Inter SemiBold, dynamic SDF).")]
        public TMP_FontAsset strong;
        [Tooltip("White rounded rectangle, 128 px, 48 px corner radius, 9-sliced.")]
        public Sprite rounded;
    }
}
