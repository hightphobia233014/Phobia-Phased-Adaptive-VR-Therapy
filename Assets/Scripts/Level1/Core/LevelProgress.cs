using UnityEngine;
using UnityEngine.SceneManagement;

namespace FearExposure.Level1
{
    /// <summary>
    /// Tiny save system (PlayerPrefs). Tracks which levels are unlocked and the best Courage score.
    /// Therapist approval unlocks every level regardless of score.
    /// </summary>
    public static class LevelProgress
    {
        private const string UnlockedPrefix = "FE_LevelUnlocked_";
        private const string BestKey = "FE_Level1_BestCourage";
        private const string LastCourageKey = "FE_Level1_LastCourage";
        private const string PendingL2IntroKey = "FE_PendingLevel2Intro";
        private const string TherapistKey = "FE_TherapistApproved";
        private const string PendingConfinedIntroKey = "FE_PendingConfinedIntro";
        private const string ConfinedTutorialKey = "FE_ConfinedTutorialDone";
        private const string SkylineSummaryKey = "FE_SkylineSummary";
        private const string LastSceneKey = "FE_LastScene";
        private const string ConfinedSectionKey = "FE_ConfinedSection";

        // ---- continue: the last level scene the player was in (build index), and the Level02 section reached

        /// <summary>Build index of the last level scene entered (0 = none yet).</summary>
        public static int LastSceneIndex { get { return PlayerPrefs.GetInt(LastSceneKey, 0); } }
        public static bool HasSave { get { return LastSceneIndex > 0 && LastSceneIndex < SceneManager.sceneCountInBuildSettings; } }

        /// <summary>Level02 section to resume at (0 = Section 1).</summary>
        public static int SavedConfinedSection
        {
            get { return PlayerPrefs.GetInt(ConfinedSectionKey, 0); }
            set { PlayerPrefs.SetInt(ConfinedSectionKey, value); PlayerPrefs.Save(); }
        }

        public static string SavedLevelName
        {
            get
            {
                switch (LastSceneIndex)
                {
                    case 1: return "Heights";
                    case 2: return "Heights, part 2";
                    case 3: return "Confined spaces" + (SavedConfinedSection > 0 ? ", section " + (SavedConfinedSection + 1) : "");
                    default: return "";
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookSceneSave()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || scene.buildIndex <= 0) return;   // 0 = start menu
            if (scene.buildIndex == LastSceneIndex) return;                       // same level again: keep its section
            PlayerPrefs.SetInt(LastSceneKey, scene.buildIndex);
            PlayerPrefs.DeleteKey(ConfinedSectionKey);
            PlayerPrefs.Save();
        }

        public static bool TherapistApproved
        {
            get { return PlayerPrefs.GetInt(TherapistKey, 0) == 1; }
            set
            {
                PlayerPrefs.SetInt(TherapistKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static bool IsLevelUnlocked(int level)
        {
            if (level <= 1) return true;
            return TherapistApproved || PlayerPrefs.GetInt(UnlockedPrefix + level, 0) == 1;
        }

        public static void UnlockLevel(int level)
        {
            if (level <= 1) return;
            PlayerPrefs.SetInt(UnlockedPrefix + level, 1);
            PlayerPrefs.Save();
        }

        public static int BestCourage { get { return PlayerPrefs.GetInt(BestKey, 0); } }
        public static int LastLevel1Courage { get { return PlayerPrefs.GetInt(LastCourageKey, 0); } }

        public static void RecordLevel1(int points, bool unlockNext = false)
        {
            PlayerPrefs.SetInt(LastCourageKey, Mathf.Max(0, points));
            if (points > BestCourage)
                PlayerPrefs.SetInt(BestKey, points);
            if (unlockNext)
                PlayerPrefs.SetInt(UnlockedPrefix + 2, 1);
            PlayerPrefs.Save();
        }

        public static void SetPendingLevel2Intro(bool pending)
        {
            PlayerPrefs.SetInt(PendingL2IntroKey, pending ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static bool ConsumePendingLevel2Intro()
        {
            bool pending = PlayerPrefs.GetInt(PendingL2IntroKey, 0) == 1;
            if (pending)
            {
                PlayerPrefs.DeleteKey(PendingL2IntroKey);
                PlayerPrefs.Save();
            }
            return pending;
        }

        /// <summary>Set when Skyline Mission Part 2 ends, so Level02 (confined spaces) can greet the player.</summary>
        public static void SetPendingConfinedIntro(bool pending, string skylineSummary = null)
        {
            PlayerPrefs.SetInt(PendingConfinedIntroKey, pending ? 1 : 0);
            if (skylineSummary != null) PlayerPrefs.SetString(SkylineSummaryKey, skylineSummary);
            PlayerPrefs.Save();
        }

        /// <summary>True once, right after arriving from the Skyline Mission. Returns the short summary saved with it.</summary>
        public static bool ConsumePendingConfinedIntro(out string skylineSummary)
        {
            skylineSummary = PlayerPrefs.GetString(SkylineSummaryKey, "");
            bool pending = PlayerPrefs.GetInt(PendingConfinedIntroKey, 0) == 1;
            if (pending)
            {
                PlayerPrefs.DeleteKey(PendingConfinedIntroKey);
                PlayerPrefs.Save();
            }
            return pending;
        }

        /// <summary>Whether the Level02 controls tutorial was finished once (the player may then skip it).</summary>
        public static bool ConfinedTutorialDone
        {
            get { return PlayerPrefs.GetInt(ConfinedTutorialKey, 0) == 1; }
            set
            {
                PlayerPrefs.SetInt(ConfinedTutorialKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Testing helper: wipes everything this game saved.</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(UnlockedPrefix + 2);
            PlayerPrefs.DeleteKey(UnlockedPrefix + 3);
            PlayerPrefs.DeleteKey(BestKey);
            PlayerPrefs.DeleteKey(LastCourageKey);
            PlayerPrefs.DeleteKey(PendingL2IntroKey);
            PlayerPrefs.DeleteKey(TherapistKey);
            PlayerPrefs.DeleteKey(PendingConfinedIntroKey);
            PlayerPrefs.DeleteKey(ConfinedTutorialKey);
            PlayerPrefs.DeleteKey(SkylineSummaryKey);
            PlayerPrefs.Save();
        }
    }
}
