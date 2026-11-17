using UnityEditor;
using UnityEngine;

namespace Unity.Pipeline.Editor
{
    /// <summary>
    /// Custom inspector for <see cref="EditorPipelineConfig"/>: shows live server status (accurate
    /// running check + actual port, read from the static owner) and offers Start/Stop/Restart
    /// buttons, alongside the editable configuration. Watchdog edits are pushed to a running server
    /// immediately; port/autoStart apply on the next start.
    ///
    /// Never reached by clicking an asset in the Project window (the config is never a saved asset)
    /// — hosted directly by <see cref="EditorPipelineSettingsProvider"/>'s Project Settings page
    /// instead, via Editor.CreateEditor, which works fine on an in-memory instance. That page owns
    /// persisting the edits; this inspector only pushes them to the live server.
    /// </summary>
    [CustomEditor(typeof(EditorPipelineConfig))]
    class EditorPipelineConfigEditor : UnityEditor.Editor
    {
        // Repaint() from inside OnInspectorGUI re-triggers OnInspectorGUI on the next editor tick, so
        // a running server redrew this IMGUI-heavy inspector every frame (several ms) while merely
        // visible. Repaint from EditorApplication.update at a low rate instead.
        private const double StatusRepaintInterval = 0.25;
        private double m_NextStatusRepaint;

        internal const string HttpEnabledLabel = "Enable";
        internal const string LogCommandsLabel = "Log commands";
        internal const string RunInBackgroundLabel = "Ensure editor runs in background in PlayMode";

        // EditorGUI's indent per indentLevel, which it doesn't expose.
        private const float IndentPerLevel = 15f;

        private void OnEnable()
        {
            EditorApplication.update += ThrottledStatusRepaint;
        }

        private void OnDisable()
        {
            EditorApplication.update -= ThrottledStatusRepaint;
        }

        private void ThrottledStatusRepaint()
        {
            var config = target as EditorPipelineConfig;
            if (config == null || !config.IsServerRunning)
                return;

            double now = EditorApplication.timeSinceStartup;
            if (now < m_NextStatusRepaint)
                return;
            m_NextStatusRepaint = now + StatusRepaintInterval;
            Repaint();
        }

        /// <summary>Draw the default inspector plus live server status and Start/Stop/Restart controls.</summary>
        public override void OnInspectorGUI()
        {
            var config = (EditorPipelineConfig)target;

            var previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = LabelWidth(serializedObject, EditorStyles.label);

            EditorGUI.BeginChangeCheck();
            DrawConfigFields();
            if (EditorGUI.EndChangeCheck())
            {
                // The watchdog and command logging apply without a
                // restart. One shared helper owns that mapping, so this path and the settings page's
                // external-change reload cannot drift apart.
                PipelineServerStartup.ApplyLiveSettings(config);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Running", config.IsServerRunning);
                EditorGUILayout.IntField("Actual Port", config.ActualPort);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(config.IsServerRunning))
                {
                    if (GUILayout.Button("Start"))
                        config.StartServer();
                }
                using (new EditorGUI.DisabledScope(!config.IsServerRunning))
                {
                    if (GUILayout.Button("Stop"))
                        config.StopServer();
                }
                if (GUILayout.Button("Restart"))
                    config.RestartServer();
            }

            // Live status is kept current by ThrottledStatusRepaint — never Repaint() from here.

            EditorGUIUtility.labelWidth = previousLabelWidth;
        }

        /// <summary>
        /// The width of the label column on this page: wide enough for its longest field label.
        /// The Project Settings window's default column is fixed and doesn't grow with the window,
        /// so a longer label would be clipped.
        /// </summary>
        /// <param name="serializedConfig">The config this page draws.</param>
        /// <param name="labelStyle">The style the labels are drawn with. A parameter because
        /// EditorStyles is null outside a GUI pass after a domain reload.</param>
        /// <returns>The label width, in points.</returns>
        internal static float LabelWidth(SerializedObject serializedConfig, GUIStyle labelStyle)
        {
            var widest = 0f;
            void Fit(string label, float indent) =>
                widest = Mathf.Max(widest, indent + labelStyle.CalcSize(new GUIContent(label)).x);

            var property = serializedConfig.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                Fit(property.displayName,
                    System.Array.IndexOf(HttpServiceFields, property.propertyPath) >= 0 ? IndentPerLevel : 0f);
            }

