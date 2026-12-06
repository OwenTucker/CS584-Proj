using UnityEngine;

namespace T1DCGM
{
    /// <summary>Controller fallback that moves the fitted arm based on the headset and wrist.</summary>
    internal sealed class UpperArmEstimator
    {
        float m_UpperLength, m_ForearmLength;
        Vector3 m_ShoulderFromHead, m_AxisInArm, m_SkinInArm, m_OutwardInArm;
        Quaternion m_Heading;
        public Vector3 TorsoForward => m_Heading * Vector3.forward;

        public string Calibrate(ArmModel arm, Pose head, Vector3 wrist, Vector3 forward, Vector3 shoulder, Vector3 elbowCrease)
        {
            m_Heading = Quaternion.LookRotation(forward);
            var error = arm.Calibrate(shoulder, elbowCrease, forward, wrist);
            if (error != null)
                return error;

            m_ShoulderFromHead = arm.shoulder - head.position;
            m_UpperLength = arm.length;
            m_ForearmLength = Vector3.Distance(arm.elbow, wrist);
            if (m_ForearmLength < 0.08f || m_ForearmLength > 0.65f)
                return "Keep your left wrist near its calibration position and try this touch again.";

            var rotation = Solve(wrist - arm.shoulder);
            var inverse = Quaternion.Inverse(rotation);
            m_AxisInArm = inverse * arm.axis;
            m_SkinInArm = inverse * (arm.back - arm.shoulder);
            m_OutwardInArm = inverse * arm.outDir;
            return null;
        }

        public bool UpdatePose(ArmModel arm, Pose head, Vector3 wrist)
        {
            var shoulder = head.position + m_ShoulderFromHead;
            var reach = wrist - shoulder;
            if (reach.sqrMagnitude < 0.0001f)
                return false;

            var rotation = Solve(reach);
            arm.shoulder = shoulder;
            arm.elbow = shoulder + rotation * m_AxisInArm * m_UpperLength;
            arm.back = shoulder + rotation * m_SkinInArm;
            return arm.Build(rotation * m_OutwardInArm) == null;
        }

        Quaternion Solve(Vector3 reach)
        {
            // Two fixed-length segments form a triangle; the bend hint picks an elbow position.
            var direction = reach.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(m_UpperLength - m_ForearmLength) + 0.001f,
                m_UpperLength + m_ForearmLength);
            float along = (m_UpperLength * m_UpperLength - m_ForearmLength * m_ForearmLength + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, m_UpperLength * m_UpperLength - along * along));
            var bend = Vector3.ProjectOnPlane(m_Heading * new Vector3(-0.25f, -1f, -1f), direction);
            if (bend.sqrMagnitude < 0.0001f)
                bend = Vector3.ProjectOnPlane(m_Heading * Vector3.left, direction);
            var axis = (direction * along + bend.normalized * height).normalized;
            return m_Heading * Quaternion.FromToRotation(Vector3.down, Quaternion.Inverse(m_Heading) * axis);
        }
    }
}
