using UnityEngine;

namespace T1DCGM
{
    /// <summary>
    /// The first grip carries the tool at the pose it was picked up in. A second grip steers it
    /// around the first grip. Either hand can let go, and the last release returns the tool to the desk.
    /// </summary>
    public class HeldTool : MonoBehaviour
    {
        [Tooltip("Contact face of the tool. Its local -Y points out of the face, toward the skin.")]
        public Transform face;
        public float pickupRadius = 0.12f;
        public string displayName = "tool";

        const float k_MinGripSeparation = 0.025f;

        Vector3 m_HomePosition;
        Quaternion m_HomeRotation;
        Transform m_HomeParent;
        Vector3 m_CarryingGripOffset;
        Vector3 m_GrabOffset;
        Quaternion m_GrabRotation;
        Transform m_SecondHand;
        Vector3 m_SecondGripOffset;
        Vector3 m_LastGripDirection;
        Quaternion m_Turn;

        public Transform CarryingHand { get; private set; }
        public bool held => CarryingHand != null;

        void Awake()
        {
            m_HomeParent = transform.parent;
            m_HomePosition = transform.localPosition;
            m_HomeRotation = transform.localRotation;
        }

        Vector3 GripCentre()
        {
            var col = GetComponentInChildren<Collider>();
            // Both lesson props use boxes. Read their centres from the current poses, even between physics updates.
            if (col is BoxCollider box)
                return box.transform.TransformPoint(box.center);
            return col != null ? col.bounds.center : transform.position;
        }

        public bool TryGrip(Transform controller, Vector3 gripOffset)
        {
            if (controller == null || controller == CarryingHand || m_SecondHand != null)
                return false;

            Follow();
            if (Vector3.Distance(controller.TransformPoint(gripOffset), GripCentre()) > pickupRadius)
                return false;

            if (held)
            {
                m_SecondHand = controller;
                m_SecondGripOffset = gripOffset;
                m_LastGripDirection = GripDirection();
            }
            else
            {
                SetCarryingHand(controller, gripOffset);
            }
            return true;
        }

        public bool ReleaseGrip(Transform controller)
        {
            if (controller == null || (controller != CarryingHand && controller != m_SecondHand))
                return false;

            if (m_SecondHand == null)
            {
                Release();
                return true;
            }

            Follow();
            // Save the current tool pose relative to the remaining hand before dropping the second grip.
            if (controller == CarryingHand)
                SetCarryingHand(m_SecondHand, m_SecondGripOffset);
            else
                SetCarryingHand(CarryingHand, m_CarryingGripOffset);
            return true;
        }

        void SetCarryingHand(Transform controller, Vector3 gripOffset)
        {
            CarryingHand = controller;
            m_CarryingGripOffset = gripOffset;
            m_GrabOffset = controller.InverseTransformPoint(transform.position) - gripOffset;
            m_GrabRotation = Quaternion.Inverse(controller.rotation) * transform.rotation;
            m_SecondHand = null;
            m_LastGripDirection = Vector3.zero;
            m_Turn = Quaternion.identity;
        }

        public void Release()
        {
            m_SecondHand = null;
            CarryingHand = null;
            transform.SetParent(m_HomeParent, false);
            transform.localPosition = m_HomePosition;
            transform.localRotation = m_HomeRotation;
        }

        Vector3 GripDirection()
        {
            var primary = CarryingHand.TransformPoint(m_CarryingGripOffset);
            var secondary = m_SecondHand.TransformPoint(m_SecondGripOffset);
            var betweenHands = secondary - primary;
            return betweenHands.sqrMagnitude < k_MinGripSeparation * k_MinGripSeparation
                ? Vector3.zero
                : CarryingHand.InverseTransformDirection(betweenHands.normalized);
        }

        void OnEnable() => Application.onBeforeRender += Follow;
        void OnDisable() => Application.onBeforeRender -= Follow;

        // Again just before rendering, after the controller pose gets its late update, so the tool does not lag behind.
        void LateUpdate() => Follow();

        void Follow()
        {
            if (!held)
                return;

            if (m_SecondHand != null)
            {
                // Nearly overlapping grips cannot define a stable direction. Keep the last turn
                // until the hands separate, then use that new direction as the next reference.
                var direction = GripDirection();
                if (m_LastGripDirection != Vector3.zero && direction != Vector3.zero)
                    m_Turn = (Quaternion.FromToRotation(m_LastGripDirection, direction) * m_Turn).normalized;
                m_LastGripDirection = direction;
            }

            transform.SetPositionAndRotation(
                CarryingHand.TransformPoint(m_CarryingGripOffset + m_Turn * m_GrabOffset),
                CarryingHand.rotation * m_Turn * m_GrabRotation);
        }

        /// <summary>World direction pointing out of the face (into the skin when applied).</summary>
        public Vector3 FaceDirection => face != null ? -face.up : -transform.up;
        public Vector3 FacePosition => face != null ? face.position : transform.position;
    }
}
