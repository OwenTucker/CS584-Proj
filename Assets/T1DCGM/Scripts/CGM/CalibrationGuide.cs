using TMPro;
using UnityEngine;

namespace T1DCGM
{
    /// <summary>Shows the calibration landmark for the current step.</summary>
    public class CalibrationGuide : MonoBehaviour
    {
        public Transform[] targets;
        public Transform figure;
        public Transform marker;
        public TMP_Text caption;
        public RotationWheel wheel;
        public float pulseSpeed = 5f;

        public bool IsTurning => wheel != null && wheel.isSelected;

        Vector3 m_MarkerScale = Vector3.one;
        Quaternion m_StartingRotation;

        void Awake()
        {
            if (marker != null) m_MarkerScale = marker.localScale;
            if (figure != null) m_StartingRotation = figure.localRotation;
        }

        static readonly string[] k_Captions =
        {
            "TOP OF LEFT SHOULDER", "CREASE INSIDE LEFT ELBOW", "FRONT OF LEFT UPPER ARM, HALFWAY DOWN"
        };

        public void ResetAngle()
        {
            if (wheel != null) wheel.ResetAngle();
        }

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

        void LateUpdate()
        {
            if (wheel != null && figure != null)
                figure.localRotation = Quaternion.AngleAxis(wheel.Angle, Vector3.up) * m_StartingRotation;
        }
    }
}
