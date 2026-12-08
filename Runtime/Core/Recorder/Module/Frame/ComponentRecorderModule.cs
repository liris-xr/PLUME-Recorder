using System;
using System.Collections.Generic;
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

        internal override Type ObjectType => typeof(TC);

        /// <summary>For event handlers: whether this module records the component, and its safe ref.</summary>
        protected bool TryGetRecorded(TC component, RecorderContext ctx, out IComponentSafeRef<TC> objSafeRef)
        {
            objSafeRef = ctx.IsRecordingWith(this) ? ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component) : null;
            return objSafeRef != null && IsRecordingObject(objSafeRef);
        }
    }
}