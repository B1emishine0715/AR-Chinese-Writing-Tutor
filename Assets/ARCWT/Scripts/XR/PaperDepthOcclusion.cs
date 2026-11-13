using ARCWT.App;
using Meta.XR.EnvironmentDepth;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace ARCWT.XR
{
    /// <summary>Opt-in depth comparison for Quest, with ordinary guides while depth is unavailable.</summary>
    [DisallowMultipleComponent]
    public sealed class PaperDepthOcclusion : MonoBehaviour
    {
        [SerializeField] LabStatusPanel panel;
        EnvironmentDepthManager depth;
        bool requested;
        string lastStatus;

        public void ToggleDiagnostics() => panel?.ToggleDiagnostics();

        public void ToggleDepth()
        {
            requested = !requested;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (requested && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
                UnityEngine.Android.Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission);
#endif
            if (!requested && depth != null) depth.enabled = false;
            Update();
        }

        void Update()
        {
            if (!requested)
            {
                Publish("Depth OFF");
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
            {
                if (depth != null && depth.enabled) depth.enabled = false;
                Publish("Depth needs spatial data permission");
                return;
            }
#endif
            var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
            if (loader?.GetLoadedSubsystem<XRDisplaySubsystem>()?.running != true)
            {
                Publish("Depth waiting for XR");
                return;
            }
            if (!EnvironmentDepthManager.IsSupported)
            {
                Publish("Depth unavailable");
                return;
            }

            if (depth == null)
            {
                depth = gameObject.AddComponent<EnvironmentDepthManager>();
                depth.RemoveHands = false;
                depth.OcclusionShadersMode = OcclusionShadersMode.SoftOcclusion;
            }
            if (!depth.enabled) depth.enabled = true;
            Publish(depth.IsDepthAvailable ? "Depth ON" : "Depth waiting for frames");
        }

        void OnDisable()
        {
            requested = false;
            if (depth != null) depth.enabled = false;
            Publish("Depth OFF");
        }

        void Publish(string status)
        {
            if (lastStatus == status) return;
            bool initial = lastStatus == null;
            lastStatus = status;
            PaperCalibrationStatus.DepthDetail = status;
            if (!initial || requested) panel?.ShowNotice(status);
            Debug.Log($"[ARCWT-DEPTH] {status}");
        }
    }
}
