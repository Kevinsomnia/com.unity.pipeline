using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Unity.Pipeline.Editor
{
    /// <summary>
    /// Keeps the Run In Background override (CLI-1432) out of builds, as <see cref="RunInBackgroundSaveGuard"/> keeps it out of saves.
    /// In the Editor, Application.runInBackground is the project's own Player Settings value, which a build bakes in.
    /// </summary>
#if UNITY_6000_3_OR_NEWER
    class RunInBackgroundBuildGuard : IPreprocessBuildWithContext, IPostprocessBuildWithReport
#else
    class RunInBackgroundBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
#endif
    {
        public int callbackOrder => 0;

        // Unity skips OnPostprocessBuild for a failed or canceled build.
        // RestoreProjectRunInBackground sets a session flag that lets the next ReconcileRunInBackground re-apply the override then.
#if UNITY_6000_3_OR_NEWER
        public void OnPreprocessBuild(BuildCallbackContext ctx) => PipelineServerStartup.RestoreProjectRunInBackground();
#else
        public void OnPreprocessBuild(BuildReport report) => PipelineServerStartup.RestoreProjectRunInBackground();
#endif

        public void OnPostprocessBuild(BuildReport report)
        {
            // Reconcile before clearing the flag: the flag tells it the false live value was the build's doing.
            PipelineServerStartup.ReconcileRunInBackground(playing: false);
            SessionState.SetBool(PipelineServerStartup.RunInBackgroundTemporarilyRestoredKey, false);
        }
    }
}
