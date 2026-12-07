using System.Collections.Generic;
using UnityEngine;

namespace T1DCGM
{
    /// <summary>Rear three-quarter view of the learner's upper body and the fitted CGM sleeve.</summary>
    public class ArmMirror : MonoBehaviour
    {
        public Camera mirrorCamera;
        public Renderer display;
        public RotationWheel wheel;
        public Transform mannequin, torso, leftShoulder, rightShoulder, leftHand, rightUpperArm, rightForearm, rightHand;
        public Transform applicatorView, wipeView;
        public GhostArm sleeve;
        public HeldTool applicator, wipe;

        RenderTexture m_Texture;
        bool m_HasChestFrame;
        Quaternion m_MannequinInChest;

        void Awake()
        {
            if (mirrorCamera == null) return;
            m_Texture = new RenderTexture(768, 768, 24) { name = "Arm Mirror" };
            mirrorCamera.targetTexture = m_Texture;
            mirrorCamera.stereoTargetEye = StereoTargetEyeMask.None;
            mirrorCamera.clearFlags = CameraClearFlags.SolidColor;
            mirrorCamera.backgroundColor = new Color(0.08f, 0.09f, 0.11f);
            if (display != null)
            {
                var material = display.material;
                material.mainTexture = m_Texture;
                material.SetTextureScale("_BaseMap", Vector2.one);
                material.SetTextureOffset("_BaseMap", Vector2.zero);
            }
            SetActive(false);
        }

        void OnDestroy()
        {
            if (m_Texture != null) Destroy(m_Texture);
        }

        public void PlacePanel(Transform learner, Vector3 forward)
        {
            if (display == null || forward.sqrMagnitude < 0.01f) return;
            var left = Vector3.Cross(forward, Vector3.up);
            var sideways = left * 0.64f + forward * 0.44f;
            display.transform.parent.SetPositionAndRotation(learner.position + sideways + Vector3.down * 0.16f,
                Quaternion.LookRotation(sideways, Vector3.up));
        }

        public void BuildArm(ArmModel arm, IList<Vector2> oldSites)
        {
            if (sleeve != null) sleeve.Build(arm, oldSites);
            m_HasChestFrame = false;
        }

        public void ShowOutline(Placement placement, bool good, bool show)
        {
            if (sleeve != null) sleeve.ShowOutline(placement, good, show);
        }

        internal void Follow(ArmModel arm, bool bodyTracked, UpperBodyPose pose,
            Vector3 fallbackForward, Vector3 wrist, bool wristTracked, Transform leftController, Transform rightController, HeldTool held)
        {
            if (!arm.valid || mannequin == null || mirrorCamera == null) return;

            var left = arm.shoulder;
            var fallbackRight = Vector3.Cross(Vector3.up, fallbackForward);
            var right = bodyTracked ? pose.RightShoulder : left + fallbackRight * 0.36f;
            var centre = bodyTracked ? pose.Chest.position : (left + right) * 0.5f;
            var across = Vector3.ProjectOnPlane(right - left, Vector3.up).normalized;
            var forward = Vector3.Cross(across, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            var torsoRotation = Quaternion.LookRotation(forward, Vector3.up);
            if (bodyTracked)
            {
                if (!m_HasChestFrame)
                {
                    m_MannequinInChest = Quaternion.Inverse(pose.Chest.rotation) * torsoRotation;
                    m_HasChestFrame = true;
                }
                torsoRotation = pose.Chest.rotation * m_MannequinInChest;
            }

            torso.SetPositionAndRotation(centre + torsoRotation * (Vector3.down * 0.12f), torsoRotation);
            leftShoulder.SetPositionAndRotation(left, torsoRotation);
            rightShoulder.position = right;
            var size = torso.localScale;
            size.x = Mathf.Clamp(Vector3.Distance(left, right), 0.25f, 0.50f);
            torso.localScale = size;

            if (sleeve != null)
            {
                sleeve.FollowArm(arm);
                sleeve.FollowForearm(arm.CentreAt(1f), wrist, wristTracked);
            }
            leftHand.gameObject.SetActive(wristTracked);
            if (wristTracked)
                leftHand.SetPositionAndRotation(wrist, leftController != null ? leftController.rotation : torsoRotation);

            bool showHand = rightController != null;
            rightHand.gameObject.SetActive(showHand);
            bool showRightArm = showHand && bodyTracked && pose.RightElbowValid;
            rightUpperArm.gameObject.SetActive(showRightArm);
            rightForearm.gameObject.SetActive(showRightArm);
            if (showHand)
            {
                rightHand.SetPositionAndRotation(rightController.position, rightController.rotation);
                if (showRightArm)
                {
                    GhostArm.PlaceLimb(rightUpperArm, right, pose.RightElbow);
                    GhostArm.PlaceLimb(rightForearm, pose.RightElbow, rightController.position);
                }
            }
            FollowTool(applicatorView, applicator, held);
            FollowTool(wipeView, wipe, held);

            // Frame the chest so the learner can see arm motion relative to the torso.
            var chestForward = Vector3.ProjectOnPlane(torsoRotation * Vector3.forward, Vector3.up);
            if (chestForward.sqrMagnitude > 0.01f) forward = chestForward.normalized;
            across = Vector3.Cross(Vector3.up, forward);
            var target = centre - Vector3.up * 0.20f - across * 0.04f;
            var offset = -forward * 0.72f - across * 1.20f + Vector3.up * 0.16f;
            // Orbit the camera so the tracked mannequin, tool, and skin markings turn together in the display.
            if (wheel != null) offset = Quaternion.AngleAxis(-wheel.Angle, Vector3.up) * offset;
            mirrorCamera.transform.SetPositionAndRotation(target + offset, Quaternion.LookRotation(-offset, Vector3.up));
        }

        static void FollowTool(Transform view, HeldTool tool, HeldTool held)
        {
            bool show = tool != null && tool == held;
            view.gameObject.SetActive(show);
            if (show) view.SetPositionAndRotation(tool.transform.position, tool.transform.rotation);
        }

        public void SetActive(bool active)
        {
            if (mirrorCamera != null) mirrorCamera.enabled = active;
            if (mannequin != null) mannequin.gameObject.SetActive(active);
            if (display != null) display.transform.parent.gameObject.SetActive(active);
        }
    }
}
