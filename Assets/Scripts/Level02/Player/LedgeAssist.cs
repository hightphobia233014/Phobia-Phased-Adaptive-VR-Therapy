using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 climb wall: once the player has climbed high enough that their head is above the ledge lip
    /// (while inside the climb zone), they are lifted onto the ledge. In VR you can't swing a leg over a lip,
    /// so this is the "mantle". Also works seated: climbing with the hands is enough.
    /// </summary>
    public class LedgeAssist : MonoBehaviour
    {
        [SerializeField] private ZoneVolume climbZone;
        [SerializeField] private Transform ledgeTop;
        [SerializeField] private float headAboveLip = 0.25f;
        [SerializeField] private string message = "You pulled yourself onto the ledge. The crawlspace is ahead, keep low.";

        private float _cooldownUntil;

        private void Update()
        {
            if (climbZone == null || ledgeTop == null || Time.time < _cooldownUntil) return;
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || !climbZone.PlayerInside) return;
            if (rig.Head.position.y < ledgeTop.position.y + headAboveLip) return;
            _cooldownUntil = Time.time + 3f;
            rig.TeleportFeetTo(ledgeTop.position, ledgeTop.eulerAngles.y);
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.scrape, ledgeTop.position, 0.6f, 1.5f);
            rig.Pulse(0.3f, 0.1f);
            ConfinedDirector.Current?.MarkProgress();
            ConfinedDirector.Current?.Toast(message, 4f);
        }

#if UNITY_EDITOR
        public void EditorConfigure(ZoneVolume zone, Transform top) { climbZone = zone; ledgeTop = top; }
#endif
    }
}
