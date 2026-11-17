using UnityEngine;

namespace Unity.Pipeline.Editor.Commands.Capture
{
    /// <summary>The Game view's size in pixels, which Screen reports only while the Game view is the current GUI view.</summary>
    static class ScreenSpace
    {
        private static readonly System.Reflection.MethodInfo s_MainPlayModeViewTargetSize = System.Type.GetType("UnityEditor.PlayModeView,UnityEditor")
            ?.GetMethod("GetMainPlayModeViewTargetSize", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        /// <summary>The size of the Game view's render target, in pixels.</summary>
        internal static Vector2Int Size
        {
            get
            {
                var w = Screen.width;
                var h = Screen.height;
                try
                {
                    if (s_MainPlayModeViewTargetSize?.Invoke(null, null) is Vector2 size && size.x >= 1f && size.y >= 1f)
                    {
                        // Rounded away from zero, as the engine rounds a fractional size when it allocates the target.
                        w = (int)System.Math.Round(size.x, System.MidpointRounding.AwayFromZero);
                        h = (int)System.Math.Round(size.y, System.MidpointRounding.AwayFromZero);
                    }
                }
                catch (System.Exception)
                {
                    // The internal API changed: Screen is still right whenever the Game view is the current view.
                }
                return new Vector2Int(Mathf.Max(1, w), Mathf.Max(1, h));
            }
        }
    }
}
