using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace T1DCGM
{
    /// <summary>Guidance tiers from DESIGN.md (fading scaffolding). Explicit values: serialized in scenes.</summary>
    public enum GuidanceTier { Guided = 0, HapticsOnly = 1, NoHelp = 2 }

    /// <summary>Steps of the CGM application. Explicit values: serialized in scenes.</summary>
    public enum CgmStep
    {
        Intro = 0, CalibShoulder = 1, CalibElbow = 2, CalibMiddleArm = 3,
        Clean = 4, PickUp = 5, Place = 6, Hold = 7, Remove = 8, Result = 9,
    }

    /// <summary>
    /// The pre-meal CGM habit, at a table in the cafeteria: intro, arm calibration, cleaning the site,
    /// applying a one-piece (press-down) applicator to the rear-outside of the upper arm, then a score. The arm steps run in
    /// passthrough (the real room and arm), the rest in the cafeteria. A on the result starts lunch, whose glucose
    /// readings come from this sensor. Guidance fades over attempts: Guided (sleeve, zone, mirror, haptics), Haptics only,
    /// No help.
    /// </summary>
    [DefaultExecutionOrder(100)] // Read the tool and controller transforms after they have moved.
    public class CGMApplicationTrainer : MonoBehaviour
    {
        [Header("Scene")]
        public ProgressBoard board;
        [Tooltip("Optional: station that X moves in front of the learner. Leave empty for a fixed station in the room.")]
        public FollowStart station;
        public Camera xrCamera;
        public Transform trackingSpace;
        public Transform rightController;
        public Transform leftController;
        public GhostArm ghost;
        public ArmMirror mirror;
        public HeldTool wipe;
        public HeldTool applicator;
        [Tooltip("Figure that shows where to touch during calibration.")]
        public CalibrationGuide calibrationGuide;
        [Tooltip("Sensor shown inside the applicator until it is applied.")]
        public GameObject applicatorSensor;
        public Mesh sensorMesh;
        public GameObject tierButtons;
        public PressButton3D guidedButton, hapticsButton, noHelpButton;
        public PressButton3D lobbyButton, lunchButton;
        public AudioSource audioSource;

        [Header("Lunch")]
        [Tooltip("Started from the CGM result; its glucose readings come from this sensor.")]
        public LunchQuizManager lunch;
        [Tooltip("Fades between the cafeteria and passthrough (the real room and arm) for the arm steps.")]
        public RoomPassthrough room;
        [Tooltip("Teleport targets, off until lunch starts: moving the rig would move the calibrated arm.")]
        public Behaviour[] lockedUntilLunch;

        [Header("Controller tip")]
        [Tooltip("Point on the right controller that touches the skin. Tune so the cyan dot sits on the part you press against your arm.")]
        public Vector3 tipOffset = new Vector3(0f, -0.015f, 0.045f);
        public Material tipMaterial;

        [Header("Tracking")]
        [SerializeField, Tooltip("Position of the wrist relative to the left controller grip, in metres.")]
        Vector3 m_LeftGripToWrist = new Vector3(0f, 0f, -0.045f);

        [Header("Rules")]
        public float maxTiltDegrees = 20f;
        public float cleanSeconds = 2.5f;
        [Tooltip("New sites should be at least this far (metres) from recent ones.")]
        public float minSiteSpacing = 0.025f;

        [Header("State")]
        public GuidanceTier tier = GuidanceTier.Guided;
        public CgmStep step = CgmStep.Intro;

        readonly ArmModel m_Arm = new ArmModel();
        InputAction m_Confirm, m_Grip, m_LeftGrip, m_Trigger, m_LeftTrigger, m_Recenter, m_Recalibrate;
        Transform m_Tip;
        HeldTool m_Held;
        float m_CleanTime, m_NextBuzz;
        float m_NextPlacementHaptic;
        XRNode? m_PlacementHapticHand;
        Vector3 m_LastToolPos;
        Vector3 m_PressPoint;
        Placement m_PressPlacement;
        float m_PressTilt;
        bool m_CalibrationGripRequested;
        Vector3 m_CalibrationShoulder;
        Vector3 m_CalibrationForward;
        readonly UpperArmEstimator m_Estimator = new UpperArmEstimator();
        readonly TrackedArmFit m_BodyFit = new TrackedArmFit();
        QuestBodyTracking m_BodyTracking;
        bool m_UsesBodyTracking;
        bool m_ArmTracked;
        Transform m_PressController;
        int m_Attempts;
        GameObject m_AppliedSensor;
        List<Vector2> m_OldSites = new List<Vector2>();
        bool m_Passthrough = true;
        string m_PassthroughNote = "";
        bool m_LunchStarted;
        GuidanceTier m_StartingTier;
        float m_AttemptStart;

        static readonly Color k_Yellow = new Color(1f, 0.84f, 0.25f);
        const float k_PlacementHapticAmplitude = 0.25f;
        const float k_PlacementHapticDuration = 0.18f;
        const float k_PlacementHapticRefresh = 0.10f;

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            m_StartingTier = tier;
            if (xrCamera == null) xrCamera = Camera.main;
            if (rightController == null) rightController = XRInput.FindByName("Right Controller");
            if (leftController == null) leftController = XRInput.FindByName("Left Controller");
            m_BodyTracking = OpenXRSettings.Instance?.GetFeature<QuestBodyTracking>();

            m_Confirm = XRInput.Button("Confirm", "<XRController>{RightHand}/primaryButton", "<Keyboard>/space");
            m_Grip = XRInput.Button("Grip", "<XRController>{RightHand}/gripButton", "<Keyboard>/g");
            m_LeftGrip = XRInput.Button("Left grip", "<XRController>{LeftHand}/gripButton", "<Keyboard>/h");
            m_Trigger = XRInput.Button("Press", "<XRController>{RightHand}/triggerButton", "<Keyboard>/t");
            m_LeftTrigger = XRInput.Button("Left press", "<XRController>{LeftHand}/triggerButton");
            m_Recenter = XRInput.Button("Recenter", "<XRController>{LeftHand}/primaryButton", "<Keyboard>/r");
            m_Recalibrate = XRInput.Button("Recalibrate", "<XRController>{RightHand}/secondaryButton", "<Keyboard>/backspace");

            if (guidedButton != null) guidedButton.onPressed.AddListener(() => Retry(GuidanceTier.Guided));
            if (hapticsButton != null) hapticsButton.onPressed.AddListener(() => Retry(GuidanceTier.HapticsOnly));
            if (noHelpButton != null) noHelpButton.onPressed.AddListener(() => Retry(GuidanceTier.NoHelp));
            if (lobbyButton != null) lobbyButton.onPressed.AddListener(ReturnToLobby);
            if (lunchButton != null) lunchButton.onPressed.AddListener(StartLunch);
        }

        void OnEnable()
        {
            foreach (var a in Actions) a.Enable();
            m_Confirm.performed += OnConfirm;
            m_Grip.performed += OnGripDown;
            m_Grip.canceled += OnGripUp;
            m_LeftGrip.performed += OnLeftGripDown;
            m_LeftGrip.canceled += OnLeftGripUp;
            m_Trigger.performed += OnTrigger;
            m_LeftTrigger.performed += OnLeftTrigger;
            m_Recenter.performed += OnRecenter;
            m_Recalibrate.performed += OnRecalibrate;
        }

        void OnDisable()
        {
            m_CalibrationGripRequested = false;
            m_PressController = null;
            ReleaseHeld();
            m_Confirm.performed -= OnConfirm;
            m_Grip.performed -= OnGripDown;
            m_Grip.canceled -= OnGripUp;
            m_LeftGrip.performed -= OnLeftGripDown;
            m_LeftGrip.canceled -= OnLeftGripUp;
            m_Trigger.performed -= OnTrigger;
            m_LeftTrigger.performed -= OnLeftTrigger;
            m_Recenter.performed -= OnRecenter;
            m_Recalibrate.performed -= OnRecalibrate;
            foreach (var a in Actions) a.Disable();
        }

        void OnDestroy()
        {
            foreach (var a in Actions) a?.Dispose();
        }

        IEnumerable<InputAction> Actions => new[] { m_Confirm, m_Grip, m_LeftGrip, m_Trigger, m_LeftTrigger, m_Recenter, m_Recalibrate };

        void Start()
        {
            if (rightController != null)
            {
                m_Tip = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
                m_Tip.name = "Controller Tip";
                Destroy(m_Tip.GetComponent<Collider>());
                m_Tip.SetParent(rightController, false);
                m_Tip.localPosition = tipOffset;
                m_Tip.localScale = Vector3.one * 0.008f;
                if (tipMaterial != null) m_Tip.GetComponent<Renderer>().sharedMaterial = tipMaterial;
            }
            m_OldSites = SiteHistory.Load();
            SetTeleportLocked(true);
            if (tierButtons != null) tierButtons.SetActive(false);
            Enter(CgmStep.Intro);
        }

        Vector3 TipPosition => m_Tip != null ? m_Tip.position : (rightController != null ? rightController.TransformPoint(tipOffset) : Vector3.zero);

        // ------------------------------------------------------------------ input

        void OnConfirm(InputAction.CallbackContext _)
        {
            if (step == CgmStep.Result)
                StartLunch();
        }

        void OnGripDown(InputAction.CallbackContext _)
        {
            if (step == CgmStep.Intro || IsCalibrating(step))
            {
                // Read the current controller pose and any guide selection after XR updates.
                m_CalibrationGripRequested = true;
                return;
            }
            GripTool(rightController, XRNode.RightHand);
        }

        void OnLeftGripDown(InputAction.CallbackContext _) => GripTool(leftController, XRNode.LeftHand);

        void GripTool(Transform controller, XRNode hand)
        {
            var tool = m_Held;
            if (tool == null)
            {
                tool = step switch
                {
                    CgmStep.Clean => wipe,
                    CgmStep.PickUp or CgmStep.Place => applicator,
                    _ => null,
                };
            }
            if (tool == null || !tool.gameObject.activeInHierarchy || !tool.TryGrip(controller, tipOffset))
                return;

            m_Held = tool;
            if (tool == wipe)
            {
                m_LastToolPos = ghost.transform.InverseTransformPoint(tool.FacePosition);
                XRInput.Haptic(hand, 0.3f, 0.05f);
            }
            Play(ToneLibrary.Click());
            if (tool == applicator && step == CgmStep.PickUp)
                Enter(CgmStep.Place);
        }

        void OnGripUp(InputAction.CallbackContext _) => ReleaseTool(rightController);
        void OnLeftGripUp(InputAction.CallbackContext _) => ReleaseTool(leftController);

        void ReleaseTool(Transform controller)
        {
            var tool = m_Held;
            if (tool == null)
                return;

            bool wasCarrying = tool.CarryingHand == controller;
            if (!tool.ReleaseGrip(controller))
                return;
            if (tool == applicator && wasCarrying)
                StopPlacementHaptic();

            if (m_PressController == controller)
                m_PressController = null;
            if (tool.held)
            {
                if (tool == wipe)
                    m_LastToolPos = ghost.transform.InverseTransformPoint(tool.FacePosition);
                return;
            }

            m_Held = null;
            if (tool == applicator && step == CgmStep.Place)
            {
                board.ShowFeedback("Applicator returned to the desk.", FeedbackKind.Info);
                Enter(CgmStep.PickUp);
            }
            else if (tool == applicator && step == CgmStep.Remove)
            {
                // Letting go also lifts it off the arm.
                FinishApplication();
            }
        }

        void OnTrigger(InputAction.CallbackContext context) =>
            RequestPress(context.control.device is Keyboard ? m_Held?.CarryingHand : rightController);
        void OnLeftTrigger(InputAction.CallbackContext _) => RequestPress(leftController);

        void RequestPress(Transform controller)
        {
            if (CanPress(controller)) m_PressController = controller;
        }

        bool CanPress(Transform controller) => controller != null && step == CgmStep.Place &&
            m_Held != null && m_Held == applicator && m_Held.CarryingHand == controller;

        void PressApplicator()
        {
            var p = m_Arm.Locate(applicator.FacePosition);
            if (!p.touching)
            {
                board.ShowFeedback("Not touching your arm yet.", FeedbackKind.Error);
                Play(ToneLibrary.Error());
                return;
            }
            m_PressPlacement = p;
            m_PressTilt = Vector3.Angle(applicator.FaceDirection, -p.normal);
            m_PressPoint = ghost.transform.InverseTransformPoint(applicator.FacePosition);
            // One click and the sensor is in, like the real one-piece applicators: no waiting.
            Play(ToneLibrary.Click());
            board.ShowFeedback("Click! The sensor is in.", FeedbackKind.Success);
            Enter(CgmStep.Remove);
        }

        void OnRecenter(InputAction.CallbackContext _)
        {
            if (station != null) station.Recenter();
            if (!m_LunchStarted && mirror != null && xrCamera != null)
                mirror.PlacePanel(xrCamera.transform, LearnerForward());
        }

        void OnRecalibrate(InputAction.CallbackContext _)
        {
            if (m_LunchStarted)
                return;
            ReleaseHeld();
            BeginCalibration();
        }

        void ReturnToLobby()
        {
            if (!isActiveAndEnabled || m_LunchStarted || step == CgmStep.Intro)
                return;
            ReleaseHeld();
            ResetTools();
            tier = m_StartingTier;
            m_CleanTime = 0f;
            board.ShowFeedback(string.Empty, FeedbackKind.Info);
            Enter(CgmStep.Intro);
        }

        Vector3 LearnerForward()
        {
            var forward = Vector3.ProjectOnPlane(xrCamera != null ? xrCamera.transform.forward : transform.forward, Vector3.up);
            return forward.sqrMagnitude > 0.01f ? forward.normalized : m_CalibrationForward;
        }

        void BeginCalibration()
        {
            m_CalibrationForward = LearnerForward();
            if (m_CalibrationForward == Vector3.zero) m_CalibrationForward = Vector3.forward;
            if (mirror != null && xrCamera != null)
                mirror.PlacePanel(xrCamera.transform, m_CalibrationForward);
            if (mirror != null && mirror.wheel != null) mirror.wheel.ResetAngle();
            if (calibrationGuide != null) calibrationGuide.ResetAngle();
            m_UsesBodyTracking = false;
            Enter(CgmStep.CalibShoulder);
        }

        void ReleaseHeld()
        {
            StopPlacementHaptic();
            if (m_Held == null) return;
            m_Held.Release();
            m_Held = null;
        }

        // ------------------------------------------------------------------ steps

        bool TryReadArmInputs(out Pose head, out Vector3 wrist)
        {
            head = default;
            wrist = default;
            if (xrCamera == null || leftController == null || !XRInput.IsPoseTracked(InputSystem.GetDevice<XRHMD>()) ||
                !XRInput.IsPoseTracked(XRController.leftHand))
                return false;
            head = new Pose(xrCamera.transform.position, xrCamera.transform.rotation);
            wrist = leftController.position + leftController.rotation * m_LeftGripToWrist;
            return true;
        }

        void RecordCalibrationTouch()
        {
            if (calibrationGuide != null && calibrationGuide.IsTurning)
                return;
            if (rightController == null || !XRInput.IsPoseTracked(XRController.rightHand))
            {
                board.ShowFeedback("Bring your right controller into view and try this touch again.", FeedbackKind.Error);
                return;
            }

            var touch = TipPosition;
            UpperBodyPose body = default;
            bool bodyAvailable = m_BodyTracking != null && m_BodyTracking.TryRead(trackingSpace, out body);
            if (step == CgmStep.CalibShoulder)
                m_UsesBodyTracking = bodyAvailable;
            if (m_UsesBodyTracking && !bodyAvailable)
            {
                board.ShowFeedback("Bring your left arm into view and try this touch again.", FeedbackKind.Error);
                return;
            }

            if (step == CgmStep.CalibShoulder)
            {
                m_CalibrationShoulder = m_UsesBodyTracking
                    ? ToJointSpace(touch, body.LeftUpperArm) : touch;
                XRInput.Haptic(XRNode.RightHand, 0.4f, 0.06f);
                Enter(CgmStep.CalibElbow);
                return;
            }

            if (step == CgmStep.CalibElbow)
            {
                string elbowError = FitElbow(touch, body);
                if (elbowError != null)
                {
                    board.ShowFeedback(elbowError, FeedbackKind.Error);
                    return;
                }
                XRInput.Haptic(XRNode.RightHand, 0.4f, 0.06f);
                Enter(CgmStep.CalibMiddleArm);
                return;
            }

            // Compare the surface touch with the centre line in the arm's pose at this touch.
            bool tracked = m_UsesBodyTracking
                ? m_BodyFit.Update(m_Arm, body, Time.deltaTime, true)
                : TryReadArmInputs(out var head, out var wrist) && m_Estimator.UpdatePose(m_Arm, head, wrist);
            if (!tracked)
            {
                board.ShowFeedback("Keep your left elbow slightly bent and in view, then try the front touch again.", FeedbackKind.Error);
                return;
            }
            string error = m_Arm.CalibrateSurface(touch);
            if (error != null)
            {
                board.ShowFeedback(error, FeedbackKind.Error);
                return;
            }
            m_ArmTracked = true;
            string source = m_UsesBodyTracking ? "Quest body tracking" : "the controller estimate";
            Debug.Log($"[T1D] CGM calibrated with {source}. Fitted diameter: {m_Arm.radius * 200f:0.0} cm.");
            board.ShowFeedback(m_UsesBodyTracking ? "Arm calibrated. The target follows your upper arm."
                : "Arm calibrated with controllers. Sleeve size and twist are approximate.", FeedbackKind.Success);
            Play(ToneLibrary.Success());
            StartAttempt();
        }

        static Vector3 ToJointSpace(Vector3 point, Pose joint) =>
            Quaternion.Inverse(joint.rotation) * (point - joint.position);

        string FitElbow(Vector3 touch, UpperBodyPose body)
        {
            if (m_UsesBodyTracking) touch = ToJointSpace(touch, body.LeftUpperArm);
            float upperLength = Vector3.Distance(m_CalibrationShoulder, touch);
            if (upperLength < 0.15f || upperLength > 0.5f)
                return "Touch the crease inside your left elbow. Press B to redo the shoulder if needed.";

            if (m_UsesBodyTracking)
                return m_BodyFit.Calibrate(m_Arm, body, m_CalibrationShoulder, touch);
            if (!TryReadArmInputs(out var head, out var wrist))
                return "Bring your left controller into view and try this touch again.";
            return m_Estimator.Calibrate(m_Arm, head, wrist, m_CalibrationForward, m_CalibrationShoulder, touch);
        }

        void StartAttempt()
        {
            m_Attempts++;
            if (m_AppliedSensor != null) Destroy(m_AppliedSensor);
            ghost.gameObject.SetActive(true);
            ghost.Build(m_Arm, m_OldSites);
            if (mirror != null && tier == GuidanceTier.Guided) mirror.BuildArm(m_Arm, m_OldSites);
            ResetTools();
            if (tierButtons != null) tierButtons.SetActive(false);
            m_CleanTime = 0f;
            m_AttemptStart = Time.time;
            Enter(CgmStep.Clean);
        }

        void ResetTools()
        {
            if (wipe != null) { wipe.gameObject.SetActive(true); wipe.Release(); }
            if (applicator != null) { applicator.gameObject.SetActive(true); applicator.Release(); }
            if (applicatorSensor != null) applicatorSensor.SetActive(true);
        }

        void Retry(GuidanceTier newTier)
        {
            if (step != CgmStep.Result)
                return;
            tier = newTier;
            board.ShowFeedback($"New attempt: {TierName(tier)}.", FeedbackKind.Info);
            StartAttempt();
        }

        static bool IsCalibrating(CgmStep current) => current >= CgmStep.CalibShoulder && current <= CgmStep.CalibMiddleArm;

        static bool IsApplicationStep(CgmStep current) => current >= CgmStep.Clean && current <= CgmStep.Result;

        void Enter(CgmStep next)
        {
            StopPlacementHaptic();
            step = next;
            m_CalibrationGripRequested = false;
            m_PressController = null;
            if (next == CgmStep.Intro)
            {
                CgmSession.applied = false;
                CgmSession.attempts = 0;
            }
            if (next == CgmStep.Intro || next == CgmStep.CalibShoulder)
            {
                m_Arm.valid = false;
                m_ArmTracked = false;
                if (m_AppliedSensor != null) m_AppliedSensor.SetActive(false);
                if (tierButtons != null) tierButtons.SetActive(false);
            }
            UpdateNavigationButtons();
            if (room != null) room.Request(IsCalibrating(next) || (IsApplicationStep(next) && next != CgmStep.Result));
            bool calibrated = m_ArmTracked && m_Arm.valid && IsApplicationStep(next);
            bool guided = tier == GuidanceTier.Guided;
            ghost.SetVisible(calibrated && (guided || !m_Passthrough), calibrated && guided);
            if (mirror != null) mirror.SetActive(calibrated && guided && next < CgmStep.Result);
            if (next != CgmStep.Place)
            {
                ghost.ShowOutline(default, false, false);
                if (mirror != null) mirror.ShowOutline(default, false, false);
            }
            if (calibrationGuide != null)
                calibrationGuide.Show(IsCalibrating(next) ? (int)next - (int)CgmStep.CalibShoulder : -1);
            ShowStep();
        }

        void ShowStep()
        {
            string counter = step switch
            {
                CgmStep.Intro => "INTRO",
                CgmStep.CalibShoulder or CgmStep.CalibElbow or CgmStep.CalibMiddleArm => $"CALIBRATE  {(int)step} OF 3",
                CgmStep.Result => "RESULT",
                _ => $"APPLY  {(step == CgmStep.Remove ? 4 : (int)step - 3)} OF 4   ({TierName(tier).ToUpperInvariant()})",
            };
            float progress = (int)step / 9f;
            string figureHint = "\n\n<color=#ffd640>Yellow dot on the figure = where.</color>" +
                (string.IsNullOrEmpty(m_PassthroughNote) || m_Passthrough ? "" : "\n\n" + m_PassthroughNote);
            bool guided = tier == GuidanceTier.Guided;

            switch (step)
            {
                case CgmStep.Intro:
                    board.Show(counter, "Before you eat: put on your CGM", k_Yellow,
                        "A CGM reads your glucose <b>every 5 minutes</b>, day and night.\n\n" +
                        "Put one on <b>your own arm</b>, then see how lunch changes your glucose.\n\n" +
                        "Squeeze <b>GRIP</b>, the side button under your right middle finger, to start.\n\n" +
                        "<size=85%>The room switches to your real room so you can see your arm.</size>",
                        "Right GRIP: start calibration" + (station != null ? "      X: move board" : ""), progress);
                    break;
                case CgmStep.CalibShoulder:
                    board.Show(counter, "Top of your left shoulder", Color.white,
                        "Bend your left elbow slightly and rest your upper arm at your side. Keep this pose for all three touches.\n\n" +
                        "Touch the <b>top of your left shoulder</b> with the cyan dot. Squeeze GRIP to record, then release." + figureHint,
                        "Right GRIP: record    B: restart", progress);
                    break;
                case CgmStep.CalibElbow:
                    board.Show(counter, "Crease inside your left elbow", Color.white,
                        "Keep your left elbow slightly bent. Touch the <b>crease inside the bend</b> with the cyan dot." + figureHint,
                        "Right GRIP: record    B: restart", progress);
                    break;
                case CgmStep.CalibMiddleArm:
                    board.Show(counter, "The middle point of the upper arm", Color.white,
                        "Keep your left elbow slightly bent. Touch the <b>front of your upper arm</b> with the cyan dot, halfway " +
                        "between your shoulder and elbow." + figureHint,
                        "Right GRIP: record    B: restart", progress);
                    break;
                case CgmStep.Clean:
                    board.Show(counter, "Clean the site", Color.white,
                        "Use either <b>GRIP</b> to pick up the alcohol wipe. Rub the outer side of your upper arm, toward the back" +
                        (guided ? " (green area)" : "") + "." +
                        "\n\n<size=85%>Grip with your other hand too to turn the wipe or switch hands.</size>",
                        "GRIP: pick up      B: recalibrate", progress);
                    break;
                case CgmStep.PickUp:
                    board.Show(counter, "Pick up the applicator", Color.white,
                        "Let the skin dry.\n\nUse either <b>GRIP</b> to pick up the applicator.",
                        "GRIP: pick up      B: recalibrate", progress);
                    break;
                case CgmStep.Place:
                    board.Show(counter, "Place and click", Color.white,
                        "Hold it <b>flat on the outer side of your upper arm, toward the back</b>" + (guided ? ", in the green area." : ".") +
                        (tier == GuidanceTier.NoHelp ? " Pull the <b>TRIGGER</b> on the hand carrying it." :
                            " When you feel a steady vibration, pull the <b>TRIGGER</b> on the hand carrying it.") +
                        "\n\n<size=85%>Grip with your other hand too to turn it or switch hands.</size>" +
                        (tier == GuidanceTier.NoHelp ? "\n<size=85%>No help this time.</size>" : ""),
                        "GRIP: hold      TRIGGER: click in", progress);
                    break;
                case CgmStep.Remove:
                    board.Show(counter, "Pull away", Color.white,
                        "Pull the applicator <b>straight off</b>. The sensor stays on.",
                        "Move your hand away", progress);
                    break;
            }
        }

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            board.RefreshLive();
            if (m_Tip != null) m_Tip.localPosition = tipOffset;

            if (m_CalibrationGripRequested)
            {
                m_CalibrationGripRequested = false;
                if (step == CgmStep.Intro)
                    BeginCalibration();
                else if (IsCalibrating(step))
                    RecordCalibrationTouch();
                return;
            }

            if (m_LunchStarted || !IsApplicationStep(step))
                return;
            UpperBodyPose body = default;
            Vector3 wrist = default;
            bool tracked = m_UsesBodyTracking
                ? m_BodyTracking.TryRead(trackingSpace, out body) && m_BodyFit.Update(m_Arm, body, Time.deltaTime, !m_ArmTracked)
                : TryReadArmInputs(out var head, out wrist) && m_Estimator.UpdatePose(m_Arm, head, wrist);
            bool regainedTracking = tracked && !m_ArmTracked;
            if (m_ArmTracked != tracked)
            {
                m_ArmTracked = tracked;
                ghost.gameObject.SetActive(tracked);
                if (mirror != null) mirror.SetActive(tracked && tier == GuidanceTier.Guided && step != CgmStep.Result);
                if (!tracked)
                {
                    board.ShowFeedback("Arm tracking paused. Bring your left arm into view.", FeedbackKind.Info);
                    if (mirror != null) mirror.ShowOutline(default, false, false);
                }
                else
                {
                    bool guided = tier == GuidanceTier.Guided;
                    ghost.SetVisible(guided || !m_Passthrough, guided);
                    board.ShowFeedback("Arm tracking resumed.", FeedbackKind.Info);
                }
            }
            if (!tracked)
            {
                StopPlacementHaptic();
                m_PressController = null;
                return;
            }

            ghost.FollowArm(m_Arm);
            bool wristTracked = !m_UsesBodyTracking || body.LeftWristValid;
            if (m_UsesBodyTracking)
            {
                wrist = body.LeftWrist;
                if (!wristTracked) wristTracked = TryReadArmInputs(out _, out wrist);
            }
            ghost.FollowForearm(m_Arm.CentreAt(1f), wrist, wristTracked && tier == GuidanceTier.Guided);
            if (regainedTracking && m_Held == wipe)
                m_LastToolPos = ghost.transform.InverseTransformPoint(wipe.FacePosition);
            if (mirror != null && tier == GuidanceTier.Guided && step != CgmStep.Result)
                mirror.Follow(m_Arm, m_UsesBodyTracking, body, m_Estimator.TorsoForward, wrist, wristTracked, leftController, rightController, m_Held);

            if (m_PressController != null)
            {
                var controller = m_PressController;
                m_PressController = null;
                if (CanPress(controller)) PressApplicator();
            }

            switch (step)
            {
                case CgmStep.Clean: UpdateClean(); break;
                case CgmStep.Place: UpdatePlace(); break;
                case CgmStep.Remove: UpdateRemove(); break;
            }
        }

        void UpdateClean()
        {
            if (m_Held != wipe)
                return;
            var pos = wipe.FacePosition;
            var relative = ghost.transform.InverseTransformPoint(pos);
            float speed = (relative - m_LastToolPos).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
            m_LastToolPos = relative;
            var p = m_Arm.Locate(pos);
            if (!p.touching)
                return;

            if (!p.inZone)
            {
                Buzz(0.35f);
                if (tier == GuidanceTier.Guided)
                    board.ShowFeedback(WhereText(p), FeedbackKind.Info);
                return;
            }

            if (speed > 0.02f)
            {
                m_CleanTime += Time.deltaTime;
                if (Time.time >= m_NextBuzz)
                {
                    ToolHaptic(0.12f, 0.03f);
                    m_NextBuzz = Time.time + 0.1f;
                }
            }

            if (m_CleanTime >= cleanSeconds)
            {
                ReleaseHeld();
                wipe.gameObject.SetActive(false);
                board.ShowFeedback("Site cleaned.", FeedbackKind.Success);
                Play(ToneLibrary.Success());
                Enter(CgmStep.PickUp);
            }
            else if (tier != GuidanceTier.NoHelp)
            {
                board.ShowFeedback($"Cleaning... {Mathf.RoundToInt(100f * m_CleanTime / cleanSeconds)}%", FeedbackKind.Info);
            }
        }

        void UpdatePlace()
        {
            if (m_Held == null || m_Held != applicator || !m_Held.held)
            {
                StopPlacementHaptic();
                return;
            }
            var p = m_Arm.Locate(applicator.FacePosition);
            float tilt = Vector3.Angle(applicator.FaceDirection, -p.normal);
            bool flat = tilt <= maxTiltDegrees;
            bool good = p.touching && p.inZone && flat;
            bool nearSkin = p.surfaceGap < 0.08f && p.t > -0.2f && p.t < 1.2f;

            if (tier == GuidanceTier.Guided)
            {
                ghost.ShowOutline(p, good, nearSkin);
                if (mirror != null) mirror.ShowOutline(p, good, nearSkin);
            }

            UpdatePlacementHaptic(good && tier != GuidanceTier.NoHelp);

            if (tier == GuidanceTier.Guided && nearSkin)
            {
                string where = p.inZone ? "<color=#7f7>in the zone</color>" : "<color=#f77>outside the zone</color>";
                string flatText = flat ? $"<color=#7f7>flat ({tilt:0} degrees)</color>" : $"<color=#f77>tilted {tilt:0} degrees, keep it under {maxTiltDegrees:0}</color>";
                string touch = p.touching ? "touching skin" : $"{Mathf.Max(0f, p.surfaceGap) * 100f:0} cm from skin";
                board.ShowFeedback($"{touch}, {where}, {flatText}", good ? FeedbackKind.Success : FeedbackKind.Info);
            }
        }

        void UpdateRemove()
        {
            if (Vector3.Distance(applicator.FacePosition, ghost.transform.TransformPoint(m_PressPoint)) > 0.04f)
                FinishApplication();
        }

        void FinishApplication()
        {
            if (step != CgmStep.Remove)
                return;
            ReleaseHeld();
            if (applicator != null) applicator.gameObject.SetActive(false);
            if (applicatorSensor != null) applicatorSensor.SetActive(false);
            m_AppliedSensor = ghost.PlaceSensor(sensorMesh, m_PressPlacement.site);
            ShowResult();
        }

        // ------------------------------------------------------------------ result

        void ShowResult()
        {
            var site = m_PressPlacement.site;
            bool inZone = m_PressPlacement.inZone;
            bool flat = m_PressTilt <= maxTiltDegrees;
            float nearest = float.MaxValue;
            foreach (var old in m_OldSites)
                nearest = Mathf.Min(nearest, m_Arm.SkinDistance(site, old));
            bool newSite = nearest >= minSiteSpacing;

            SiteHistory.Add(site);
            m_OldSites = SiteHistory.Load();

            int passed = (inZone ? 1 : 0) + (flat ? 1 : 0) + (newSite ? 1 : 0);
            var sb = new StringBuilder();
            sb.AppendLine(Check(inZone, "Outer side of the upper arm, toward the back", inZone ? "" : WhereText(m_PressPlacement)));
            sb.AppendLine(Check(flat, $"Flat ({m_PressTilt:0}° tilt)", flat ? "" : "Tilting can bend the filament."));
            sb.AppendLine(Check(newSite, "New spot",
                newSite ? "" : $"{nearest * 100f:0.0} cm from an old site. Keep 2.5 cm apart."));
            sb.AppendLine();
            sb.Append("Warm-up skipped for today: your CGM is <b>reading now</b>. Watch it at lunch.");

            StudyLog.Cgm(m_Attempts, TierName(tier), m_PressPlacement.t, m_PressPlacement.angle, inZone, flat, m_PressTilt, newSite,
                Time.time - m_AttemptStart);

            step = CgmStep.Result;
            UpdateNavigationButtons();
            if (room != null) room.Request(false); // back to the cafeteria
            ghost.SetVisible(tier == GuidanceTier.Guided || !m_Passthrough, tier == GuidanceTier.Guided);
            ghost.ShowOutline(default, false, false);
            if (mirror != null) mirror.SetActive(false);
            if (calibrationGuide != null) calibrationGuide.Show(-1);
            board.Show($"RESULT   ({TierName(tier).ToUpperInvariant()})", passed == 3 ? "CGM applied!" : $"Applied: {passed} of 3 checks",
                passed == 3 ? new Color(0.45f, 0.95f, 0.55f) : k_Yellow, sb.ToString(),
                "A: go eat lunch      Retry: poke a tray button", 1f);
            Play(passed == 3 ? ToneLibrary.Finish() : ToneLibrary.Success());
            if (tierButtons != null) tierButtons.SetActive(true);
            CgmSession.applied = true;
            CgmSession.attempts = m_Attempts;
        }

        /// <summary>CGM on: the station steps aside and lunch begins, with readings from this sensor.</summary>
        void StartLunch()
        {
            if (!isActiveAndEnabled || step != CgmStep.Result || m_LunchStarted)
                return;
            m_LunchStarted = true;
            ReleaseHeld();
            if (tierButtons != null) tierButtons.SetActive(false);
            UpdateNavigationButtons();
            // The lunch activity uses the wrist display.
            ghost.SetVisible(false, false);
            if (m_AppliedSensor != null) m_AppliedSensor.SetActive(false);
            if (mirror != null) mirror.SetActive(false);
            SetTeleportLocked(false);
            board.Show("LUNCH", "Your CGM is on", new Color(0.45f, 0.95f, 0.55f),
                "Now let's see what lunch does to your glucose.\n\nYour reading is on your <b>left wrist</b>.",
                "Follow the tablet", 1f);
            Play(ToneLibrary.Success());
            if (lunch != null) lunch.BeginLunch();
        }

        void UpdateNavigationButtons()
        {
            if (lobbyButton != null) lobbyButton.gameObject.SetActive(step != CgmStep.Intro && !m_LunchStarted);
            if (lunchButton != null) lunchButton.gameObject.SetActive(step == CgmStep.Result && !m_LunchStarted);
        }

        void SetTeleportLocked(bool locked)
        {
            if (lockedUntilLunch == null) return;
            foreach (var b in lockedUntilLunch)
                if (b != null) b.enabled = !locked;
        }

        static string Check(bool ok, string label, string why) =>
            (ok ? "<color=#7f7>PASS</color>  " : "<color=#f77>MISS</color>  ") + label + (string.IsNullOrEmpty(why) ? "" : $"\n        <size=80%>{why}</size>");

        string WhereText(Placement p)
        {
            if (p.t < m_Arm.ZoneTMin) return "Too close to the shoulder.";
            if (p.t > m_Arm.ZoneTMax) return "Too close to the elbow.";
            return "Move toward the outer side of your upper arm, toward the back.";
        }

        static string TierName(GuidanceTier t) => t switch
        {
            GuidanceTier.Guided => "Guided",
            GuidanceTier.HapticsOnly => "Haptics only",
            _ => "No help",
        };

        // ------------------------------------------------------------------ helpers

        void ToolHaptic(float amplitude, float duration)
        {
            var hand = m_Held.CarryingHand == leftController ? XRNode.LeftHand : XRNode.RightHand;
            XRInput.Haptic(hand, amplitude, duration);
        }

        void Buzz(float amplitude)
        {
            if (Time.time < m_NextBuzz) return;
            ToolHaptic(amplitude, 0.06f);
            m_NextBuzz = Time.time + 0.15f;
        }

        void UpdatePlacementHaptic(bool ready)
        {
            bool leftHand = applicator.CarryingHand == leftController;
            if (!ready || !XRInput.IsPoseTracked(leftHand ? XRController.leftHand : XRController.rightHand))
            {
                StopPlacementHaptic();
                return;
            }

            var hand = leftHand ? XRNode.LeftHand : XRNode.RightHand;
            float now = Time.unscaledTime;
            if (m_PlacementHapticHand != hand)
            {
                StopPlacementHaptic();
                m_PlacementHapticHand = hand;
                m_NextPlacementHaptic = now;
            }

            if (now < m_NextPlacementHaptic) return;
            // Renew the impulse before it ends so the vibration feels steady while placement is valid.
            XRInput.Haptic(hand, k_PlacementHapticAmplitude, k_PlacementHapticDuration);
            m_NextPlacementHaptic = now + k_PlacementHapticRefresh;
        }

        void StopPlacementHaptic()
        {
            if (!m_PlacementHapticHand.HasValue) return;
            XRInput.StopHaptics(m_PlacementHapticHand.Value);
            m_PlacementHapticHand = null;
        }

        void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
        }

        /// <summary>
        /// Called by <see cref="RoomPassthrough"/> when the view changes. Without the real arm in view (cafeteria, or no
        /// passthrough) the virtual sleeve stands in for it. <paramref name="note"/> explains a failed passthrough.
        /// </summary>
        public void OnRoomChanged(bool realArmVisible, string note)
        {
            m_Passthrough = realArmVisible;
            if (!string.IsNullOrEmpty(note)) m_PassthroughNote = note;
            if (m_LunchStarted)
                return;
            if (step == CgmStep.Result)
                ghost.SetVisible(tier == GuidanceTier.Guided || !m_Passthrough, tier == GuidanceTier.Guided);
            else if (step != CgmStep.Intro)
            {
                bool calibrated = m_ArmTracked && m_Arm.valid && IsApplicationStep(step);
                bool guided = tier == GuidanceTier.Guided;
                ghost.SetVisible(calibrated && (guided || !m_Passthrough), calibrated && guided);
                if (!string.IsNullOrEmpty(note))
                {
                    ShowStep();
                    board.ShowFeedback("No passthrough: your arm is the blue sleeve.", FeedbackKind.Info);
                }
            }
        }
    }

    /// <summary>Whether the CGM went on before lunch, and in how many attempts.</summary>
    public static class CgmSession
    {
        public static bool applied;
        public static int attempts;
    }
}
