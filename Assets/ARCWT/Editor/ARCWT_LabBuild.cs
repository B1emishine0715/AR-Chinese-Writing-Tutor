// Reproducible Quest APK build driver, so a lab build is a command rather than a sequence of
// Inspector clicks:
//
//   set ARCWT_APK_PATH=Builds/Quest/ARCWT-LabTest-v3.apk
//   set ARCWT_CLEAN_BUILD=1 & set ARCWT_VERSION=0.4
//   Unity.exe -batchmode -projectPath <project> -executeMethod ARCWT.EditorTools.LabBuild.BuildQuest
//
// It prints the settings that actually matter for a Quest build (architecture, graphics API,
// SDK levels, colour space) so the build log is its own evidence.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ARCWT.EditorTools
{
    public static class LabBuild
    {
        static string Output =>
            Environment.GetEnvironmentVariable("ARCWT_APK_PATH") ?? "Builds/Quest/ARCWT-LabTest-v3.apk";

        public static void BuildQuest()
        {
            var log = new List<string>();
            void L(string s) { log.Add(s); Console.WriteLine("[ARCWT-BUILD] " + s); }
            int exit = 1;
            string originalId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            string originalName = PlayerSettings.productName;
            string originalVersion = PlayerSettings.bundleVersion;
            int originalCode = PlayerSettings.Android.bundleVersionCode;

            try
            {
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                // Optional separate diagnostic app preserves an existing signed lab install.
                var applicationId = Environment.GetEnvironmentVariable("ARCWT_APPLICATION_ID");
                if (!string.IsNullOrEmpty(applicationId))
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, applicationId);
                var productName = Environment.GetEnvironmentVariable("ARCWT_PRODUCT_NAME");
                if (!string.IsNullOrEmpty(productName)) PlayerSettings.productName = productName;

                // A distinct version for a distinct APK, so a headset that already has v2
                // installed cannot silently keep the old build.
                var bump = Environment.GetEnvironmentVariable("ARCWT_VERSION");
                if (!string.IsNullOrEmpty(bump))
                {
                    PlayerSettings.bundleVersion = bump;
                    PlayerSettings.Android.bundleVersionCode += 1;
                }

                var code = Environment.GetEnvironmentVariable("ARCWT_VERSION_CODE");
                if (!string.IsNullOrEmpty(code))
                {
                    if (!int.TryParse(code, out var parsed) || parsed <= 0)
                        throw new ArgumentException("ARCWT_VERSION_CODE must be a positive integer");
                    PlayerSettings.Android.bundleVersionCode = parsed;
                }
                var mxInk = UnityEngine.XR.OpenXR.OpenXRSettings
                    .GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)
                    .GetFeature<ARCWT.XR.MxInkInteractionProfile>();
                if (mxInk == null || !mxInk.enabled)
                    throw new InvalidOperationException("MX Ink profile must be enabled; run MxInkSetup.Run first.");

                L("activeBuildTarget   : " + EditorUserBuildSettings.activeBuildTarget);
                L("scenes              : " + string.Join(", ", scenes));
                L("applicationId       : " + PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android));
                L("bundleVersion       : " + PlayerSettings.bundleVersion +
                  " (code " + PlayerSettings.Android.bundleVersionCode + ")");
                L("minSdk / targetSdk  : " + PlayerSettings.Android.minSdkVersion + " / " +
                  PlayerSettings.Android.targetSdkVersion);
                L("architectures       : " + PlayerSettings.Android.targetArchitectures);
                L("scriptingBackend    : " + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));
                L("graphicsAPIs        : " + string.Join(",",
                    PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).Select(a => a.ToString())));
                L("colorSpace          : " + PlayerSettings.colorSpace);

                // Plain APK for adb install; development build keeps logcat stack traces usable.
                EditorUserBuildSettings.buildAppBundle = false;

                // ARCWT_RELEASE=1 drops BuildOptions.Development. A development build is marked
                // debuggable, which stops Android AOT-compiling it (ART stays at status=verify)
                // and makes IL2CPP emit a far larger libil2cpp.so, so every launch pays to map
                // and relocate it. The trade is that logcat loses managed stack traces.
                var release = Environment.GetEnvironmentVariable("ARCWT_RELEASE") == "1";
                L("buildType           : " + (release ? "release" : "development"));

                Directory.CreateDirectory(Path.GetDirectoryName(Output));
                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = Output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = release ? BuildOptions.None : BuildOptions.Development
                };
                // Incremental Gradle packaging can leave large unreferenced regions inside the
                // APK when entries are rewritten in place; a clean cache avoids that.
                if (Environment.GetEnvironmentVariable("ARCWT_CLEAN_BUILD") == "1")
                    options.options |= BuildOptions.CleanBuildCache;
                L("options             : " + options.options);

                var started = DateTime.Now;
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;

                L("result              : " + summary.result);
                L("duration            : " + (DateTime.Now - started));
                L("totalErrors         : " + summary.totalErrors);
                L("totalWarnings       : " + summary.totalWarnings);
                L("outputPath          : " + summary.outputPath);
                if (File.Exists(Output)) L("apkBytes            : " + new FileInfo(Output).Length);

                foreach (var step in report.steps)
                    foreach (var m in step.messages)
                        if (m.type == LogType.Error || m.type == LogType.Exception)
                            L("ERROR [" + step.name + "] " + m.content.Replace("\n", " | "));

                exit = summary.result == BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception e)
            {
                L("EXCEPTION " + e);
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, originalId);
                PlayerSettings.productName = originalName;
                PlayerSettings.bundleVersion = originalVersion;
                PlayerSettings.Android.bundleVersionCode = originalCode;
            }

            var reportPath = Environment.GetEnvironmentVariable("ARCWT_REPORT");
            if (!string.IsNullOrEmpty(reportPath))
            {
                try { File.WriteAllLines(reportPath, log.ToArray()); } catch { }
            }
            EditorApplication.Exit(exit);
        }
    }
}
