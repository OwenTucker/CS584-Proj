using TMPro;
using UnityEngine;

namespace T1DCGM
{
    /// <summary>Shows the calibration landmark for the current step.</summary>
    public class CalibrationGuide : MonoBehaviour
    {
        public Transform[] targets;
        public Transform marker;
        public TMP_Text caption;
        public float pulseSpeed = 5f;

        Vector3 m_MarkerScale = Vector3.one;

        void Awake()
        {
            if (marker != null) m_MarkerScale = marker.localScale;
        }

        static readonly string[] k_Captions =
        {
            "TOP OF LEFT SHOULDER", "CREASE INSIDE LEFT ELBOW"
        };

        public void Show(int point)
        {
            bool visible = point >= 0 && point < k_Captions.Length;
            gameObject.SetActive(visible);
            if (!visible) return;
            if (marker != null && targets != null && point < targets.Length && targets[point] != null)
                marker.position = targets[point].position;
            if (caption != null) caption.text = k_Captions[point];
        }

        void Update()
        {
            if (marker == null)
                return;
            float pulse = 1f + 0.35f * Mathf.Sin(Time.time * pulseSpeed);
            marker.localScale = m_MarkerScale * pulse;
        }
    }
}
