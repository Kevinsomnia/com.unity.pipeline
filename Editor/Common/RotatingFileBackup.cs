using System.IO;

namespace Unity.Pipeline
{
    /// <summary>
    /// Swaps an active log file for a backup: the one rotation step that does not depend on the log's format or trigger.
    /// </summary>
    static class RotatingFileBackup
    {
        /// <summary>
        /// Move <paramref name="activePath"/> to <paramref name="backupPath"/>, replacing any prior
        /// backup, so the active path is free for a fresh file. No-op when there is no active file.
        /// Callers are responsible for their own locking around this — it performs no synchronization
        /// itself.
        /// </summary>
        public static void RotateToBackup(string activePath, string backupPath)
        {
            if (!File.Exists(activePath))
                return;

            if (File.Exists(backupPath))
                File.Delete(backupPath);
            File.Move(activePath, backupPath);
        }
    }
}
