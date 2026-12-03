using System;
using System.Linq;
using System.Threading;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace PLUME.Base.Hooks
{
    [Preserve]
    public class ObjectHooks : IRegisterHooksCallback
    {
        public delegate void OnNameChangedDelegate(Object obj, string name);

        public delegate void OnBeforeDestroyDelegate(Object obj, bool immediate);

        public delegate void OnDontDestroyOnLoadDelegate(Object obj);

        public delegate void OnInstantiatedDelegate(Object original, Object instance);

        public static event OnNameChangedDelegate OnNameChanged = delegate { };
        public static event OnBeforeDestroyDelegate OnBeforeDestroyed = delegate { };
        public static event OnDontDestroyOnLoadDelegate OnDontDestroyOnLoad = delegate { };
        public static event OnInstantiatedDelegate OnInstantiated = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(SetNamePropertyAndNotify)),
                typeof(Object).GetProperty(nameof(Object.name))?.GetSetMethod()
            );

            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(DestroyAndNotify), new[] { typeof(Object) }),
                typeof(Object).GetMethod(nameof(Object.Destroy), new[] { typeof(Object) })
            );

            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(DestroyAndNotify), new[] { typeof(Object), typeof(float) }),
                typeof(Object).GetMethod(nameof(Object.Destroy), new[] { typeof(Object), typeof(float) })
            );

            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(DestroyImmediateAndNotify), new[] { typeof(Object) }),
                typeof(Object).GetMethod(nameof(Object.DestroyImmediate), new[] { typeof(Object) })
            );

            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(DestroyImmediateAndNotify),
                    new[] { typeof(Object), typeof(bool) }),
                typeof(Object).GetMethod(nameof(Object.DestroyImmediate), new[] { typeof(Object), typeof(bool) })
            );

            hooksRegistry.RegisterHook(
                typeof(ObjectHooks).GetMethod(nameof(DontDestroyOnLoadAndNotify), new[] { typeof(Object) }),
                typeof(Object).GetMethod(nameof(Object.DontDestroyOnLoad), new[] { typeof(Object) })
            );

            hooksRegistry.RegisterOverloadHooks(typeof(ObjectHooks), nameof(InstantiateAndNotify), typeof(Object),
                nameof(Object.Instantiate));
#if PLUME_INSTANTIATE_ASYNC
            hooksRegistry.RegisterOverloadHooks(typeof(ObjectHooks), nameof(InstantiateAsyncAndNotify), typeof(Object),
                nameof(Object.InstantiateAsync));
