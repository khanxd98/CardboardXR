using System;
using System.IO;
using Hausinstallation.Simulation;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// 100 % lokaler Offline-Fortschrittsspeicher für Kampagnen-Sterne, XP & VDE-Meisterbrief (Specs.md §2.1 Nr. 4 & §4.3).
    /// Im Batchmode-Testbetrieb optional rein im Arbeitsspeicher, um echte Nutzer-Spielstände nicht zu überschreiben.
    /// </summary>
    public sealed class CampaignProgressStore
    {
        private const string k_FileName = "hausinstallation_campaign_v1.dat";

        private readonly bool m_Ephemeral;
        private readonly string m_FilePath;

        public CampaignProgressData Data { get; private set; }
        public string FilePath => m_FilePath;

        public CampaignProgressStore(bool ephemeral = false, string customPath = null)
        {
            m_Ephemeral = ephemeral;
            m_FilePath = string.IsNullOrEmpty(customPath)
                ? Path.Combine(Application.persistentDataPath, k_FileName)
                : customPath;
            Load();
        }

        public void Load()
        {
            if (m_Ephemeral)
            {
                Data = new CampaignProgressData();
                return;
            }

            try
            {
                if (File.Exists(m_FilePath))
                {
                    var raw = File.ReadAllText(m_FilePath);
                    Data = CampaignProgressData.Deserialize(raw);
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Hausinstallation] Kampagnen-Spielstand konnte nicht geladen werden: {ex.Message}");
            }

            Data = new CampaignProgressData();
        }

        public bool RecordAndSave(VdeScoreCard scoreCard)
        {
            var improved = Data.RecordScore(scoreCard);
            Save();
            return improved;
        }

        public void Save()
        {
            if (m_Ephemeral || Data == null)
                return;

            try
            {
                var dir = Path.GetDirectoryName(m_FilePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(m_FilePath, Data.Serialize());
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Hausinstallation] Kampagnen-Spielstand konnte nicht gespeichert werden: {ex.Message}");
            }
        }

        public void ResetAll()
        {
            Data = new CampaignProgressData();
            Save();
        }
    }
}
