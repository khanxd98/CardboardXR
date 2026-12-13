using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Hausinstallation.Simulation
{
    public sealed class ChapterProgressRecord
    {
        public LessonId LessonId { get; }
        public int BestPercent { get; set; }
        public int BestStars { get; set; }
        public int Completions { get; set; }

        public bool IsCompleted => Completions > 0 && BestStars >= 1;

        public ChapterProgressRecord(LessonId lessonId, int bestPercent = 0, int bestStars = 0, int completions = 0)
        {
            LessonId = lessonId;
            BestPercent = bestPercent;
            BestStars = bestStars;
            Completions = completions;
        }
    }

    /// <summary>
    /// Reines C#-Fortschrittsmodell für alle 6 Kampagnen-Kapitel inkl. XP, Best-Sterne & „VDE-Meisterbrief“ (Specs.md §4.3).
    /// Deterministisch serialisierbar ohne Unity-Engine-Abhängigkeit.
    /// </summary>
    public sealed class CampaignProgressData
    {
        public static readonly LessonId[] CampaignChapters =
        {
            LessonId.SafetyBasicsTutorial,
            LessonId.SchukoSocketWago,
            LessonId.Ausschaltung,
            LessonId.Wechselschaltung,
            LessonId.Kreuzschaltung,
            LessonId.ServiceTroubleshooting
        };

        private readonly Dictionary<LessonId, ChapterProgressRecord> m_Records = new Dictionary<LessonId, ChapterProgressRecord>();

        public int TotalXp { get; private set; }

        public CampaignProgressData()
        {
            for (var i = 0; i < CampaignChapters.Length; i++)
                m_Records[CampaignChapters[i]] = new ChapterProgressRecord(CampaignChapters[i]);
            m_Records[LessonId.Sandbox] = new ChapterProgressRecord(LessonId.Sandbox);
        }

        public ChapterProgressRecord GetRecord(LessonId lesson)
        {
            if (!m_Records.TryGetValue(lesson, out var rec))
            {
                rec = new ChapterProgressRecord(lesson);
                m_Records[lesson] = rec;
            }
            return rec;
        }

        public int CompletedChapterCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < CampaignChapters.Length; i++)
                {
                    if (GetRecord(CampaignChapters[i]).IsCompleted)
                        count++;
                }
                return count;
            }
        }

        public int TotalStarsEarned
        {
            get
            {
                var sum = 0;
                for (var i = 0; i < CampaignChapters.Length; i++)
                    sum += GetRecord(CampaignChapters[i]).BestStars;
                return sum;
            }
        }

        public int MaxCampaignStars => CampaignChapters.Length * 3;

        public float AverageCampaignPercent
        {
            get
            {
                var sum = 0;
                for (var i = 0; i < CampaignChapters.Length; i++)
                    sum += GetRecord(CampaignChapters[i]).BestPercent;
                return (float)sum / CampaignChapters.Length;
            }
        }

        public bool HasVdeMeisterbrief => CompletedChapterCount == CampaignChapters.Length;
        public bool IsMeisterbriefWithHonors => HasVdeMeisterbrief && AverageCampaignPercent >= 85f;

        /// <summary>
        /// Verbucht eine VDE-Auswertung und liefert true, wenn dadurch ein neuer Rekord oder der VDE-Meisterbrief erreicht wurde.
        /// </summary>
        public bool RecordScore(VdeScoreCard card)
        {
            var rec = GetRecord(card.Lesson);
            var improved = false;

            if (card.Passed && card.Stars >= 1)
            {
                rec.Completions++;
                if (card.TotalPercent > rec.BestPercent)
                {
                    rec.BestPercent = card.TotalPercent;
                    improved = true;
                }
                if (card.Stars > rec.BestStars)
                {
                    rec.BestStars = card.Stars;
                    improved = true;
                }
            }

            TotalXp += Math.Max(0, card.XpAwarded);
            return improved;
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append("V1|XP=").Append(TotalXp.ToString(CultureInfo.InvariantCulture));
            foreach (var kvp in m_Records)
            {
                var r = kvp.Value;
                sb.Append('|')
                  .Append((int)r.LessonId).Append(',')
                  .Append(r.BestPercent).Append(',')
                  .Append(r.BestStars).Append(',')
                  .Append(r.Completions);
            }
            return sb.ToString();
        }

        public static CampaignProgressData Deserialize(string raw)
        {
            var data = new CampaignProgressData();
            if (string.IsNullOrWhiteSpace(raw))
                return data;

            var tokens = raw.Split('|');
            for (var i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i].Trim();
                if (token.StartsWith("XP=", StringComparison.Ordinal))
                {
                    if (int.TryParse(token.Substring(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var xp))
                        data.TotalXp = Math.Max(0, xp);
                }
                else if (token.Contains(","))
                {
                    var parts = token.Split(',');
                    if (parts.Length == 4 &&
                        int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var idInt) &&
                        int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pct) &&
                        int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var stars) &&
                        int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var comp) &&
                        Enum.IsDefined(typeof(LessonId), idInt))
                    {
                        var rec = data.GetRecord((LessonId)idInt);
                        rec.BestPercent = Math.Max(0, Math.Min(100, pct));
                        rec.BestStars = Math.Max(0, Math.Min(3, stars));
                        rec.Completions = Math.Max(0, comp);
                    }
                }
            }

            return data;
        }
    }
}
