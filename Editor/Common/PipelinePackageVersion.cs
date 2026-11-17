namespace Unity.Pipeline
{
    /// <summary>
    /// The version of the com.unity.pipeline package this code ships in, as /api/commands reports it.
    /// </summary>
    internal static class PipelinePackageVersion
    {
        private static string s_Version;

        /// <summary>
        /// The package version, or null when the Package Manager cannot resolve it.
        /// Read it from the main thread the first time, since the Package Manager is main-thread-only; the value is cached afterwards.
        /// </summary>
        public static string Current => s_Version ??=
            UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PipelinePackageVersion).Assembly)?.version;
    }
}
