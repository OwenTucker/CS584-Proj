using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace T1DCGM
{
    /// <summary>Turns in response to a horizontal drag. The wheel stays fixed in place.</summary>
    public class RotationWheel : XRSimpleInteractable, IFarAttachProvider
    {
        const float k_DegreesPerMetre = 900f;

        public Transform dial;
        public InteractableFarAttachMode farAttachMode { get; set; } = InteractableFarAttachMode.Far;
        public float Angle { get; private set; }

        Transform m_DragPoint;
        float m_StartX;
        float m_StartAngle;

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !(interactor is XRPokeInteractor) && base.IsSelectableBy(interactor);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            m_DragPoint = args.interactorObject.GetAttachTransform(this);
            m_StartX = LocalX(m_DragPoint.position);
            m_StartAngle = Angle;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            m_DragPoint = null;
        }

        void Update()
        {
            if (m_DragPoint == null) return;
            float drag = LocalX(m_DragPoint.position) - m_StartX;
            SetAngle(m_StartAngle - drag * k_DegreesPerMetre);
        }

        float LocalX(Vector3 point) => transform.InverseTransformPoint(point).x;

        void SetAngle(float angle)
        {
            Angle = Mathf.DeltaAngle(0f, angle);
            if (dial != null) dial.localRotation = Quaternion.Euler(0f, 0f, -Angle);
        }

        public void ResetAngle()
        {
            if (isSelected) interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            SetAngle(0f);
        }
    }
}
