using UnityEngine.SceneManagement;

namespace PLUME.Core.Object.SafeRef
{
    /// <summary>A loaded instance of a scene: a scene reloaded, or loaded twice, is another instance.</summary>
    public class SceneSafeRef : IIdentifierPayloadCache<PLUME.Sample.Unity.SceneIdentifier>
    {
        public static readonly SceneSafeRef Null = new(default, Guid.Null, "");

        public Scene Scene { get; }

        /// <summary>The scene asset's GUID, the same for each of its instances.</summary>
        public Guid Guid { get; }

        public string Path { get; }

        public bool IsNull => ReferenceEquals(this, Null);

        private PLUME.Sample.Unity.SceneIdentifier _payload;

        PLUME.Sample.Unity.SceneIdentifier IIdentifierPayloadCache<PLUME.Sample.Unity.SceneIdentifier>.Payload
        {
            get => _payload;
            set => _payload = value;
        }

        object IIdentifierPayloadCache<PLUME.Sample.Unity.SceneIdentifier>.Owner { get; set; }

        internal SceneSafeRef(Scene scene, Guid guid, string path)
        {
            Scene = scene;
            Guid = guid;
            Path = path;
        }

        public bool Equals(SceneSafeRef other) => other != null && Scene.handle == other.Scene.handle;

        public override bool Equals(object obj) => obj is SceneSafeRef other && Equals(other);

        public override int GetHashCode() => Scene.handle;
    }
}
