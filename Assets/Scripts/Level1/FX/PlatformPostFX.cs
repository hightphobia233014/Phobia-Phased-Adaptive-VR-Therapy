using UnityEngine;
using UnityEngine.Rendering;

namespace FearExposure.Level1
{
    /// <summary>
    /// Keeps the cinematic post-processing (tonemapping, colour, bloom) for PC / Quest Link / editor,
    /// and switches it off on a standalone Quest build unless "Enable On Quest" is ticked
    /// (full-screen post costs several ms per frame on mobile GPUs). Put next to the Global Volume.
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public class PlatformPostFX : MonoBehaviour
    {
        [SerializeField] private bool enableOnQuest = false;

        private void Awake()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!enableOnQuest) GetComponent<Volume>().enabled = false;
#endif
        }
    }
}