#endif
        }

        internal static void NotifyNameChanged(Object obj, string name)
        {
            try
            {
                OnNameChanged(obj, name);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ObjectHooks)}.{nameof(OnNameChanged)}",
                    "Failed to record an object name change. The application is not affected.", e);
            }
        }

        private static void NotifyDontDestroyOnLoad(Object obj)
        {
            try
            {
                OnDontDestroyOnLoad(obj);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ObjectHooks)}.{nameof(OnDontDestroyOnLoad)}",
                    "Failed to record a DontDestroyOnLoad call. The application is not affected.", e);
            }
        }

        private static void NotifyBeforeDestroyed(Object obj, bool immediate)
        {
            try
            {
                OnBeforeDestroyed(obj, immediate);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ObjectHooks)}.{nameof(OnBeforeDestroyed)}",
                    "Failed to record a destroyed object. The application is not affected.", e);
            }
        }

        private static void NotifyHierarchyBeforeDestroyed(Object obj, bool immediate)
        {
            // A null or already destroyed object has nothing left to record, and enumerating it would throw.
            if (obj == null)
                return;

            if (obj is GameObject go)
            {
                using var _ = ListPool<Component>.Get(out var tmpComponents);
                go.GetComponentsInChildren(true, tmpComponents);

                // Notified one by one, so that a failure for one component does not skip the others. Child GameObjects
                // are destroyed with it.
                foreach (var component in tmpComponents)
                {
                    NotifyBeforeDestroyed(component, immediate);
                    if (component is Transform t && t.gameObject != go)
                        NotifyBeforeDestroyed(t.gameObject, immediate);
                }
            }

            NotifyBeforeDestroyed(obj, immediate);
        }

        public static void DontDestroyOnLoadAndNotify(Object obj)
        {
            // A destroyed object goes to the else branch, so that Unity's own call raises the error instead of reading
            // its scene. A component keeps its whole GameObject.
            var go = obj switch { GameObject g => g, Component c => c.gameObject, _ => null };
            if (go != null)
            {
                var oldScene = go.scene;
                Object.DontDestroyOnLoad(obj);
                var scene = go.scene;
                SceneManagerHooks.NotifyGameObjectMovedToScene(go, oldScene, scene);
            }
            else
            {
                Object.DontDestroyOnLoad(obj);
            }

            NotifyDontDestroyOnLoad(obj);
        }

        public static void SetNamePropertyAndNotify(Object obj, string name)
        {
            // A null or destroyed object is left to the user's call, so that Unity raises its own exception.
            if (obj == null)
            {
                obj.name = name;
                return;
            }

            var previousName = obj.name;
            obj.name = name;
            if (name != previousName)
                NotifyNameChanged(obj, name);
        }

        public static void DestroyAndNotify(Object obj)
        {
            NotifyHierarchyBeforeDestroyed(obj, false);
            Object.Destroy(obj);
        }

        // A delayed destruction is recorded when it happens, which the destroyed objects sweeps find.
        public static void DestroyAndNotify(Object obj, float t)
        {
            if (t <= 0)
                NotifyHierarchyBeforeDestroyed(obj, false);
            Object.Destroy(obj, t);
        }

        public static void DestroyImmediateAndNotify(Object obj)
        {
            NotifyHierarchyBeforeDestroyed(obj, true);
            Object.DestroyImmediate(obj);
        }

        public static void DestroyImmediateAndNotify(Object obj, bool allowDestroyingAssets)
        {
            NotifyHierarchyBeforeDestroyed(obj, true);
            Object.DestroyImmediate(obj, allowDestroyingAssets);
        }

        internal static void NotifyInstantiated(Object obj)
        {
            // Instantiating a component instantiates its whole GameObject.
            var go = obj switch { GameObject g => g, Component c => c.gameObject, _ => null };
            if (go != null)
            {
                GameObjectHooks.NotifyCreated(go);

                using var _ = ListPool<Component>.Get(out var tmpComponents);
                go.GetComponentsInChildren(true, tmpComponents);

                foreach (var component in tmpComponents)
                {
                    if (component is Transform t)
                    {
                        GameObjectHooks.NotifyCreated(t.gameObject);
                    }

                    GameObjectHooks.NotifyComponentAdded(component.gameObject, component);
                }
            }
        }

        // The original is notified first, so that it is known when the instance's creation is recorded.
        private static void NotifyInstantiated(Object original, Object instance)
        {
            try
            {
                OnInstantiated(original, instance);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ObjectHooks)}.{nameof(OnInstantiated)}",
                    "Failed to record the original of an instantiated object. The application is not affected.", e);
            }

            NotifyInstantiated(instance);
        }

        public static Object InstantiateAndNotify(Object original)
        {
            var instance = Object.Instantiate(original);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static Object InstantiateAndNotify(Object original, Transform parent)
        {
            var instance = Object.Instantiate(original, parent);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static Object InstantiateAndNotify(Object original, Transform parent, bool instantiateInWorldSpace)
        {
            var instance = Object.Instantiate(original, parent, instantiateInWorldSpace);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static Object InstantiateAndNotify(Object original, Vector3 position, Quaternion rotation)
        {
            var instance = Object.Instantiate(original, position, rotation);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static Object InstantiateAndNotify(Object original, Vector3 position, Quaternion rotation,
            Transform parent)
        {
            var instance = Object.Instantiate(original, position, rotation, parent);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original) where T : Object
        {
            var instance = Object.Instantiate(original);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original, Transform parent) where T : Object
        {
            var instance = Object.Instantiate(original, parent);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original, Transform parent, bool instantiateInWorldSpace)
            where T : Object
        {
            var instance = Object.Instantiate(original, parent, instantiateInWorldSpace);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original, Vector3 position, Quaternion rotation) where T : Object
        {
            var instance = Object.Instantiate(original, position, rotation);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original, Vector3 position, Quaternion rotation, Transform parent)
            where T : Object
        {
            var instance = Object.Instantiate(original, position, rotation, parent);
            NotifyInstantiated(original, instance);
            return instance;
        }

#if PLUME_INSTANTIATE_ASYNC
        // Overloads of Unity 2022.3.62 and Unity 6 (PLUME_INSTANTIATE_ASYNC): earlier 2022.3 versions only have some
        // of them. InstantiateParameters came with Unity 6000.0.33 (PLUME_INSTANTIATE_PARAMETERS), and Unity 6 takes a
        // CancellationToken in some InstantiateAsync overloads (PLUME_INSTANTIATE_ASYNC_CANCELLATION), the ones with
        // parameters included.

        public static Object InstantiateAndNotify(Object original, Scene scene)
        {
            var instance = Object.Instantiate(original, scene);
            NotifyInstantiated(original, instance);
            return instance;
        }

#if PLUME_INSTANTIATE_PARAMETERS
        public static T InstantiateAndNotify<T>(T original, InstantiateParameters parameters) where T : Object
        {
            var instance = Object.Instantiate(original, parameters);
            NotifyInstantiated(original, instance);
            return instance;
        }

        public static T InstantiateAndNotify<T>(T original, Vector3 position, Quaternion rotation,
            InstantiateParameters parameters) where T : Object
        {
            var instance = Object.Instantiate(original, position, rotation, parameters);
            NotifyInstantiated(original, instance);
            return instance;
        }
#endif

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, Transform parent)
            where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, parent));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, Vector3 position,
            Quaternion rotation) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, position, rotation));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, Transform parent,
            Vector3 position, Quaternion rotation) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, parent, position, rotation));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count)
            where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Transform parent) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, parent));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Vector3 position, Quaternion rotation) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, position, rotation));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, positions, rotations));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Transform parent, Vector3 position, Quaternion rotation) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, parent, position, rotation));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Transform parent, ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, parent, positions, rotations));

