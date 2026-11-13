using System;
using ARCWT.App;
using ARCWT.Teaching;
using ARCWT.XR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;

namespace ARCWT.EditorTools
{
    public static class MxInkSetup
    {
        public static void Run()
        {
            try
            {
                foreach (var target in new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone })
                {
                    FeatureHelpers.RefreshFeatures(target);
                    var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(target);
                    var feature = settings.GetFeature<MxInkInteractionProfile>();
                    if (feature == null) throw new Exception("Missing MX Ink profile for " + target);
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                    if (target == BuildTargetGroup.Android)
                    {
                        var session = settings.GetFeature<ARSessionFeature>();
                        if (session == null) throw new Exception("Missing Meta Quest session feature");
                        session.enabled = true;
                        EditorUtility.SetDirty(session);

                        var occlusion = settings.GetFeature<AROcclusionFeature>();
                        if (occlusion == null) throw new Exception("Missing Meta Quest occlusion feature");
                        occlusion.enabled = true;
                        EditorUtility.SetDirty(occlusion);
                    }
                    EditorUtility.SetDirty(settings);
                }
                var scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
                var source = UnityEngine.Object.FindFirstObjectByType<XrWritingInputSource>();
                var fallback = source.GetComponent<XrControllerPointer>();
                var calibrator = source.GetComponent<PaperCalibrator>();
                var lesson = UnityEngine.Object.FindFirstObjectByType<TeachingController>();
                var tracking = new SerializedObject(fallback).FindProperty("trackingSpace").objectReferenceValue;
                var pen = source.GetComponent<MxInkPointer>() ?? source.gameObject.AddComponent<MxInkPointer>();
                Set(pen, "trackingSpace", tracking);
                Set(pen, "controllerFallback", fallback);
                Set(pen, "writingSource", source);
                Set(pen, "calibrator", calibrator);
                Set(pen, "lesson", lesson);
                Set(source, "pointerBehaviour", pen);
                Set(calibrator, "pointerBehaviour", pen);
                var haptics = source.GetComponent<MxInkHaptics>() ?? source.gameObject.AddComponent<MxInkHaptics>();
                Set(haptics, "pointer", pen); Set(haptics, "lesson", lesson); Set(haptics, "calibrator", calibrator);
                var depth = source.GetComponent<PaperDepthOcclusion>() ?? source.gameObject.AddComponent<PaperDepthOcclusion>();
                Set(depth, "panel", UnityEngine.Object.FindFirstObjectByType<LabStatusPanel>());
                Set(pen, "depth", depth);
                Set(source.GetComponent<XrLabControls>(), "depth", depth);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                Debug.Log("[ARCWT-MXINK] OpenXR profile enabled and main scene wired.");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
        static void Set(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
