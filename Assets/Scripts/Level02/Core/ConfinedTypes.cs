using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>The five sections of Bunker 7, in play order (design doc "Fear Of Confined Spaces").</summary>
    public enum SectionId
    {
        NarrowingCorridor = 0,
        TunnelNetwork = 1,
        Bunker = 2,
        DamagedTunnel = 3,
        Exit = 4
    }

    /// <summary>"Calm" removes jump scares and the figure's sudden disappearances (design doc, accessibility).</summary>
    public enum IntensityMode
    {
        Full = 0,
        Calm = 1
    }

    public enum PickupKind
    {
        Battery = 0,
        Fuse = 1,
        Medicine = 2
    }

    /// <summary>
    /// Anything that must return to its section-start state when a section is restarted
    /// (time-out in S2, wrong code in S3, collapse in S4). The director calls Capture() when a section
    /// begins and Restore() when it is restarted.
    /// </summary>
    public interface ISectionResettable
    {
        SectionId Section { get; }
        void CaptureSectionStart();
        void RestoreSectionStart();
    }

    internal static class ConfinedUtil
    {
        public static bool IsPlayerCollider(Collider c)
        {
            FearExposure.Level1.PlayerRig rig = FearExposure.Level1.PlayerRig.Instance;
            return rig != null && c != null && c.transform.IsChildOf(rig.RigRoot);
        }

        /// <summary>Angle between the head's forward and the direction to a point (degrees).</summary>
        public static float AngleFromGaze(Vector3 worldPoint)
        {
            FearExposure.Level1.PlayerRig rig = FearExposure.Level1.PlayerRig.Instance;
            if (rig == null || rig.Head == null) return 180f;
            Vector3 to = worldPoint - rig.Head.position;
            if (to.sqrMagnitude < 0.0001f) return 0f;
            return Vector3.Angle(rig.Head.forward, to);
        }

        public static float DistanceFromHead(Vector3 worldPoint)
        {
            FearExposure.Level1.PlayerRig rig = FearExposure.Level1.PlayerRig.Instance;
            if (rig == null || rig.Head == null) return float.MaxValue;
            return Vector3.Distance(rig.Head.position, worldPoint);
        }

        public static string FormatTime(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int s = Mathf.FloorToInt(seconds);
            return (s / 60).ToString("0") + ":" + (s % 60).ToString("00");
        }
    }
}
