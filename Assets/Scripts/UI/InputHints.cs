namespace FearExposure.UI
{
    /// <summary>
    /// On-screen control hints worded for the device in use: Quest controller buttons when a headset is
    /// active, keyboard keys only in the Unity XR Device Simulator (where no headset is active).
    /// </summary>
    public static class InputHints
    {
        public static bool Headset => UnityEngine.XR.XRSettings.isDeviceActive;

        /// <summary>The Quest wording on a headset, the keyboard wording in the simulator.</summary>
        public static string Pick(string quest, string desktop) => Headset ? quest : desktop;
    }
}
