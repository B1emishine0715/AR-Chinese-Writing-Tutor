// Unattended XR smoke test. Gated behind ARCWT_AUTO_XR=1 so it is inert in normal editor use.
//
//   set ARCWT_AUTO_XR=1 && Unity.exe -projectPath <project>
//
// Opens Main.unity, enters Play Mode for 30s against whatever OpenXR runtime is active (the
// Meta XR Simulator here), then exits. Combined with ARCWT_LiveXrProbe this answers "does the
// XR session come up and does it hand us controllers" without a human in the loop.
//
// It automates ONLY entering and leaving Play Mode. It never synthesizes controller poses or
// button presses: whether a real press does the right thing stays a human verification, and on
// real hardware that is the only kind that counts.
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ARCWT.EditorTools
{
    [InitializeOnLoad]
    public static class AutoXrRun
    {
        const string Tag = "[ARCWT-AUTO]";
        const string PhaseKey = "ARCWT_AUTO_PHASE";
        const string DeadlineKey = "ARCWT_AUTO_DEADLINE";
        const string ScenePath = "Assets/Scenes/Main.unity";

        // Long enough for OpenXR to create the session, the display to start and devices to
        // appear (they arrive several seconds after play begins).
        const double PlaySeconds = 30.0;

        static AutoXrRun()
        {
            if (Environment.GetEnvironmentVariable("ARCWT_AUTO_XR") != "1") return;
            EditorApplication.update += Tick;
            Debug.Log($"{Tag} auto run armed");
        }

        static int Phase
        {
            get => SessionState.GetInt(PhaseKey, 0);
            set => SessionState.SetInt(PhaseKey, value);
        }

        static void Tick()
        {
            switch (Phase)
            {
                case 0: OpenScene(); break;
                case 1: StartPlay(); break;
                case 2: WaitInPlay(); break;
                case 3: FinishUp(); break;
            }
        }

        static bool Busy => EditorApplication.isCompiling || EditorApplication.isUpdating;

        static void OpenScene()
        {
            if (Busy) return;
            var open = EditorSceneManager.GetActiveScene();
            if (open.path != ScenePath)
            {
                Debug.Log($"{Tag} opening {ScenePath} (was '{open.path}')");
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            Phase = 1;
        }

        static void StartPlay()
        {
            if (Busy || EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetFloat(DeadlineKey, (float)(EditorApplication.timeSinceStartup + PlaySeconds));
            Phase = 2;
            Debug.Log($"{Tag} entering play mode for {PlaySeconds:F0}s");
            EditorApplication.EnterPlaymode();
        }

        static void WaitInPlay()
        {
            if (EditorApplication.timeSinceStartup < SessionState.GetFloat(DeadlineKey, 0f)) return;
            Phase = 3;
            if (EditorApplication.isPlaying)
            {
                Debug.Log($"{Tag} leaving play mode");
                EditorApplication.ExitPlaymode();
            }
        }

        static void FinishUp()
        {
            if (EditorApplication.isPlaying) return;
            Phase = 4;
            Debug.Log($"{Tag} done - quitting editor");
            EditorApplication.Exit(0);
        }
    }
}
