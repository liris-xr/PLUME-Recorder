using System.Collections.Generic;

namespace PLUME.Core.Recorder.Module.Frame
{
    public abstract class FrameDataRecorderModule<TFrameData> : IFrameDataRecorderModule where TFrameData : IFrameData
    {
        private readonly Dictionary<FrameInfo, TFrameData> _framesData = new(FrameInfoComparer.Instance);
        
        void IFrameDataRecorderModule.BeforeEnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            BeforeCollectFrameData(frameInfo, ctx);
        }
        
        void IFrameDataRecorderModule.EnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            if (frameInfo.IsKeyframe)
                OnKeyframe(ctx);

            var frameData = CollectFrameData(frameInfo, ctx);
            
            if(frameData == null)
                return;

            lock (_framesData)
            {
                _framesData.Add(frameInfo, frameData);
            }
        }
        
        void IFrameDataRecorderModule.AfterEnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            AfterCollectFrameData(frameInfo, ctx);
        }
        
        void IFrameDataRecorderModule.SerializeFrameData(FrameInfo frameInfo, FrameDataWriter frameDataWriter)
        {
            TFrameData frameData;

            lock (_framesData)
            {
                // Remove (not just read) the entry: it is added once per frame in EnqueueFrameData and
                // must be evicted after serialization, otherwise _framesData grows unbounded for the whole
                // recording (memory leak) and keeps referencing frame data already returned to its pool.
                if (!_framesData.TryGetValue(frameInfo, out frameData))
                {
                    return;
                }

                _framesData.Remove(frameInfo);
            }

            try
            {
                frameData.Serialize(frameDataWriter);
            }
            finally
            {
                frameData.Dispose();
            }
        }

        void IFrameDataRecorderModule.DisposePendingFrameData()
        {
            lock (_framesData)
            {
                foreach (var frameData in _framesData.Values)
                    frameData.Dispose();

                _framesData.Clear();
            }
        }
        
        protected abstract TFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx);

        /// <summary>
        /// Called before collecting a keyframe: the module records in it the full state it holds (e.g. the loaded
        /// scenes), as if everything was created in it.
        /// </summary>
        protected virtual void OnKeyframe(RecorderContext ctx)
        {
        }
        
        protected virtual void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
        }
        
        protected virtual void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
        }

        void IRecorderModule.Create(RecorderContext ctx)
        {
            OnCreate(ctx);
        }

        // The handlers of Subscribe, unsubscribed when the module is destroyed.
        private System.Action _unsubscribe;

        void IRecorderModule.Destroy(RecorderContext ctx)
        {
            try
            {
                OnDestroy(ctx);
            }
            finally
            {
                _unsubscribe?.Invoke();
                _unsubscribe = null;
            }
        }

        /// <summary>
        /// Subscribes a handler to a static event (e.g. a hook) until the module is destroyed: without domain reload,
        /// the modules of every previous play would otherwise still be called.
        /// </summary>
        /// <param name="add">Subscribes the handler, e.g. <c>h => ObjectHooks.OnBeforeDestroyed += h</c>.</param>
        /// <param name="remove">Unsubscribes it, e.g. <c>h => ObjectHooks.OnBeforeDestroyed -= h</c>.</param>
        protected void Subscribe<T>(System.Action<T> add, System.Action<T> remove, T handler) where T : System.Delegate
        {
            add(handler);
            _unsubscribe += () => remove(handler);
        }

        void IRecorderModule.Awake(RecorderContext ctx)
        {
            OnAwake(ctx);
        }

        void IRecorderModule.StartRecording(RecorderContext ctx)
        {
            OnStartRecording(ctx);
        }

        void IRecorderModule.StopRecording(RecorderContext ctx)
        {
            OnStopRecording(ctx);
        }
        
        void IFrameDataRecorderModule.EarlyUpdate(ulong deltaTime, RecorderContext ctx)
        {
            OnEarlyUpdate(deltaTime, ctx);
        }

        void IFrameDataRecorderModule.PreUpdate(ulong deltaTime, RecorderContext ctx)
        {
            OnPreUpdate(deltaTime, ctx);
        }

        void IFrameDataRecorderModule.Update(ulong deltaTime, RecorderContext ctx)
        {
            OnUpdate(deltaTime, ctx);
        }

        void IFrameDataRecorderModule.PreLateUpdate(ulong deltaTime, RecorderContext ctx)
        {
            OnPreLateUpdate(deltaTime, ctx);
        }

        void IFrameDataRecorderModule.PostLateUpdate(ulong deltaTime, RecorderContext ctx)
        {
            OnPostLateUpdate(deltaTime, ctx);
        }

        protected virtual void OnAwake(RecorderContext ctx)
        {
        }
        
        protected virtual void OnCreate(RecorderContext ctx)
        {
        }
        
        protected virtual void OnDestroy(RecorderContext ctx)
        {
        }
        
        protected virtual void OnStartRecording(RecorderContext ctx)
        {
        }
        
        protected virtual void OnStopRecording(RecorderContext ctx)
        {
        }

        protected virtual void OnEarlyUpdate(ulong deltaTime, RecorderContext ctx)
        {
        }

        protected virtual void OnPreUpdate(ulong deltaTime, RecorderContext ctx)
        {
        }

        protected virtual void OnUpdate(ulong deltaTime, RecorderContext ctx)
        {
        }

        protected virtual void OnPreLateUpdate(ulong deltaTime, RecorderContext ctx)
        {
        }

        protected virtual void OnPostLateUpdate(ulong deltaTime, RecorderContext ctx)
        {
        }
    }
}