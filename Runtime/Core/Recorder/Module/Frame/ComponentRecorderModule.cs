using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core.Object;
using PLUME.Core.Object.SafeRef;
using PLUME.Sample.ProtoBurst.Unity;
using UnityEngine;

namespace PLUME.Core.Recorder.Module.Frame
{
    public abstract class
        ComponentRecorderModule<TC, TD> : ObjectRecorderModule<ComponentIdentifier, IComponentSafeRef<TC>, TD>
        where TC : Component where TD : IFrameData
    {
        protected IReadOnlyList<IComponentSafeRef<TC>> RecordedComponents => RecordedObjects;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<UnityEngine.Object, bool>(
                h => ObjectHooks.OnBeforeDestroyed += h.Invoke, h => ObjectHooks.OnBeforeDestroyed -= h.Invoke,
                (obj, _) => OnBeforeDestroyed(obj, ctx));
            Subscribe<GameObject, Component>(
                h => GameObjectHooks.OnComponentAdded += h.Invoke, h => GameObjectHooks.OnComponentAdded -= h.Invoke,
                (go, component) => OnComponentAdded(go, component, ctx));
        }

        private void OnComponentAdded(GameObject go, Component component, RecorderContext ctx)
        {
            if (component is not TC c)
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(c);

            if (IsRecordingObject(objSafeRef))
                return;

            StartRecordingObject(objSafeRef, true, ctx);
        }

        private void OnBeforeDestroyed(UnityEngine.Object obj, RecorderContext ctx)
        {
            if (obj is TC c && TryGetRecorded(c, ctx, out var objSafeRef))
                StopRecordingObject(objSafeRef, true, ctx);
        }

        /// <summary>For event handlers: whether this module records the component, and its safe ref.</summary>
        protected bool TryGetRecorded(TC component, RecorderContext ctx, out IComponentSafeRef<TC> objSafeRef)
        {
            objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component);
            return IsRecordingObject(objSafeRef);
        }
    }
}