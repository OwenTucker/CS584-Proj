using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.OpenXR;

namespace T1DCGM
{
    /// <summary>
    /// Switches between the virtual cafeteria and passthrough (the learner's real room and arm), with a short fade
    /// through black. The CGM trainer asks for passthrough during the arm steps and for the cafeteria otherwise.
    /// If passthrough does not start (headset without colour passthrough, or "Passthrough over Meta Quest Link" off),
    /// it stays in the cafeteria and the trainer shows the virtual sleeve instead of the real arm.
    /// Left Y (P on the keyboard) switches by hand while the arm steps run.
    /// </summary>
    public class RoomPassthrough : MonoBehaviour
    {
        const string k_Extension = "XR_FB_passthrough";
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");

        public Camera xrCamera;
        public ARCameraManager cameraManager;
        [Tooltip("Virtual room hidden while passthrough shows the real one.")]
        public GameObject virtualRoom;
        public CGMApplicationTrainer trainer;
        [Tooltip("Black sphere around the head, faded in and out between the two views.")]
        public Renderer fade;
        public float fadeSeconds = 0.3f;
        [Tooltip("Seconds to wait for passthrough before giving up on it.")]
        public float timeout = 2.5f;
        public Color roomBackground = new Color(0.55f, 0.62f, 0.7f, 1f);

        bool m_Wanted, m_On, m_Confirmed, m_Unavailable;
        float m_OnSince;
        Coroutine m_Fade;
        InputAction m_Toggle;
        MaterialPropertyBlock m_Block;

        void Awake()
        {
            m_Toggle = XRInput.Button("Toggle passthrough", "<XRController>{LeftHand}/secondaryButton", "<Keyboard>/p");
            m_Block = new MaterialPropertyBlock();
        }

        void OnEnable() { m_Toggle.Enable(); m_Toggle.performed += OnToggle; }
        void OnDisable() { m_Toggle.performed -= OnToggle; m_Toggle.Disable(); }
        void OnDestroy() => m_Toggle?.Dispose();

        void Start()
        {
            Apply(false);
            SetFade(0f);
        }

        /// <summary>Asks for passthrough (true) or the cafeteria (false). Repeated requests are ignored.</summary>
        public void Request(bool passthrough)
        {
            if (m_Wanted == passthrough)
                return;
            m_Wanted = passthrough;
            bool target = passthrough && !m_Unavailable;
            // A request can reverse an in-progress fade before it has switched the camera.
            if (target != m_On || m_Fade != null)
                FadeTo(target);
        }

        void OnToggle(InputAction.CallbackContext _)
        {
            if (!m_Wanted || m_Unavailable)
                return;
            FadeTo(!m_On);
        }

        void Update()
        {
            if (!m_On || m_Confirmed || m_Unavailable || m_Fade != null)
                return;

            bool runtimeUp = !string.IsNullOrEmpty(OpenXRRuntime.name);
            bool extension = runtimeUp && OpenXRRuntime.IsExtensionEnabled(k_Extension);
            bool running = cameraManager != null && cameraManager.subsystem != null && cameraManager.subsystem.running;
            if (extension && running)
            {
                m_Confirmed = true;
                Debug.Log($"[T1D] Passthrough running ({OpenXRRuntime.name} {OpenXRRuntime.version}).");
                return;
            }
            // The runtime reports its extensions as soon as it starts, so a missing extension is final.
            if ((runtimeUp && !extension) || Time.time - m_OnSince > timeout)
            {
                m_Unavailable = true;
                string reason = runtimeUp && !extension ? "Passthrough is not available from the headset runtime." : "Passthrough did not start.";
                Debug.Log($"[T1D] {reason} Staying in the virtual room. Runtime: '{OpenXRRuntime.name}'.");
                FadeTo(false, $"<size=80%><color=#fc6>{reason} Your arm is the blue sleeve. " +
                    "For passthrough: Link app > Settings > Beta > Developer Runtime Features + Passthrough over Link, then restart Play.</color></size>");
            }
        }

        void FadeTo(bool passthrough, string note = null)
        {
            if (m_Fade != null) StopCoroutine(m_Fade);
            m_Fade = StartCoroutine(FadeRoutine(passthrough, note));
        }

        IEnumerator FadeRoutine(bool passthrough, string note)
        {
            for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
            {
                SetFade(t / fadeSeconds);
                yield return null;
            }
            SetFade(1f);
            Apply(passthrough);
            if (trainer != null) trainer.OnRoomChanged(passthrough, note);
            yield return null; // let passthrough or the room appear before fading back in
            for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
            {
                SetFade(1f - t / fadeSeconds);
                yield return null;
            }
            SetFade(0f);
            m_Fade = null;
        }

        void Apply(bool passthrough)
        {
            m_On = passthrough;
            if (passthrough) m_OnSince = Time.time;
            if (cameraManager != null) cameraManager.enabled = passthrough;
            if (virtualRoom != null) virtualRoom.SetActive(!passthrough);
            if (xrCamera != null)
            {
                xrCamera.clearFlags = CameraClearFlags.SolidColor;
                // Alpha 0 lets the passthrough layer (composited behind the app) show through.
                xrCamera.backgroundColor = passthrough ? new Color(0f, 0f, 0f, 0f) : roomBackground;
            }
        }

        void SetFade(float alpha)
        {
            if (fade == null) return;
            fade.enabled = alpha > 0.001f;
            m_Block.SetColor(k_BaseColor, new Color(0f, 0f, 0f, Mathf.Clamp01(alpha)));
            fade.SetPropertyBlock(m_Block);
        }
    }
}
