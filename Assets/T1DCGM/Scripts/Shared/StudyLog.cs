using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace T1DCGM
{
    /// <summary>
    /// User-study log: one CSV row per event, written to Application.persistentDataPath/StudyLogs. The 2D (HTML) version
    /// writes the same columns, so both conditions can be analysed together.
    /// error_g = answer_g - actual_g: positive means counted too high (glucose can drop low).
    /// </summary>
    public static class StudyLog
    {
        public const string Header =
            "time_iso,participant,condition,elapsed_s,event,item,served,actual_g,answer_g,error_g,abs_error_g,duration_s," +
            "arm_t,arm_angle_deg,in_zone,flat,tilt_deg,new_spot,tier,attempt,notes";

        static string s_Participant = "P00", s_Condition = "VR", s_Path;
        static float s_Start;

        public static string FilePath => s_Path;

        public static void Begin(string participant, string condition)
        {
            s_Participant = string.IsNullOrWhiteSpace(participant) ? "P00" : participant.Trim();
            s_Condition = string.IsNullOrWhiteSpace(condition) ? "VR" : condition.Trim();
            s_Start = Time.realtimeSinceStartup;
            try
            {
                string dir = Path.Combine(Application.persistentDataPath, "StudyLogs");
                Directory.CreateDirectory(dir);
                s_Path = CreateSessionLog(dir, $"{Safe(s_Participant)}_{Safe(s_Condition)}_{DateTime.Now:yyyyMMdd_HHmmss}");
                Debug.Log("[T1D] Study log: " + s_Path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[T1D] Study log could not be created: " + e.Message);
                s_Path = null;
            }
            Row("session_start");
        }

        static string CreateSessionLog(string directory, string basename)
        {
            for (int index = 1; ; index++)
            {
                string suffix = index == 1 ? "" : $"_{index}";
                string path = Path.Combine(directory, basename + suffix + ".csv");
                FileStream stream;
                try
                {
                    stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                }
                catch (IOException) when (File.Exists(path))
                {
                    continue; // Two starts can share the same timestamp.
                }
                using (var writer = new StreamWriter(stream, Encoding.UTF8))
                    writer.Write(Header + "\n");
                return path;
            }
        }

        public static void Cgm(int attempt, string tier, float t, float angle, bool inZone, bool flat, float tilt, bool newSpot, float duration) =>
            Row("cgm_attempt", item: "cgm", duration: duration, t: t, angle: angle, inZone: inZone, flat: flat, tilt: tilt,
                newSpot: newSpot, tier: tier, attempt: attempt);

        /// <summary>Part 1: the learner's estimate for a served dish.</summary>
        public static void Guess(string food, string served, float actual, float guess, float duration) =>
            Row("guess", food, served, actual, guess, duration);

        /// <summary>Part 2: a plate built to a target (answer = target counted, actual = carbs on the plate).</summary>
        public static void Build(string food, float target, float plate, float duration, string items) =>
            Row("build", food, $"target {target:0} g", plate, target, duration, notes: items);

        public static void Summary(float meanAbsError, int rounds) =>
            Row("summary", answer: null, notes: $"mean_abs_error_g={meanAbsError.ToString("0.0", CultureInfo.InvariantCulture)};rounds={rounds}");

        public static void Event(string name, string notes = "") => Row(name, notes: notes);

        static void Row(string evt, string item = "", string served = "", float? actual = null, float? answer = null, float? duration = null,
            float? t = null, float? angle = null, bool? inZone = null, bool? flat = null, float? tilt = null, bool? newSpot = null,
            string tier = "", int? attempt = null, string notes = "")
        {
            if (s_Path == null && evt != "session_start")
                Begin(s_Participant, s_Condition);
            float? error = actual.HasValue && answer.HasValue ? answer - actual : null;
            var cols = new[]
            {
                DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
                s_Participant, s_Condition, F(Time.realtimeSinceStartup - s_Start, "0.00"), evt, item, served,
                F(actual), F(answer), F(error), F(error.HasValue ? Mathf.Abs(error.Value) : (float?)null), F(duration, "0.00"),
                F(t, "0.000"), F(angle, "0.0"), B(inZone), B(flat), F(tilt, "0.0"), B(newSpot), tier,
                attempt.HasValue ? attempt.Value.ToString(CultureInfo.InvariantCulture) : "", notes,
            };
            var sb = new StringBuilder();
            for (int i = 0; i < cols.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Csv(cols[i]));
            }
            if (s_Path == null) return;
            try { File.AppendAllText(s_Path, sb.Append('\n').ToString(), Encoding.UTF8); }
            catch (Exception e) { Debug.LogWarning("[T1D] Study log write failed: " + e.Message); }
        }

        static string F(float? v, string format = "0.#") => v.HasValue ? v.Value.ToString(format, CultureInfo.InvariantCulture) : "";
        static string B(bool? v) => v.HasValue ? (v.Value ? "1" : "0") : "";

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
