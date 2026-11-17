using Newtonsoft.Json;
using Unity.Pipeline.Models;

namespace Unity.Pipeline.Editor.Commands.GameObjects
{
    /// <summary>
    /// One GameObject in a children or siblings listing.
    /// It extends <see cref="AuthoringResult"/> so a row can be passed straight back as an <see cref="ObjectRef"/>.
    /// </summary>
    sealed class TransformNodeResult : AuthoringResult
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        /// <summary>Position among its siblings, which is what <c>gameobject set_sibling_index</c> takes.</summary>
        [JsonProperty("siblingIndex")]
        public int SiblingIndex { get; set; }

        /// <summary>The GameObject's own active flag, not its resolved state in the hierarchy.</summary>
        [JsonProperty("activeSelf")]
        public bool ActiveSelf { get; set; }

        [JsonProperty("childCount")]
        public int ChildCount { get; set; }
    }

    /// <summary>A transform in both spaces, since a caller reading one usually needs to know where the local values landed.</summary>
    sealed class TransformStateResult
    {
        [JsonProperty("target")]
        public AuthoringResult Target { get; set; }

        /// <summary>Null for a scene root.</summary>
        [JsonProperty("parent")]
        public AuthoringResult Parent { get; set; }

        [JsonProperty("siblingIndex")]
        public int SiblingIndex { get; set; }

        [JsonProperty("childCount")]
        public int ChildCount { get; set; }

        [JsonProperty("localPosition")]
        public float[] LocalPosition { get; set; }

        /// <summary>Euler angles in degrees, as <c>gameobject set_transform</c> takes them.</summary>
        [JsonProperty("localRotation")]
        public float[] LocalRotation { get; set; }

        [JsonProperty("localScale")]
        public float[] LocalScale { get; set; }

        [JsonProperty("position")]
        public float[] Position { get; set; }

        /// <summary>Euler angles in degrees.</summary>
        [JsonProperty("rotation")]
        public float[] Rotation { get; set; }

        /// <summary>Read-only in Unity, and meaningless under a skewed parent, so reported but not settable.</summary>
        [JsonProperty("lossyScale")]
        public float[] LossyScale { get; set; }
    }
}
