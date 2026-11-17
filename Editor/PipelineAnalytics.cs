using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.Analytics;
#if UNITY_6000_5_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace Unity.Pipeline.Editor
{
    /// <summary>
    /// Reports pipeline usage to Unity's editor analytics: one session-start event on the first
    /// command a client executes, one event per command executed after that, and one session-stop
    /// event when the Editor quits.
    ///
    /// Everything here is main-thread only — SendAnalytic, SessionState and the editor state the
    /// events describe all require it. Commands finish on the background HTTP thread, so
    /// <see cref="EditorPipelineServer"/> posts each one to the server dispatcher, which runs it
    /// here on the next main-thread pump.
    ///
    /// A session spans a Unity PROCESS, not a domain: the latch lives in SessionState, which
    /// survives domain reloads and dies with the editor, so a recompile does not start a new
    /// session.
    /// </summary>
#if UNITY_6000_5_OR_NEWER
    [NoAutoStaticsCleanup]
#endif
    internal static class PipelineAnalytics
    {
        private const string VendorKey = "unity.pipeline";

        private const string SessionStartedEventName = "Pipeline_SessionStarted";
        private const string CommandExecutedEventName = "Pipeline_CommandExecuted";
        private const string SessionStoppedEventName = "Pipeline_SessionStopped";

        // A session emits at most one start and one stop; commands are the volume, and an
        // agent-driven session issues them continuously.
        private const int SessionEventsPerHour = 10;
        private const int CommandEventsPerHour = 1000;
        private const int MaxElements = 1000;

        private const string SessionStartedKey = "Unity.Pipeline.Analytics.SessionStarted";
        private const string SessionStartTicksKey = "Unity.Pipeline.Analytics.SessionStartTicks";

        /// <summary>
        /// Reported in place of a project-declared command's real name. A command name is text the
        /// project's own authors wrote, so it can name an unannounced feature or an internal system;
        /// none of that belongs in an event leaving the machine. Its tags are withheld for the same
        /// reason — nothing constrains a project to the documented taxonomy, so a tag can carry a
        /// project-chosen word exactly as a name can. Counting how much traffic is project-declared
        /// is the useful signal, and isUserDefinedCommand already carries it.
        /// </summary>
        private const string RedactedCommandName = "<customUserCommand>";

        /// <summary>
        /// The send call, indirected so tests can capture events instead of shipping them.
        /// </summary>
        internal static Action<IAnalytic> s_Send = analytic => EditorAnalytics.SendAnalytic(analytic);

        private const int RecentEventCapacity = 5;
        private static readonly Queue<SentEvent> s_RecentEvents = new Queue<SentEvent>();

        /// <summary>
        /// Whether sent events are kept for <see cref="RecentEvents"/>. Off until a client starts
        /// recording; a domain reload turns it off again.
        /// </summary>
        internal static bool IsRecording { get; set; }

        /// <summary>
        /// The last events the reporter handed to Unity's analytics while recording, newest last,
        /// whether or not the user's analytics settings then let them through. Held in memory, so a
        /// domain reload empties it.
        /// </summary>
        internal static IReadOnlyList<SentEvent> RecentEvents
        {
            get
            {
                lock (s_RecentEvents)
                    return s_RecentEvents.ToArray();
            }
        }

        /// <summary>One event the reporter sent: its name, when, and its payload.</summary>
        internal sealed class SentEvent
        {
            public SentEvent(string eventName, IAnalytic.IData data)
            {
                EventName = eventName;
                Time = DateTime.UtcNow.ToString("o");
                Data = data;
            }

            [JsonProperty("eventName")]
            public string EventName { get; }

            [JsonProperty("time")]
            public string Time { get; }

            [JsonProperty("data")]
            public IAnalytic.IData Data { get; }
        }

        internal static void ClearRecentEvents()
        {
            lock (s_RecentEvents)
                s_RecentEvents.Clear();
        }

        internal static void Send(string eventName, IAnalytic analytic)
        {
            try
            {
                if (IsRecording && analytic.TryGatherData(out var data, out _))
                {
                    lock (s_RecentEvents)
                    {
                        s_RecentEvents.Enqueue(new SentEvent(eventName, data));
                        while (s_RecentEvents.Count > RecentEventCapacity)
                            s_RecentEvents.Dequeue();
                    }
                }
            }
            finally
            {
                s_Send(analytic);
            }
        }

        /// <summary>
        /// The session latch as stored in SessionState: whether the start event has been sent this
        /// Unity process, and the UTC tick count it was sent at. Exposed so a fixture driving the
        /// reporter can save and restore the live latch.
        /// </summary>
        internal static (bool started, long startTicks) SessionLatch
        {
            get
            {
                var started = SessionState.GetBool(SessionStartedKey, false);
                long.TryParse(SessionState.GetString(SessionStartTicksKey, "0"), out var ticks);
                return (started, ticks);
            }
            set
            {
                SessionState.SetBool(SessionStartedKey, value.started);
                SessionState.SetString(SessionStartTicksKey, value.startTicks.ToString());
            }
        }

        /// <summary>
        /// Report one executed command, opening the session first if this is the first one. An
        /// info with no command is a request that was rejected before executing anything, which is
        /// not a command execution and is skipped. Main thread.
        /// </summary>
        internal static void RecordCommandExecuted(in CommandExecutionInfo info)
        {
            if (info.Command == null)
                return;

            try
            {
                EnsureSessionStarted();

                var command = info.Command;
                var userDefined = IsUserDefinedCommand(command.Package);
                Send(CommandExecutedEventName, new CommandExecutedAnalytic(new CommandExecutedData
                {
                    // Only a command that shipped with the package describes itself; a
                    // project-declared one reports the placeholder and no tags.
                    commandName = userDefined ? RedactedCommandName : command.FullName,
                    commandTags = userDefined ? Array.Empty<string>() : ToArray(command.Tags),
                    commandSuccess = info.Success,
                    commandDuration = info.DurationMs,
                    isUserDefinedCommand = userDefined,
                    commandId = info.CommandId,
                    clientSource = info.ClientSource ?? "",
                    clientName = info.ClientName ?? "",
                    caller = info.Caller ?? "",
                    skill = info.Skill ?? "",
                }));
            }
            catch (Exception ex)
            {
                // Reporting must never break request handling.
                PipelineLog.Warning($"Pipeline analytics failed to report a command: {ex.Message}");
            }
        }

        /// <summary>
        /// Send the session-stop event if this process ever opened a session, and close the latch so
        /// a second call is a no-op. Main thread.
        /// </summary>
        internal static void SendSessionStoppedIfStarted()
        {
            try
            {
                var (started, startTicks) = SessionLatch;
                if (!started)
                    return;

                SessionLatch = (false, 0);

                var elapsedMs = startTicks > 0
                    ? Math.Max(0, (DateTime.UtcNow.Ticks - startTicks) / TimeSpan.TicksPerMillisecond)
                    : 0;

                Send(SessionStoppedEventName, new SessionStoppedAnalytic(new SessionStoppedData
                {
                    sessionDuration = elapsedMs,
                }));
            }
            catch (Exception ex)
            {
                PipelineLog.Warning($"Pipeline analytics failed to report the session end: {ex.Message}");
            }
        }

        /// <summary>
        /// Send the session-start event once per Unity process, describing how this editor and its
        /// server were launched. The latch is set before sending, so a throwing send cannot make a
        /// later command try again.
        /// </summary>
        private static void EnsureSessionStarted()
        {
            if (SessionLatch.started)
                return;

            SessionLatch = (true, DateTime.UtcNow.Ticks);

            var server = PipelineServerStartup.Server;
            Send(SessionStartedEventName, new SessionStartedAnalytic(new SessionStartedData
            {
                batchmode = Application.isBatchMode,
                automated = EditorProcessInfo.IsAutomated(Environment.GetCommandLineArgs()),
                // Both fall back to what the server starts with when no settings are authored:
                // browser clients refused, port auto-assigned from the range.
                browserAllowed = server?.AllowSandboxedBrowserClients ?? false,
                dynamicPortAssignation = server?.PortAutoAssigned ?? true,
            }));
        }

        /// <summary>
        /// Whether a command came from the project rather than the package, judged by its declaring
        /// assembly. An unresolved assembly is not evidence of a project command, so it counts as
        /// shipped.
        /// </summary>
        internal static bool IsUserDefinedCommand(string package)
        {
            return !string.IsNullOrEmpty(package) && !CommandRegistry.IsPackageAssembly(package);
        }

        private static string[] ToArray(IReadOnlyList<string> tags)
        {
            if (tags == null)
                return Array.Empty<string>();

            var array = new string[tags.Count];
            for (var i = 0; i < tags.Count; i++)
                array[i] = tags[i];
            return array;
        }

        // The payload field names below ARE the registered event schema. Renaming one silently stops
        // that column being populated, so they keep the schema casing rather than C# casing.

        [Serializable]
        internal struct SessionStartedData : IAnalytic.IData
        {
            public bool batchmode;
            public bool automated;
            public bool browserAllowed;
            public bool dynamicPortAssignation;
        }

        [Serializable]
        internal struct CommandExecutedData : IAnalytic.IData
        {
            public string commandName;
            public string[] commandTags;
            public bool commandSuccess;
            public long commandDuration;
            public bool isUserDefinedCommand;
            public long commandId;
            public string clientSource;
            public string clientName;
            public string caller;
            public string skill;
        }

        [Serializable]
        internal struct SessionStoppedData : IAnalytic.IData
        {
            public long sessionDuration;
        }

        [AnalyticInfo(eventName: SessionStartedEventName, vendorKey: VendorKey,
            maxEventsPerHour: SessionEventsPerHour, maxNumberOfElements: MaxElements)]
        internal class SessionStartedAnalytic : IAnalytic
        {
            private readonly SessionStartedData m_Data;

            public SessionStartedAnalytic(SessionStartedData data) => m_Data = data;

            public bool TryGatherData(out IAnalytic.IData data, out Exception error)
            {
                data = m_Data;
                error = null;
                return true;
            }
        }

        [AnalyticInfo(eventName: CommandExecutedEventName, vendorKey: VendorKey,
            maxEventsPerHour: CommandEventsPerHour, maxNumberOfElements: MaxElements)]
        internal class CommandExecutedAnalytic : IAnalytic
        {
            private readonly CommandExecutedData m_Data;

            public CommandExecutedAnalytic(CommandExecutedData data) => m_Data = data;

            public bool TryGatherData(out IAnalytic.IData data, out Exception error)
            {
                data = m_Data;
                error = null;
                return true;
            }
        }

        [AnalyticInfo(eventName: SessionStoppedEventName, vendorKey: VendorKey,
            maxEventsPerHour: SessionEventsPerHour, maxNumberOfElements: MaxElements)]
        internal class SessionStoppedAnalytic : IAnalytic
        {
            private readonly SessionStoppedData m_Data;

            public SessionStoppedAnalytic(SessionStoppedData data) => m_Data = data;

            public bool TryGatherData(out IAnalytic.IData data, out Exception error)
            {
                data = m_Data;
                error = null;
                return true;
            }
        }
    }
}
