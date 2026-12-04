using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// Per-section performance for the Section 5 results: time to solve, failures, wrong codes,
    /// calm-mode use, safe-room visits. Saved as JSON lines to persistentDataPath/ConfinedSessions.jsonl
    /// so a therapist can follow progress across sessions.
    /// </summary>
    [Serializable]
    public class ConfinedSessionStats
    {
        public const int SectionCount = 5;
        public static readonly string[] SectionNames = { "Narrowing Corridor", "Tunnel Network", "The Bunker", "Damaged Tunnel", "Exit" };

        public string date;
        public string intensity = "Full";
        public float[] sectionSeconds = new float[SectionCount];
        public int[] sectionFails = new int[SectionCount];
        public int wrongCodes;
        public int wrongButtons;
        public int falls;
        public int safeRoomVisits;
        public int medicinesUsed;
        public float totalSeconds;
        public string title;
        public int score;

        public int TotalFails
        {
            get { int f = 0; for (int i = 0; i < SectionCount; i++) f += sectionFails[i]; return f; }
        }

        /// <summary>Score 0-1000 from time and failures; never punishes using the safe room (therapy rule).</summary>
        public int ComputeScore()
        {
            float s = 1000f;
            // Design-doc target times (minutes) per section: 6, 10, 12, 12, 5.
            float[] target = { 360f, 600f, 720f, 720f, 300f };
            for (int i = 0; i < SectionCount; i++)
            {
                float over = Mathf.Max(0f, sectionSeconds[i] - target[i]);
                s -= Mathf.Min(80f, over / 6f);
                s -= sectionFails[i] * 60f;
            }
            s -= wrongCodes * 15f + wrongButtons * 10f + falls * 20f;
            score = Mathf.Clamp(Mathf.RoundToInt(s), 0, 1000);
            return score;
        }

        /// <summary>Therapy titles (design doc Level 5): awarded from overall performance.</summary>
        public string ComputeTitle()
        {
            int sc = score > 0 ? score : ComputeScore();
            if (TotalFails == 0 && sc >= 850) title = "Master of the Deep: you stayed calm in every tight space";
            else if (sc >= 700) title = "Tunnel Breaker: steady under pressure";
            else if (sc >= 500) title = "Pathfinder: you kept going when it got narrow";
            else title = "Survivor: you made it out, and that is what counts";
            return title;
        }

        public string BuildSummary()
        {
            StringBuilder sb = new StringBuilder(512);
            for (int i = 0; i < SectionCount; i++)
            {
                sb.Append(i + 1).Append(". ").Append(SectionNames[i]).Append("  ")
                  .Append(ConfinedUtil.FormatTime(sectionSeconds[i]));
                if (sectionFails[i] > 0) sb.Append("   failed ").Append(sectionFails[i]).Append("x");
                sb.Append('\n');
            }
            sb.Append("Total time ").Append(ConfinedUtil.FormatTime(totalSeconds))
              .Append("   Wrong codes ").Append(wrongCodes)
              .Append("   Wrong buttons ").Append(wrongButtons).Append('\n');
            sb.Append("Health portions used ").Append(medicinesUsed)
              .Append("   Safe room visits ").Append(safeRoomVisits);
            return sb.ToString();
        }

        public string Save()
        {
            try
            {
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                string path = Path.Combine(Application.persistentDataPath, "ConfinedSessions.jsonl");
                File.AppendAllText(path, JsonUtility.ToJson(this) + "\n");
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Level02] Could not save session log: " + e.Message);
                return null;
            }
        }
    }
}
