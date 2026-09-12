using System;
using System.Reflection;
using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    public enum ExecutionMode
    {
        Unknown,
        PcDevelopment,
        XrDevice
    }

    /// <summary>
    /// Lets the one scene run either on a PC with no headset or on a Quest, without the
    /// teaching code knowing which.
    ///
    /// In the editor this defaults to PC Development: XR auto-initialisation is suppressed,
    /// the OVR camera rig is switched off and a plain desktop camera is switched on. Define
    /// ARCWT_EDITOR_XR to keep XR initialising in the editor instead (for Quest Link or the
    /// standalone Meta XR Simulator).
    ///
    /// XR Management is reached through reflection on purpose: this assembly declares no XR
    /// package references at all, so nothing XR-shaped can leak toward the teaching code.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class PcDevelopmentMode : MonoBehaviour
    {
        [Tooltip("Force PC mode even if an XR device is available.")]
        [SerializeField] bool forcePcMode = true;

        [Header("Scene wiring")]
        [Tooltip("OVRCameraRig root - disabled in PC mode.")]
        [SerializeField] GameObject xrRig;
        [Tooltip("Plain desktop camera - enabled in PC mode.")]
        [SerializeField] GameObject pcCamera;

        [Header("Input")]
        [SerializeField] MouseWritingInputSource mouseInput;
        [SerializeField] StrokeRecorder recorder;

        public static ExecutionMode Current { get; private set; } = ExecutionMode.Unknown;

        public ExecutionMode Mode => Current;

#if UNITY_EDITOR && !ARCWT_EDITOR_XR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void SuppressEditorXrAutoInit() => TrySetAutomaticLoading(false);
#endif

        void Awake()
        {
            bool pcMode = forcePcMode || !IsXrActive();
            Current = pcMode ? ExecutionMode.PcDevelopment : ExecutionMode.XrDevice;

            if (pcMode)
            {
                TrySetAutomaticLoading(false);
                TryStopXr();
            }

            if (xrRig != null) xrRig.SetActive(!pcMode);
            if (pcCamera != null) pcCamera.SetActive(pcMode);

            if (pcMode && mouseInput != null)
            {
                var camera = pcCamera != null ? pcCamera.GetComponent<Camera>() : null;
                if (camera != null) mouseInput.Configure(mouseInput.Paper, camera);
                if (recorder != null) recorder.SetInputSource(mouseInput);
            }

            Debug.Log($"[ARCWT] Execution mode: {Current}");
        }

        // ---- XR Management access, entirely by reflection ----------------------------------

        static object GetXrManager()
        {
            try
            {
                var settingsType = FindType("UnityEngine.XR.Management.XRGeneralSettings");
                if (settingsType == null) return null;

                var instance = settingsType
                    .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                    ?.GetValue(null);
                if (instance == null) return null;

                return settingsType
                    .GetProperty("Manager", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(instance);
            }
            catch (Exception)
            {
                return null;
            }
        }

        static void TrySetAutomaticLoading(bool value)
        {
            try
            {
                var manager = GetXrManager();
                if (manager == null) return;
                manager.GetType()
                    .GetProperty("automaticLoading", BindingFlags.Public | BindingFlags.Instance)
                    ?.SetValue(manager, value);
            }
            catch (Exception)
            {
                // XR Management absent or changed shape: PC mode does not depend on this.
            }
        }

        static void TryStopXr()
        {
            try
            {
                var manager = GetXrManager();
                if (manager == null) return;
                var type = manager.GetType();

                var activeLoader = type
                    .GetProperty("activeLoader", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(manager);
                if (activeLoader == null) return;

                type.GetMethod("StopSubsystems", BindingFlags.Public | BindingFlags.Instance)
                    ?.Invoke(manager, null);
                type.GetMethod("DeinitializeLoader", BindingFlags.Public | BindingFlags.Instance)
                    ?.Invoke(manager, null);
            }
            catch (Exception)
            {
            }
        }

        static bool IsXrActive()
        {
            try
            {
                var manager = GetXrManager();
                if (manager == null) return false;
                var activeLoader = manager.GetType()
                    .GetProperty("activeLoader", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(manager);
                return activeLoader != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }
    }
}
