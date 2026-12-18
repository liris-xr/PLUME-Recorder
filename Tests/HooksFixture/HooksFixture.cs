using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Tests.HooksFixture
{
    /// <summary>
    /// Calls hooked Unity APIs from a runtime assembly that does not reference the recorder, in the C# shapes the
    /// hooks post-processor must handle (lambdas, local functions, iterators, async state machines, generics, nested
    /// types). Each call creates exactly one GameObject.
    /// </summary>
    public static class HooksFixture
    {
        public const int CreatedGameObjectsCount = 9;

        public static List<GameObject> CreateGameObjects()
        {
            var created = new List<GameObject> { new GameObject("ctor"), GameObject.CreatePrimitive(PrimitiveType.Cube) };

            var original = created[0];
            created.Add(Object.Instantiate(original));
            created.Add(InstantiateGeneric(original));

            Func<GameObject> lambda = () => new GameObject("lambda");
            created.Add(lambda());
            created.Add(Local());
            GameObject Local() => new GameObject("local");

            var iterator = Iterator();
            while (iterator.MoveNext())
                created.Add((GameObject)iterator.Current);

            created.Add(CreateAsync().GetAwaiter().GetResult());
            created.Add(new Nested().Create());
            return created;
        }

        /// <summary>Instantiates the renderer's material, then sets two of its properties.</summary>
        public static Material ChangeMaterial(Renderer renderer)
        {
            renderer.material.color = Color.red;
            renderer.material.SetFloat("_Glossiness", 0.5f);
            return renderer.sharedMaterial;
        }

        public static void SetSpriteColor(SpriteRenderer sprite, Color color) => sprite.color = color;

        public static void SetLODs(LODGroup group, LOD[] lods) => group.SetLODs(lods);

        public static void SetAnimatorTrigger(Animator animator, string name) => animator.SetTrigger(name);

        public static void SetListenerVolume(float volume) => AudioListener.volume = volume;

        public static void SetAudioSourceTime(AudioSource source, float time) => source.time = time;

        public static void AddAnimator(GameObject go) => go.AddComponent<Animator>();

        public static void CombineStaticBatch(GameObject root) => StaticBatchingUtility.Combine(root);

        public static void SetShadowCastingMode(Renderer renderer, UnityEngine.Rendering.ShadowCastingMode mode) =>
            renderer.shadowCastingMode = mode;

        public static void SetSharedMaterial(Renderer renderer, Material material) =>
            renderer.sharedMaterial = material;

#if PHYSICS_ENABLED
        public static void SetSize(BoxCollider collider, Vector3 size) => collider.size = size;

        public static void SetTrigger(Collider collider, bool isTrigger) => collider.isTrigger = isTrigger;
#endif

        /// <summary>Animates the renderers' material instances, as an application changing colors every frame.</summary>
        public static void AnimateMaterials(Renderer[] renderers, float time)
        {
            for (var i = 0; i < renderers.Length; i++)
            {
                var material = renderers[i].material;
                material.color = Color.HSVToRGB((time + i * 0.01f) % 1f, 1f, 1f);
                material.SetFloat("_Glossiness", time % 1f);
            }
        }

        /// <summary>Animates the renderers' colors through property blocks, as XR Interaction Toolkit affordances.</summary>
        public static void AnimatePropertyBlocks(Renderer[] renderers, MaterialPropertyBlock block, float time)
        {
            for (var i = 0; i < renderers.Length; i++)
            {
                block.SetColor("_Color", Color.HSVToRGB((time + i * 0.01f) % 1f, 1f, 1f));
                renderers[i].SetPropertyBlock(block);
            }
        }

#if PLUME_INSTANTIATE_PARAMETERS
        /// <summary>Instantiates <paramref name="original"/> once with each of the scene and parameters overloads.</summary>
        public static List<GameObject> InstantiateWithParameters(GameObject original, Scene scene)
        {
            var parameters = new InstantiateParameters { scene = scene };
            return new List<GameObject>
            {
                (GameObject)Object.Instantiate((Object)original, scene),
                Object.Instantiate(original, parameters),
                Object.Instantiate(original, Vector3.one, Quaternion.identity, parameters)
            };
        }

        /// <summary>
        /// Instantiates <paramref name="original"/> asynchronously with parameters, which takes a cancellation token on
        /// Unity 6.
        /// </summary>
        public static AsyncInstantiateOperation<GameObject> InstantiateAsyncWithParameters(GameObject original,
            Scene scene) => Object.InstantiateAsync(original, 2, new InstantiateParameters { scene = scene });
#endif

#if PLUME_INSTANTIATE_ASYNC
        public static AsyncInstantiateOperation<GameObject> InstantiateAsync(GameObject original, int count) =>
            Object.InstantiateAsync(original, count);
#endif

#if PLUME_INSTANTIATE_ASYNC_CANCELLATION
        public static AsyncInstantiateOperation<GameObject> InstantiateAsyncCancellable(GameObject original,
            Transform parent) =>
            Object.InstantiateAsync(original, 2, parent, Vector3.zero, Quaternion.identity, CancellationToken.None);
#endif

        public static void MoveToScene(GameObject go, Scene scene) => SceneManager.MoveGameObjectToScene(go, scene);

        public static void KeepAcrossScenes(Object obj) => Object.DontDestroyOnLoad(obj);

        public static void SetParent(Transform t, Transform parent) => t.SetParent(parent);

        public static void AddComponents(GameObject go)
        {
            go.AddComponent<BoxCollider>();
            go.AddComponent(typeof(SphereCollider));
        }

        public static GameObject CreateEmpty() => new GameObject();

        public static Mesh CreateMesh(Vector3[] vertices)
        {
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            return mesh;
        }

        public static void SetVerticesFromNativeArray(Mesh mesh, Vector3[] vertices)
        {
            using var array = new Unity.Collections.NativeArray<Vector3>(vertices, Unity.Collections.Allocator.Temp);
            mesh.SetVertices(array);
        }

        public static void RemoveAllListeners(UnityEngine.Events.UnityEventBase unityEvent) =>
            unityEvent.RemoveAllListeners();

        public static void CopyCamera(Camera camera, Camera other) => camera.CopyFrom(other);

        public static void RecalculateBounds(LODGroup group) => group.RecalculateBounds();

        public static T InstantiateComponent<T>(T original) where T : Component => Object.Instantiate(original);

        public static void SetActiveThroughMethodGroup(GameObject go, bool value)
        {
            Action<bool> setActive = go.SetActive;
            setActive(value);
        }

        public static void DestroyThroughMethodGroup(Object obj)
        {
            Action<Object> destroy = Object.DestroyImmediate;
            destroy(obj);
        }

        private static readonly MethodInfo SetActive = typeof(GameObject).GetMethod(nameof(GameObject.SetActive));

        public static void SetActiveThroughCreateDelegate(GameObject go, bool value) =>
            ((Action<GameObject, bool>)SetActive.CreateDelegate(typeof(Action<GameObject, bool>)))(go, value);

        public static void SetActiveThroughBoundDelegate(GameObject go, bool value) =>
            ((Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), go, SetActive))(value);

        public static void SetActiveThroughInvoke(GameObject go, bool value) => SetActive.Invoke(go, new object[] { value });

        public static void SetActiveThroughExpression(GameObject go, bool value)
        {
            var target = Expression.Parameter(typeof(GameObject));
            var argument = Expression.Parameter(typeof(bool));
            Expression.Lambda<Action<GameObject, bool>>(Expression.Call(target, SetActive, argument), target, argument)
                .Compile()(go, value);
        }

        // Reflection calls are redirected to hooks: methods without a runtime handle must still be invoked.
        public static object InvokeDynamicMethod()
        {
            var method = new System.Reflection.Emit.DynamicMethod("Answer", typeof(int), Type.EmptyTypes);
            var il = method.GetILGenerator();
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4, 42);
            il.Emit(System.Reflection.Emit.OpCodes.Ret);
            return method.Invoke(null, null);
        }

        private static T InstantiateGeneric<T>(T original) where T : Object => Object.Instantiate(original);

        private static IEnumerator Iterator()
        {
            yield return new GameObject("iterator");
        }

        private static async Task<GameObject> CreateAsync()
        {
            await Task.CompletedTask;
            return new GameObject("async");
        }

        private sealed class Nested
        {
            public GameObject Create() => new GameObject("nested");
        }
    }
}
