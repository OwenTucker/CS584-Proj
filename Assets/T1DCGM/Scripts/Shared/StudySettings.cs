using UnityEngine;

namespace T1DCGM
{
    /// <summary>
    /// Set the participant ID here (Inspector) before pressing Play; every event of the session is logged under it.
    /// The log path is printed to the Console.
    /// </summary>
    public class StudySettings : MonoBehaviour
    {
        public string participantId = "P01";
        public string condition = "VR";
        [Tooltip("Forget earlier CGM sites so every participant starts the same (the 2D version does the same by default).")]
        public bool clearCgmSitesOnStart = true;

        void Awake()
        {
            if (clearCgmSitesOnStart) SiteHistory.Clear();
            StudyLog.Begin(participantId, condition);
        }

        void OnApplicationQuit() => StudyLog.Event("session_end");
    }
}
