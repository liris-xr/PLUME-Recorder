#if TMP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Graphics.Text
{
    /// <summary>
    /// Records the text of the UI and 3D TextMeshPro components, created by their own modules. Polled every frame:
    /// text set by scripts after creation (questionnaire labels, scores, timers...) is the common case, and TMP exposes
    /// no hookable setter for it from user code.
    /// </summary>
    [Preserve]
    public class TMPTextRecorderModule : PolledComponentRecorderModule<TMP_Text, TMPTextRecorderModule.State,
        Empty, Empty, TMPTextUpdate, Empty>
    {
        public struct State
        {
            public string Text;
            public Color Color;
            public TMP_FontAsset Font;
            public FontStyles FontStyle;
            public float FontSize;
            public bool AutoSize;
            public float FontSizeMin;
            public float FontSizeMax;
            public float CharacterSpacing;
            public float WordSpacing;
            public float LineSpacing;
            public float ParagraphSpacing;
            public TextAlignmentOptions Alignment;
            public bool WrappingEnabled;
            public TextOverflowModes Overflow;
            public TextureMappingOptions HorizontalMapping;
            public TextureMappingOptions VerticalMapping;
            public Vector4 Margin;
        }

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override TMPTextUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(TMP_Text text) => new()
        {
            Text = text.text,
            Color = text.color,
            Font = text.font,
            FontStyle = text.fontStyle,
            FontSize = text.fontSize,
            AutoSize = text.enableAutoSizing,
            FontSizeMin = text.fontSizeMin,
            FontSizeMax = text.fontSizeMax,
            CharacterSpacing = text.characterSpacing,
            WordSpacing = text.wordSpacing,
            LineSpacing = text.lineSpacing,
            ParagraphSpacing = text.paragraphSpacing,
            Alignment = text.alignment,
#pragma warning disable CS0618 // enableWordWrapping is obsolete in recent TMP versions but still reflects wrapping
            WrappingEnabled = text.enableWordWrapping,
#pragma warning restore CS0618
            Overflow = text.overflowMode,
            HorizontalMapping = text.horizontalMapping,
            VerticalMapping = text.verticalMapping,
            Margin = text.margin
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Text, c.Text))
                sample.Get().Text = c.Text ?? "";
            if (StateDiff.Take(full, ref r.Color, c.Color))
                sample.Get().Color = c.Color.ToPayload();
            if (StateDiff.Take(full, ref r.Font, c.Font))
                sample.Get().Font = ctx.GetAssetIdentifierPayload(c.Font);
            if (StateDiff.Take(full, ref r.FontStyle, c.FontStyle))
                sample.Get().FontStyle = (int)c.FontStyle;
            if (StateDiff.Take(full, ref r.FontSize, c.FontSize))
                sample.Get().FontSize = c.FontSize;
            if (StateDiff.Take(full, ref r.AutoSize, c.AutoSize))
                sample.Get().AutoSize = c.AutoSize;
            if (StateDiff.Take(full, ref r.FontSizeMin, c.FontSizeMin))
                sample.Get().FontSizeMin = c.FontSizeMin;
            if (StateDiff.Take(full, ref r.FontSizeMax, c.FontSizeMax))
                sample.Get().FontSizeMax = c.FontSizeMax;
            if (StateDiff.Take(full, ref r.CharacterSpacing, c.CharacterSpacing))
                sample.Get().CharacterSpacing = c.CharacterSpacing;
            if (StateDiff.Take(full, ref r.WordSpacing, c.WordSpacing))
                sample.Get().WordSpacing = c.WordSpacing;
            if (StateDiff.Take(full, ref r.LineSpacing, c.LineSpacing))
                sample.Get().LineSpacing = c.LineSpacing;
            if (StateDiff.Take(full, ref r.ParagraphSpacing, c.ParagraphSpacing))
                sample.Get().ParagraphSpacing = c.ParagraphSpacing;
            if (StateDiff.Take(full, ref r.Alignment, c.Alignment))
                sample.Get().Alignment = (int)c.Alignment;
            if (StateDiff.Take(full, ref r.WrappingEnabled, c.WrappingEnabled))
                sample.Get().WrappingEnabled = c.WrappingEnabled;
            if (StateDiff.Take(full, ref r.Overflow, c.Overflow))
                sample.Get().Overflow = (int)c.Overflow;
            if (StateDiff.Take(full, ref r.HorizontalMapping, c.HorizontalMapping))
                sample.Get().HorizontalMapping = (int)c.HorizontalMapping;
            if (StateDiff.Take(full, ref r.VerticalMapping, c.VerticalMapping))
                sample.Get().VerticalMapping = (int)c.VerticalMapping;
            if (StateDiff.Take(full, ref r.Margin, c.Margin))
                sample.Get().Margin = c.Margin.ToPayload();
        }
    }

    [Preserve]
    public class TMPTextLifecycleRecorderModule :
        ComponentLifecycleRecorderModule<TextMeshProUGUI, TMPTextCreate, TMPTextDestroy>
    {
        protected override TMPTextCreate CreateCreateSample(ComponentIdentifier id, TextMeshProUGUI component) =>
            new() { Component = id };

        protected override TMPTextDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };
    }

    [Preserve]
    public class TextMeshProRecorderModule : PolledComponentRecorderModule<TextMeshPro,
        TextMeshProRecorderModule.State, TextMeshProCreate, TextMeshProDestroy, TextMeshProUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
        }

        protected override TextMeshProCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override TextMeshProDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override TextMeshProUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(TextMeshPro text) => new() { Enabled = text.enabled };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
        }
    }

    [Preserve]
    public class TMPTextGraphicRecorderModule : GraphicRecorderModule<TextMeshProUGUI>
    {
        // The TMP material getter instantiates a material on first access; the shared material is the asset.
        protected override Material GetRecordedMaterial(TextMeshProUGUI graphic) => graphic.fontSharedMaterial;
    }
}
#endif
