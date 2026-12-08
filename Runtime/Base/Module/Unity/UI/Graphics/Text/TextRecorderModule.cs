using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Graphics.Text
{
    /// <summary>
    /// Polled every frame: Unity's UI package sets texts itself (input fields, dropdown captions) where no hook runs.
    /// </summary>
    [Preserve]
    public class TextRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.Text, TextRecorderModule.State,
        TextCreate, TextDestroy, TextUpdate, Empty>
    {
        public struct State
        {
            public string Text;
            public Font Font;
            public UnityEngine.FontStyle FontStyle;
            public int FontSize;
            public float LineSpacing;
            public bool SupportRichText;
            public UnityEngine.TextAnchor Alignment;
            public bool AlignByGeometry;
            public UnityEngine.HorizontalWrapMode HorizontalOverflow;
            public UnityEngine.VerticalWrapMode VerticalOverflow;
            public bool ResizeTextForBestFit;
            public int ResizeTextMinSize;
            public int ResizeTextMaxSize;
        }

        protected override TextCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override TextDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override TextUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.Text text) => new()
        {
            Text = text.text,
            Font = text.font,
            FontStyle = text.fontStyle,
            FontSize = text.fontSize,
            LineSpacing = text.lineSpacing,
            SupportRichText = text.supportRichText,
            Alignment = text.alignment,
            AlignByGeometry = text.alignByGeometry,
            HorizontalOverflow = text.horizontalOverflow,
            VerticalOverflow = text.verticalOverflow,
            ResizeTextForBestFit = text.resizeTextForBestFit,
            ResizeTextMinSize = text.resizeTextMinSize,
            ResizeTextMaxSize = text.resizeTextMaxSize
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Text, c.Text))
                sample.Get().Text = c.Text ?? "";
            if (StateDiff.Take(full, ref r.Font, c.Font))
                sample.Get().Font = ctx.GetAssetIdentifierPayload(c.Font);
            if (StateDiff.Take(full, ref r.FontStyle, c.FontStyle))
                sample.Get().FontStyle = c.FontStyle.ToPayload();
            if (StateDiff.Take(full, ref r.FontSize, c.FontSize))
                sample.Get().FontSize = c.FontSize;
            if (StateDiff.Take(full, ref r.LineSpacing, c.LineSpacing))
                sample.Get().LineSpacing = c.LineSpacing;
            if (StateDiff.Take(full, ref r.SupportRichText, c.SupportRichText))
                sample.Get().SupportRichText = c.SupportRichText;
            if (StateDiff.Take(full, ref r.Alignment, c.Alignment))
                sample.Get().Alignment = c.Alignment.ToPayload();
            if (StateDiff.Take(full, ref r.AlignByGeometry, c.AlignByGeometry))
                sample.Get().AlignByGeometry = c.AlignByGeometry;
            if (StateDiff.Take(full, ref r.HorizontalOverflow, c.HorizontalOverflow))
                sample.Get().HorizontalOverflow = c.HorizontalOverflow.ToPayload();
            if (StateDiff.Take(full, ref r.VerticalOverflow, c.VerticalOverflow))
                sample.Get().VerticalOverflow = c.VerticalOverflow.ToPayload();
            if (StateDiff.Take(full, ref r.ResizeTextForBestFit, c.ResizeTextForBestFit))
                sample.Get().ResizeTextForBestFit = c.ResizeTextForBestFit;
            if (StateDiff.Take(full, ref r.ResizeTextMinSize, c.ResizeTextMinSize))
                sample.Get().ResizeTextMinSize = c.ResizeTextMinSize;
            if (StateDiff.Take(full, ref r.ResizeTextMaxSize, c.ResizeTextMaxSize))
                sample.Get().ResizeTextMaxSize = c.ResizeTextMaxSize;
        }
    }

    [Preserve]
    public class TextGraphicRecorderModule : GraphicRecorderModule<UnityEngine.UI.Text>
    {
    }
}
