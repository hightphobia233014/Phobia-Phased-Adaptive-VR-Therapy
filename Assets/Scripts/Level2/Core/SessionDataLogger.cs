using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FearExposure.Level2
{
    [Serializable]
    public class TaskSessionRecord
    {
        public string task;
        public string difficulty;
        public float time;
        public int falls;
        public int fearBefore;
        public int fearAfter;
        public int stars;
        public int coins;
        public string badge;
        public string date;
    }

    [Serializable]
    public class SessionLogContainer
    {
        public List<TaskSessionRecord> records = new List<TaskSessionRecord>();
    }

    /// <summary>
    /// Persists per-task clinical exposure telemetry as JSON so therapists / teachers
    /// can track fear habituation across tasks and sessions.
    /// </summary>
    public class SessionDataLogger : MonoBehaviour
    {
        public static SessionDataLogger Instance { get; private set; }

        [SerializeField] private string logFolderName = "FearExposureLogs";
        [SerializeField] private string logFileName = "level2_session_logs.json";

        private SessionLogContainer _container = new SessionLogContainer();
        private string _fullPath;

        public IReadOnlyList<TaskSessionRecord> Records => _container.records;
        public string LogFilePath => EnsurePath();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadExisting();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private string EnsurePath()
        {
            if (string.IsNullOrEmpty(_fullPath))
            {
                string dir = Path.Combine(Application.persistentDataPath, logFolderName);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                _fullPath = Path.Combine(dir, logFileName);
            }
            return _fullPath;
        }

        public void LoadExisting()
        {
            string path = EnsurePath();
            if (!File.Exists(path)) return;
            try
            {
                string json = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    var loaded = JsonUtility.FromJson<SessionLogContainer>(json);
                    if (loaded != null && loaded.records != null)
                        _container = loaded;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SessionDataLogger] Could not read existing log file: " + ex.Message);
            }
        }

        public TaskSessionRecord SaveTaskRecord(
            string taskName,
            string difficultyName,
            float elapsedSeconds,
            int fallCount,
            int fearBefore,
            int fearAfter,
            int stars,
            int coins,
            string badge)
        {
            var record = new TaskSessionRecord
            {
                task = taskName,
                difficulty = difficultyName,
                time = (float)Math.Round(elapsedSeconds, 2),
                falls = fallCount,
                fearBefore = Mathf.Clamp(fearBefore, 0, 10),
                fearAfter = Mathf.Clamp(fearAfter, 0, 10),
                stars = Mathf.Clamp(stars, 1, 3),
                coins = Mathf.Max(0, coins),
                badge = badge ?? string.Empty,
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };

            _container.records.Add(record);

            try
            {
                string json = JsonUtility.ToJson(_container, true);
                File.WriteAllText(EnsurePath(), json);

                // Also write individual task snapshot file for quick per-session ingestion
                string safeTask = taskName.Replace(" ", "_").Replace(":", "");
                string singlePath = Path.Combine(
                    Path.GetDirectoryName(EnsurePath()),
                    $"{DateTime.Now:yyyyMMdd_HHmmss}_{safeTask}.json");
                File.WriteAllText(singlePath, JsonUtility.ToJson(record, true));

                Debug.Log($"[SessionDataLogger] Saved {taskName} telemetry -> {_fullPath}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SessionDataLogger] Failed to write session JSON: " + ex.Message);
            }

            return record;
        }
    }
}
