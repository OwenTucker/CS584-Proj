using UnityEngine;

namespace T1DCGM
{
    /// <summary>Moves the fitted centre line and reference directions with the tracked upper-arm joint.</summary>
    internal sealed class TrackedArmFit
    {
        const float k_ResponseSeconds = 0.035f;
        Vector3 m_TrackedAxisInJoint, m_ShoulderInJoint, m_ElbowInJoint, m_BackInJoint, m_OutwardInJoint;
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
            var axis = trackedAxis.normalized;
            // The touches locate the ends along the tracked centre line. They lie on the skin.
            float shoulderAlong = Vector3.Dot(joint.rotation * shoulder, axis);
            float elbowAlong = Vector3.Dot(joint.rotation * elbowCrease, axis);
            if (elbowAlong <= shoulderAlong)
                return "Touch the crease inside your left elbow. Press B to restart if needed.";
            var error = arm.CalibrateAxis(joint.position + axis * shoulderAlong, joint.position + axis * elbowAlong,
                Vector3.Cross(right, Vector3.up));
            if (error != null)
                return error;

            m_Position = joint.position;
            m_Rotation = joint.rotation;
            m_TrackedAxisInJoint = local * axis;
            m_ShoulderInJoint = local * (arm.shoulder - joint.position);
            m_ElbowInJoint = local * (arm.elbow - joint.position);
            m_BackInJoint = local * arm.backDir;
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

            arm.UpdateFrame(m_Position + m_Rotation * m_ShoulderInJoint, m_Position + m_Rotation * m_ElbowInJoint,
                m_Rotation * m_BackInJoint, m_Rotation * m_OutwardInJoint);
            return true;
        }
    }
}
