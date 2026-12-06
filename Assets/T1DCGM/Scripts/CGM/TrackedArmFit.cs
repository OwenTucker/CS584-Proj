using UnityEngine;

namespace T1DCGM
{
    /// <summary>Moves the two-touch fit with the tracked upper-arm joint.</summary>
    internal sealed class TrackedArmFit
    {
        const float k_ResponseSeconds = 0.035f;
        Vector3 m_TrackedAxisInJoint, m_ShoulderInJoint, m_ElbowInJoint, m_SkinInJoint, m_OutwardInJoint;
        Vector3 m_Position;
        Quaternion m_Rotation;

        public string Calibrate(ArmModel arm, UpperBodyPose body, Vector3 shoulder, Vector3 elbowCrease)
        {
            var joint = body.LeftUpperArm;
            var trackedAxis = body.LeftElbow - joint.position;
            if (trackedAxis.sqrMagnitude < 0.0225f || trackedAxis.sqrMagnitude > 0.25f)
                return "Hold your upper arm at your side and try this touch again.";

            var local = Quaternion.Inverse(joint.rotation);
            var right = Vector3.ProjectOnPlane(body.RightShoulder - joint.position, Vector3.up).normalized;
            var error = arm.Calibrate(joint.position + joint.rotation * shoulder,
                joint.position + joint.rotation * elbowCrease, Vector3.Cross(right, Vector3.up),
                body.LeftWristValid ? body.LeftWrist : (Vector3?)null);
            if (error != null)
                return error;

            m_Position = joint.position;
            m_Rotation = joint.rotation;
            m_TrackedAxisInJoint = local * trackedAxis.normalized;
            m_ShoulderInJoint = local * (arm.shoulder - joint.position);
            m_ElbowInJoint = local * (arm.elbow - joint.position);
            m_SkinInJoint = local * (arm.back - joint.position);
            m_OutwardInJoint = local * arm.outDir;
            return null;
        }

        public bool Update(ArmModel arm, UpperBodyPose body, float deltaTime, bool reacquired)
        {
            var upperArm = body.LeftElbow - body.LeftUpperArm.position;
            if (upperArm.sqrMagnitude < 0.0225f || upperArm.sqrMagnitude > 0.25f)
                return false;

            // Joint rotation supplies roll. Correct its swing without discarding the fitted offsets.
            var raw = body.LeftUpperArm.rotation;
            var rotation = Quaternion.FromToRotation(raw * m_TrackedAxisInJoint, upperArm.normalized) * raw;
            float blend = reacquired ? 1f : 1f - Mathf.Exp(-deltaTime / k_ResponseSeconds);
            m_Position = Vector3.Lerp(m_Position, body.LeftUpperArm.position, blend);
            m_Rotation = Quaternion.Slerp(m_Rotation, rotation, blend);

            arm.shoulder = m_Position + m_Rotation * m_ShoulderInJoint;
            arm.elbow = m_Position + m_Rotation * m_ElbowInJoint;
            arm.back = m_Position + m_Rotation * m_SkinInJoint;
            return arm.Build(m_Rotation * m_OutwardInJoint) == null;
        }
    }
}