#if PLUME_INSTANTIATE_ASYNC_CANCELLATION
        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Transform parent, Vector3 position, Quaternion rotation, CancellationToken cancellationToken)
            where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, count, parent, position, rotation, cancellationToken));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Transform parent, ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations,
            CancellationToken cancellationToken) where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, count, parent, positions, rotations, cancellationToken));
#endif

#if PLUME_INSTANTIATE_PARAMETERS && PLUME_INSTANTIATE_ASYNC_CANCELLATION
        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original,
            InstantiateParameters parameters, CancellationToken cancellationToken) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, parameters, cancellationToken));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            InstantiateParameters parameters, CancellationToken cancellationToken) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, parameters, cancellationToken));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, Vector3 position,
            Quaternion rotation, InstantiateParameters parameters, CancellationToken cancellationToken)
            where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, position, rotation, parameters, cancellationToken));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Vector3 position, Quaternion rotation, InstantiateParameters parameters,
            CancellationToken cancellationToken) where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, count, position, rotation, parameters, cancellationToken));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations, InstantiateParameters parameters,
            CancellationToken cancellationToken) where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, count, positions, rotations, parameters, cancellationToken));
#elif PLUME_INSTANTIATE_PARAMETERS
        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original,
            InstantiateParameters parameters) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, parameters));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            InstantiateParameters parameters) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, parameters));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, Vector3 position,
            Quaternion rotation, InstantiateParameters parameters) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, position, rotation, parameters));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            Vector3 position, Quaternion rotation, InstantiateParameters parameters) where T : Object =>
            NotifyWhenInstantiated(original, Object.InstantiateAsync(original, count, position, rotation, parameters));

        public static AsyncInstantiateOperation<T> InstantiateAsyncAndNotify<T>(T original, int count,
            ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations, InstantiateParameters parameters)
            where T : Object =>
            NotifyWhenInstantiated(original,
                Object.InstantiateAsync(original, count, positions, rotations, parameters));
#endif

        // The instances exist once the operation completes, over the next frames. A handler added after completion
        // is called right away.
        private static AsyncInstantiateOperation<T> NotifyWhenInstantiated<T>(T original,
            AsyncInstantiateOperation<T> operation) where T : Object
        {
            operation.completed += _ =>
            {
                if (operation.Result == null)
                    return;

                foreach (var instance in operation.Result)
                {
                    if (instance != null)
                        NotifyInstantiated(original, instance);
                }
            };
            return operation;
        }
#endif
    }
}