            Fit(HttpEnabledLabel, IndentPerLevel);
            Fit(LogCommandsLabel, 0f);
            Fit(RunInBackgroundLabel, 0f);

            // Keeps the field off the last character.
            return widest + 8f;
        }

        /// <summary>
        /// Draw every visible serialized field, the way DrawDefaultInspector would — so a field
        /// added later shows up without touching this method — minus the disabled "Script" row,
        /// which suits an asset inspector but is noise on a Project Settings page.
        /// </summary>
        private void DrawConfigFields()
        {
            serializedObject.Update();

            DrawHttpServiceSection();

            var property = serializedObject.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath == "m_Script" || property.propertyPath == "m_RunInBackgroundInPlayMode"
                    || property.propertyPath == "m_LogRequestsResponses"
                    || System.Array.IndexOf(HttpServiceFields, property.propertyPath) >= 0)
                    continue;
                EditorGUILayout.PropertyField(property, true);
            }

            var logCommands = serializedObject.FindProperty("m_LogRequestsResponses");
            EditorGUILayout.PropertyField(logCommands, new GUIContent(LogCommandsLabel, logCommands.tooltip));

            // Drawn explicitly, with its own GUIContent, rather than left to the loop above: the
            // field's name would nicify to "Run In Background In Play Mode", but the reviewed
            // setting name is "Ensure editor runs in background in PlayMode" — [InspectorName] only
            // retitles enum values, not fields.
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty("m_RunInBackgroundInPlayMode"),
                new GUIContent(RunInBackgroundLabel,
                    "Forces the project's Run In Background Player Setting on while the Editor is " +
                    "in Play mode, and restores it once back in Edit mode. A build always uses the " +
                    "project's own value — this setting never changes what ships."));

            // WithoutUndo on purpose: only the settings page's in-memory instance reaches here, and
            // Unity files an undo record for a non-persistent object under the active scene.
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The "HTTP Service" foldout: whether the HTTP API is served, plus every setting that only
        /// affects it. Fold state is per session, like Unity's own Project Settings foldouts.
        /// </summary>
        private void DrawHttpServiceSection()
        {
            bool expanded = EditorGUILayout.Foldout(SessionState.GetBool(HttpServiceFoldoutKey, true),
                "HTTP Service", toggleOnLabelClick: true);
            SessionState.SetBool(HttpServiceFoldoutKey, expanded);
            if (!expanded)
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                var enabled = serializedObject.FindProperty("m_HttpEnabled");
                EditorGUILayout.PropertyField(enabled, new GUIContent(HttpEnabledLabel, enabled.tooltip));
                using (new EditorGUI.DisabledScope(!enabled.boolValue))
                {
                    // Skip m_HttpEnabled, drawn above with its own label.
                    for (int i = 1; i < HttpServiceFields.Length; i++)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty(HttpServiceFields[i]));
                }
            }
        }

        private const string HttpServiceFoldoutKey = "Unity.Pipeline.EditorSettings.HttpServiceFoldout";

        /// <summary>
        /// The fields drawn in the "HTTP Service" foldout, in display order, and left out of the
        /// generic field loop. m_HttpEnabled must stay first.
        /// </summary>
        internal static readonly string[] HttpServiceFields =
        {
            "m_HttpEnabled",
            "m_Port",
            "m_AllowBrowserClients",
            "m_WatchdogEnabled",
            "m_WatchdogIntervalSeconds",
        };
    }
}
