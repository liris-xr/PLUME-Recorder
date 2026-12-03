namespace PLUME.Core.Recorder.Module
{
    public abstract class RecorderModule : IRecorderModule
    {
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
    }
}