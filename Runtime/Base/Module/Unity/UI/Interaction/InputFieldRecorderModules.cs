using System.Collections.Generic;
using PLUME.Base.Module.Unity.UI.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Interaction
{
    /// <summary>
    /// Shared recording of an input field's text, focus, caret and selection, plus an <see cref="InputFieldEndEdit"/>
    /// event each time editing ends (submit or focus loss).
    /// </summary>
    public abstract class InputFieldRecorderModuleBase<TC> : PolledUIComponentRecorderModule<TC,
        InputFieldRecorderModuleBase<TC>.State, InputFieldCreate, InputFieldDestroy, InputFieldUpdate,
        InputFieldEndEdit>
        where TC : Component
    {
        public struct State
        {
            public string Text;
            public bool IsFocused;
            public int CaretPosition;
            public int SelectionAnchorPosition;
            public Color CaretColor;
            public Color SelectionColor;
            public int CaretWidth;
            public float CaretBlinkRate;
            public UnityEngine.UI.Graphic TextComponent;
        }

        private readonly Dictionary<IComponentSafeRef<TC>, UnityAction<string>> _listeners = new();

        protected abstract string GetText(TC inputField);

        protected abstract bool IsFocused(TC inputField);

        protected abstract UnityEvent<string> GetOnEndEdit(TC inputField);

        /// <summary>Reads the caret and selection of the field into <paramref name="state"/>.</summary>
        protected abstract void ReadCaret(TC inputField, ref State state);

        protected override InputFieldCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override InputFieldDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override InputFieldUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(TC inputField)
        {
            var state = new State
            {
                Text = GetText(inputField),
                IsFocused = IsFocused(inputField)
            };
            ReadCaret(inputField, ref state);
            return state;
        }

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (UIDiff.Changed(has, p.Text, c.Text))
                sample.Get().Text = c.Text ?? "";
            if (UIDiff.Changed(has, p.IsFocused, c.IsFocused))
                sample.Get().IsFocused = c.IsFocused;
            if (UIDiff.Changed(has, p.CaretPosition, c.CaretPosition))
                sample.Get().CaretPosition = c.CaretPosition;
            if (UIDiff.Changed(has, p.SelectionAnchorPosition, c.SelectionAnchorPosition))
                sample.Get().SelectionAnchorPosition = c.SelectionAnchorPosition;
            if (UIDiff.Changed(has, p.CaretColor, c.CaretColor))
                sample.Get().CaretColor = c.CaretColor.ToPayload();
            if (UIDiff.Changed(has, p.SelectionColor, c.SelectionColor))
                sample.Get().SelectionColor = c.SelectionColor.ToPayload();
            if (UIDiff.Changed(has, p.CaretWidth, c.CaretWidth))
                sample.Get().CaretWidth = c.CaretWidth;
            if (UIDiff.Changed(has, p.CaretBlinkRate, c.CaretBlinkRate))
                sample.Get().CaretBlinkRate = c.CaretBlinkRate;
            if (UIDiff.Changed(has, p.TextComponent, c.TextComponent))
                sample.Get().TextComponent = GetComponentIdentifierPayload(c.TextComponent);
        }

        protected override void OnStartRecordingObject(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            var inputField = objSafeRef.Component;

            if (inputField == null || _listeners.ContainsKey(objSafeRef))
                return;

            void OnEndEdit(string text)
            {
                if (ctx.IsRecordingWith(this))
                    AddEventSample(new InputFieldEndEdit
                    {
                        Component = GetComponentIdentifierPayload(objSafeRef),
                        Text = text ?? ""
                    });
            }

            UnityAction<string> listener = OnEndEdit;
            GetOnEndEdit(inputField).AddListener(listener);
            _listeners[objSafeRef] = listener;
        }

        protected override void OnStopRecordingObject(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnStopRecordingObject(objSafeRef, ctx);

            if (!_listeners.Remove(objSafeRef, out var listener))
                return;

            var inputField = objSafeRef.Component;

            if (inputField != null)
                GetOnEndEdit(inputField).RemoveListener(listener);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            foreach (var (objSafeRef, listener) in _listeners)
            {
                var inputField = objSafeRef.Component;

                if (inputField != null)
                    GetOnEndEdit(inputField).RemoveListener(listener);
            }

            _listeners.Clear();
            base.OnStopRecording(ctx);
        }
    }

    [Preserve]
    public class InputFieldRecorderModule : InputFieldRecorderModuleBase<UnityEngine.UI.InputField>
    {
        protected override string GetText(UnityEngine.UI.InputField inputField) => inputField.text;

        protected override bool IsFocused(UnityEngine.UI.InputField inputField) => inputField.isFocused;

        protected override UnityEvent<string> GetOnEndEdit(UnityEngine.UI.InputField inputField) =>
            inputField.onEndEdit;

        // Positions in the string.
        protected override void ReadCaret(UnityEngine.UI.InputField inputField, ref State state)
        {
            var text = inputField.textComponent;
            state.CaretPosition = inputField.selectionFocusPosition;
            state.SelectionAnchorPosition = inputField.selectionAnchorPosition;
            state.CaretColor = inputField.customCaretColor || text == null ? inputField.caretColor : text.color;
            state.SelectionColor = inputField.selectionColor;
            state.CaretWidth = inputField.caretWidth;
            state.CaretBlinkRate = inputField.caretBlinkRate;
            state.TextComponent = text;
        }
    }

#if TMP_ENABLED
    [Preserve]
    public class TMPInputFieldRecorderModule : InputFieldRecorderModuleBase<TMPro.TMP_InputField>
    {
        protected override string GetText(TMPro.TMP_InputField inputField) => inputField.text;

        protected override bool IsFocused(TMPro.TMP_InputField inputField) => inputField.isFocused;

        protected override UnityEvent<string> GetOnEndEdit(TMPro.TMP_InputField inputField) =>
            inputField.onEndEdit;

        // Positions in the string: the ones TMP draws the caret and selection from (its character positions set
        // through the API are only applied to them when the caret is redrawn).
        protected override void ReadCaret(TMPro.TMP_InputField inputField, ref State state)
        {
            var text = inputField.textComponent;
            state.CaretPosition = inputField.selectionStringFocusPosition;
            state.SelectionAnchorPosition = inputField.selectionStringAnchorPosition;
            state.CaretColor = inputField.customCaretColor || text == null ? inputField.caretColor : text.color;
            state.SelectionColor = inputField.selectionColor;
            state.CaretWidth = inputField.caretWidth;
            state.CaretBlinkRate = inputField.caretBlinkRate;
            state.TextComponent = text;
        }
    }
#endif
}
