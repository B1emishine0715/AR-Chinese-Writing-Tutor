using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    /// <summary>
    /// How this run is executing. Resolved from compile-time context plus the live XR runtime,
    /// never from wishful thinking: the ARCWT_EDITOR_XR define means "Editor XR is requested",
    /// which is not the same as "XR initialized".
    /// </summary>
    public enum ExecutionMode
    {
        /// <summary>Not resolved yet. Callers should never observe this for more than an instant.</summary>
        Unknown,

        /// <summary>Unity Editor without ARCWT_EDITOR_XR: desktop camera, mouse input, no XR.</summary>
        PcDevelopment,

        /// <summary>Editor XR requested and still coming up (or failed to come up).</summary>
        EditorXrStarting,

        /// <summary>Editor XR requested and a loader plus a running display subsystem confirmed.</summary>
        EditorXr,

        /// <summary>Non-Editor player on a real device.</summary>
        DeviceXr
    }

    /// <summary>
    /// Lets the one scene run on a plain PC, under Editor XR (Meta XR Simulator / Link), or on
    /// a device, without the teaching code knowing which.
    ///
    /// Mode selection:
    ///   player build                        -> DeviceXr
    ///   editor without ARCWT_EDITOR_XR      -> PcDevelopment
    ///   editor with    ARCWT_EDITOR_XR      -> EditorXrStarting, promoted to EditorXr only once
    ///                                          XrRuntimeProbe confirms a loader and a running
    ///                                          display subsystem
    ///
    /// XR is reached only through <see cref="XrRuntimeProbe"/> (reflection), so this assembly
    /// still declares no XR references and ARCWT.Teaching stays XR-independent.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class PcDevelopmentMode : MonoBehaviour
    {
        [Header("Scene wiring")]
        [Tooltip("OVRCameraRig root - active in XR modes, inactive in PC development.")]
        [SerializeField] GameObject xrRig;

        [Tooltip("Plain desktop camera - active in PC development, inactive in XR modes.")]
        [SerializeField] GameObject pcCamera;

        [Header("Input")]
        [SerializeField] MouseWritingInputSource mouseInput;
        [SerializeField] StrokeRecorder recorder;

        [Header("Editor XR")]
        [Tooltip("How long to keep waiting for an XR loader/display before reporting the failure.")]
        [SerializeField] float xrStartupGraceSeconds = 8f;

        static ExecutionMode resolved = ExecutionMode.Unknown;
        static XrRuntimeStatus lastStatus;
        static bool loggedOutcome;

        float clock;
        bool camerasApplied;

        /// <summary>
        /// Current execution mode. Resolves itself on first access, so a skipped Awake - which
        /// happens with "Enter Play Mode Options: Disable Scene Reload" - can never leave this
        /// stuck on Unknown.
        /// </summary>
        public static ExecutionMode Current
        {
            get
            {
                if (resolved == ExecutionMode.Unknown) resolved = BaseMode();
                return resolved;
            }
        }

        /// <summary>Most recent XR probe result, for the HUD and logs.</summary>
        public static XrRuntimeStatus XrStatus => lastStatus;

        /// <summary>True when this build/session asked for Editor XR at compile time.</summary>
        public static bool EditorXrRequested
        {
#if UNITY_EDITOR && ARCWT_EDITOR_XR
            get => true;
#else
            get => false;
#endif
        }

        public ExecutionMode Mode => Current;

        /// <summary>The base mode implied by compile-time context alone.</summary>
        static ExecutionMode BaseMode()
        {
#if !UNITY_EDITOR
            return ExecutionMode.DeviceXr;
#elif ARCWT_EDITOR_XR
            return ExecutionMode.EditorXrStarting;
#else
            return ExecutionMode.PcDevelopment;
#endif
        }

#if UNITY_EDITOR && !ARCWT_EDITOR_XR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void SuppressEditorXrAutoInit() => XrRuntimeProbe.TrySetAutomaticLoading(false);
#endif

        void Awake() => Initialize();
        void OnEnable() => Initialize();

        void Initialize()
        {
            if (resolved == ExecutionMode.Unknown) resolved = BaseMode();

            if (resolved == ExecutionMode.PcDevelopment)
            {
                // PC development must not have XR starting underneath it.
                XrRuntimeProbe.TrySetAutomaticLoading(false);
                XrRuntimeProbe.TryStopXr();
            }

            ApplyCameras();
            RefreshXrStatus();
        }

        void Update()
        {
            clock += Time.deltaTime;

            // Promote EditorXrStarting -> EditorXr as soon as XR is genuinely up. XR can come
            // online asynchronously after Awake, so keep checking during the grace period.
            if (resolved == ExecutionMode.EditorXrStarting)
            {
                RefreshXrStatus();
                if (lastStatus.IsRunning)
                {
                    resolved = ExecutionMode.EditorXr;
                    LogOutcome();
                }
                else if (clock >= xrStartupGraceSeconds && !loggedOutcome)
                {
                    // Stay in EditorXrStarting: the request was honoured, XR was not.
                    LogOutcome();
                }
            }
            else if (resolved == ExecutionMode.EditorXr && Time.frameCount % 60 == 0)
            {
                RefreshXrStatus();
            }

            if (!camerasApplied) ApplyCameras();
        }

        void RefreshXrStatus() => lastStatus = XrRuntimeProbe.Query();

        void LogOutcome()
        {
            if (loggedOutcome) return;
            loggedOutcome = true;

            var status = lastStatus;
            if (resolved == ExecutionMode.EditorXr)
            {
                Debug.Log($"[ARCWT] Execution mode: {resolved} - XR loader '{status.LoaderLabel}', " +
                          $"display {status.DisplayLabel}, device '{status.LoadedDeviceName}'.");
                return;
            }

            if (resolved == ExecutionMode.EditorXrStarting)
            {
                Debug.LogWarning(
                    "[ARCWT] Editor XR was requested (ARCWT_EDITOR_XR) but XR did not initialize " +
                    $"within {xrStartupGraceSeconds:F0}s. XR loader: {status.LoaderLabel}. " +
                    $"XR display: {status.DisplayLabel}. " +
                    $"XRGeneralSettings.Instance {(status.ManagerPresent ? "resolved a manager" : "did NOT resolve a manager")}. " +
                    "Check XR Plug-in Management for the ACTIVE build target: a loader must be " +
                    "assigned and 'Initialize XR on Startup' enabled for that target.", this);
                return;
            }

            Debug.Log($"[ARCWT] Execution mode: {resolved}");
        }

        void ApplyCameras()
        {
            bool pcMode = resolved == ExecutionMode.PcDevelopment;

            if (xrRig != null && xrRig.activeSelf == pcMode) xrRig.SetActive(!pcMode);
            if (pcCamera != null && pcCamera.activeSelf != pcMode) pcCamera.SetActive(pcMode);

            // Point the development mouse adapter at whichever camera is actually rendering, so
            // it stays usable under Editor XR without ever re-enabling the desktop camera.
            // Which adapter actually feeds the recorder is WritingInputRouter's decision, not
            // ours - this component owns cameras, not input routing.
            if (mouseInput != null)
            {
                var camera = pcMode ? CameraOn(pcCamera) : ActiveRigCamera();
                if (camera != null) mouseInput.Configure(mouseInput.Paper, camera);
            }

            camerasApplied = true;
            if (!loggedOutcome && pcMode) LogOutcome();
        }

        static Camera CameraOn(GameObject go) => go == null ? null : go.GetComponent<Camera>();

        /// <summary>The enabled camera under the XR rig, e.g. CenterEyeAnchor.</summary>
        Camera ActiveRigCamera()
        {
            if (xrRig == null) return null;
            foreach (var camera in xrRig.GetComponentsInChildren<Camera>(true))
                if (camera.enabled && camera.gameObject.activeInHierarchy)
                    return camera;
            return null;
        }
    }
}
