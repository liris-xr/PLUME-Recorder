using System;

namespace PLUME.Core.Recorder.Module
{
    public abstract class RecorderModule : IRecorderModule
    {
        // Identifies the failure of a handler given to Subscribe, which is reported once per recording.
        private protected const string EventHandlerFailure = "EventHandler";

        private RecorderContext _ctx;

        // The handlers of Subscribe, unsubscribed when the module is destroyed.
        private Action _unsubscribe;

        void IRecorderModule.Create(RecorderContext ctx)
        {
            _ctx = ctx;
            OnCreate(ctx);
        }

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
        /// the modules of every previous play would otherwise still be called. The handler only runs while the module
        /// records (see <see cref="RecorderContext.IsRecordingWith"/>). If it throws, the module keeps recording: an
        /// object module stops recording the object the event is about, else the event is skipped (see
        /// <see cref="OnHandlerFailed"/>). The event's later handlers still run, whereas an event stops calling its
        /// handlers at the first exception.
        /// </summary>
        /// <param name="add">Subscribes the handler, e.g. <c>h => ObjectHooks.OnBeforeDestroyed += h.Invoke</c>.
        /// </param>
        /// <param name="remove">Unsubscribes it, e.g. <c>h => ObjectHooks.OnBeforeDestroyed -= h.Invoke</c>.</param>
        /// <param name="handler">Called with the event's arguments.</param>
        /// <param name="whileNotRecording">Also runs the handler while the module does not record (not recording, or
        /// disabled), for what it must track before a recording starts.</param>
        protected void Subscribe(Action<Action> add, Action<Action> remove, Action handler,
            bool whileNotRecording = false) =>
            SubscribeUntilDestroyed(add, remove, () =>
            {
                if (!ShouldHandle(whileNotRecording))
                    return;
                try { handler(); }
                catch (Exception e) { OnHandlerFailed(e, _ctx); }
            });

        /// <inheritdoc cref="Subscribe(Action{Action}, Action{Action}, Action, bool)"/>
        protected void Subscribe<T1>(Action<Action<T1>> add, Action<Action<T1>> remove, Action<T1> handler,
            bool whileNotRecording = false) =>
            SubscribeUntilDestroyed(add, remove, arg1 =>
            {
                if (!ShouldHandle(whileNotRecording))
                    return;
                try { handler(arg1); }
                catch (Exception e) { OnHandlerFailed(e, _ctx, arg1); }
            });

        /// <inheritdoc cref="Subscribe(Action{Action}, Action{Action}, Action, bool)"/>
        protected void Subscribe<T1, T2>(Action<Action<T1, T2>> add, Action<Action<T1, T2>> remove,
            Action<T1, T2> handler, bool whileNotRecording = false) =>
            SubscribeUntilDestroyed(add, remove, (arg1, arg2) =>
            {
                if (!ShouldHandle(whileNotRecording))
                    return;
                try { handler(arg1, arg2); }
                catch (Exception e) { OnHandlerFailed(e, _ctx, arg1, arg2); }
            });

        /// <inheritdoc cref="Subscribe(Action{Action}, Action{Action}, Action, bool)"/>
        protected void Subscribe<T1, T2, T3>(Action<Action<T1, T2, T3>> add, Action<Action<T1, T2, T3>> remove,
            Action<T1, T2, T3> handler, bool whileNotRecording = false) =>
            SubscribeUntilDestroyed(add, remove, (arg1, arg2, arg3) =>
            {
                if (!ShouldHandle(whileNotRecording))
                    return;
                try { handler(arg1, arg2, arg3); }
                catch (Exception e) { OnHandlerFailed(e, _ctx, arg1, arg2, arg3); }
            });

        /// <inheritdoc cref="Subscribe(Action{Action}, Action{Action}, Action, bool)"/>
        protected void Subscribe<T1, T2, T3, T4, T5>(Action<Action<T1, T2, T3, T4, T5>> add,
            Action<Action<T1, T2, T3, T4, T5>> remove, Action<T1, T2, T3, T4, T5> handler,
            bool whileNotRecording = false) =>
            SubscribeUntilDestroyed(add, remove, (arg1, arg2, arg3, arg4, arg5) =>
            {
                if (!ShouldHandle(whileNotRecording))
                    return;
                try { handler(arg1, arg2, arg3, arg4, arg5); }
                catch (Exception e) { OnHandlerFailed(e, _ctx, arg1, arg2, arg3, arg4, arg5); }
            });

        private void SubscribeUntilDestroyed<THandler>(Action<THandler> add, Action<THandler> remove,
            THandler handler)
        {
            add(handler);
            _unsubscribe += () => remove(handler);
        }

        private bool ShouldHandle(bool whileNotRecording) => whileNotRecording || _ctx.IsRecordingWith(this);

        /// <summary>
        /// Handles a handler given to <see cref="Subscribe"/> that threw: the failure is reported once per recording and
        /// the event is skipped. An event is about one object or setting: disabling the module would also stop
        /// recording all the others.
        /// </summary>
        /// <param name="args">The event's arguments, e.g. the object it is about.</param>
        private protected virtual void OnHandlerFailed(Exception exception, RecorderContext ctx, params object[] args)
        {
            var moduleName = GetType().Name;
            ErrorReporter.Report($"{moduleName}.{EventHandlerFailure}",
                $"{moduleName} failed to handle an event. That event is skipped, the module keeps recording.", exception);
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