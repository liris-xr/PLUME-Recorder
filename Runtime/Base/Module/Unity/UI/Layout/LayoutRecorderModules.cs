using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using Empty = Google.Protobuf.WellKnownTypes.Empty;
using static PLUME.Core.Utils.SampleUtils;

// Layout components are recorded for analysis only: the RectTransform module already records the sizes and positions
// they produce, so a player must not re-run them on top of the recorded RectTransforms.
namespace PLUME.Base.Module.Unity.UI.Layout
{
    /// <summary>Records <see cref="UnityEngine.UI.HorizontalLayoutGroup"/> and
    /// <see cref="UnityEngine.UI.VerticalLayoutGroup"/>.</summary>
    [Preserve]
    public class HorizontalOrVerticalLayoutGroupRecorderModule : PolledComponentRecorderModule<
        UnityEngine.UI.HorizontalOrVerticalLayoutGroup, HorizontalOrVerticalLayoutGroupRecorderModule.State,
        HorizontalOrVerticalLayoutGroupCreate, HorizontalOrVerticalLayoutGroupDestroy,
        HorizontalOrVerticalLayoutGroupUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public bool Vertical;
            public Vector4 Padding;
            public UnityEngine.TextAnchor ChildAlignment;
            public float Spacing;
            public bool ChildControlWidth;
            public bool ChildControlHeight;
            public bool ChildForceExpandWidth;
            public bool ChildForceExpandHeight;
            public bool ChildScaleWidth;
            public bool ChildScaleHeight;
            public bool ReverseArrangement;
        }

        protected override HorizontalOrVerticalLayoutGroupCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HorizontalOrVerticalLayoutGroupDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HorizontalOrVerticalLayoutGroupUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(UnityEngine.UI.HorizontalOrVerticalLayoutGroup group) => new()
        {
            Enabled = group.enabled,
            Vertical = group is UnityEngine.UI.VerticalLayoutGroup,
            Padding = StateDiff.ToVector4(group.padding),
            ChildAlignment = group.childAlignment,
            Spacing = group.spacing,
            ChildControlWidth = group.childControlWidth,
            ChildControlHeight = group.childControlHeight,
            ChildForceExpandWidth = group.childForceExpandWidth,
            ChildForceExpandHeight = group.childForceExpandHeight,
            ChildScaleWidth = group.childScaleWidth,
            ChildScaleHeight = group.childScaleHeight,
            ReverseArrangement = group.reverseArrangement
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Vertical, c.Vertical))
                sample.Get().Vertical = c.Vertical;
            if (StateDiff.Take(full, ref r.Padding, c.Padding))
                sample.Get().Padding = c.Padding.ToPayload();
            if (StateDiff.Take(full, ref r.ChildAlignment, c.ChildAlignment))
                sample.Get().ChildAlignment = c.ChildAlignment.ToPayload();
            if (StateDiff.Take(full, ref r.Spacing, c.Spacing))
                sample.Get().Spacing = c.Spacing;
            if (StateDiff.Take(full, ref r.ChildControlWidth, c.ChildControlWidth))
                sample.Get().ChildControlWidth = c.ChildControlWidth;
            if (StateDiff.Take(full, ref r.ChildControlHeight, c.ChildControlHeight))
                sample.Get().ChildControlHeight = c.ChildControlHeight;
            if (StateDiff.Take(full, ref r.ChildForceExpandWidth, c.ChildForceExpandWidth))
                sample.Get().ChildForceExpandWidth = c.ChildForceExpandWidth;
            if (StateDiff.Take(full, ref r.ChildForceExpandHeight, c.ChildForceExpandHeight))
                sample.Get().ChildForceExpandHeight = c.ChildForceExpandHeight;
            if (StateDiff.Take(full, ref r.ChildScaleWidth, c.ChildScaleWidth))
                sample.Get().ChildScaleWidth = c.ChildScaleWidth;
            if (StateDiff.Take(full, ref r.ChildScaleHeight, c.ChildScaleHeight))
                sample.Get().ChildScaleHeight = c.ChildScaleHeight;
            if (StateDiff.Take(full, ref r.ReverseArrangement, c.ReverseArrangement))
                sample.Get().ReverseArrangement = c.ReverseArrangement;
        }
    }

    [Preserve]
    public class GridLayoutGroupRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.GridLayoutGroup,
        GridLayoutGroupRecorderModule.State, GridLayoutGroupCreate, GridLayoutGroupDestroy, GridLayoutGroupUpdate,
        Empty>
    {
        public struct State
        {
            public bool Enabled;
            public Vector4 Padding;
            public UnityEngine.TextAnchor ChildAlignment;
            public Vector2 CellSize;
            public Vector2 Spacing;
            public int StartCorner;
            public int StartAxis;
            public int Constraint;
            public int ConstraintCount;
        }

        protected override GridLayoutGroupCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override GridLayoutGroupDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override GridLayoutGroupUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(UnityEngine.UI.GridLayoutGroup group) => new()
        {
            Enabled = group.enabled,
            Padding = StateDiff.ToVector4(group.padding),
            ChildAlignment = group.childAlignment,
            CellSize = group.cellSize,
            Spacing = group.spacing,
            StartCorner = (int)group.startCorner,
            StartAxis = (int)group.startAxis,
            Constraint = (int)group.constraint,
            ConstraintCount = group.constraintCount
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Padding, c.Padding))
                sample.Get().Padding = c.Padding.ToPayload();
            if (StateDiff.Take(full, ref r.ChildAlignment, c.ChildAlignment))
                sample.Get().ChildAlignment = c.ChildAlignment.ToPayload();
            if (StateDiff.Take(full, ref r.CellSize, c.CellSize))
                sample.Get().CellSize = c.CellSize.ToPayload();
            if (StateDiff.Take(full, ref r.Spacing, c.Spacing))
                sample.Get().Spacing = c.Spacing.ToPayload();
            if (StateDiff.Take(full, ref r.StartCorner, c.StartCorner))
                sample.Get().StartCorner = (GridCorner)c.StartCorner;
            if (StateDiff.Take(full, ref r.StartAxis, c.StartAxis))
                sample.Get().StartAxis = (GridAxis)c.StartAxis;
            if (StateDiff.Take(full, ref r.Constraint, c.Constraint))
                sample.Get().Constraint = (GridConstraint)c.Constraint;
            if (StateDiff.Take(full, ref r.ConstraintCount, c.ConstraintCount))
                sample.Get().ConstraintCount = c.ConstraintCount;
        }
    }

    [Preserve]
    public class LayoutElementRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.LayoutElement,
        LayoutElementRecorderModule.State, LayoutElementCreate, LayoutElementDestroy, LayoutElementUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public bool IgnoreLayout;
            public float MinWidth;
            public float MinHeight;
            public float PreferredWidth;
            public float PreferredHeight;
            public float FlexibleWidth;
            public float FlexibleHeight;
            public int LayoutPriority;
        }

        protected override LayoutElementCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override LayoutElementDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override LayoutElementUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.LayoutElement element) => new()
        {
            Enabled = element.enabled,
            IgnoreLayout = element.ignoreLayout,
            MinWidth = element.minWidth,
            MinHeight = element.minHeight,
            PreferredWidth = element.preferredWidth,
            PreferredHeight = element.preferredHeight,
            FlexibleWidth = element.flexibleWidth,
            FlexibleHeight = element.flexibleHeight,
            LayoutPriority = element.layoutPriority
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.IgnoreLayout, c.IgnoreLayout))
                sample.Get().IgnoreLayout = c.IgnoreLayout;
            if (StateDiff.Take(full, ref r.MinWidth, c.MinWidth))
                sample.Get().MinWidth = c.MinWidth;
            if (StateDiff.Take(full, ref r.MinHeight, c.MinHeight))
                sample.Get().MinHeight = c.MinHeight;
            if (StateDiff.Take(full, ref r.PreferredWidth, c.PreferredWidth))
                sample.Get().PreferredWidth = c.PreferredWidth;
            if (StateDiff.Take(full, ref r.PreferredHeight, c.PreferredHeight))
                sample.Get().PreferredHeight = c.PreferredHeight;
            if (StateDiff.Take(full, ref r.FlexibleWidth, c.FlexibleWidth))
                sample.Get().FlexibleWidth = c.FlexibleWidth;
            if (StateDiff.Take(full, ref r.FlexibleHeight, c.FlexibleHeight))
                sample.Get().FlexibleHeight = c.FlexibleHeight;
            if (StateDiff.Take(full, ref r.LayoutPriority, c.LayoutPriority))
                sample.Get().LayoutPriority = c.LayoutPriority;
        }
    }

    [Preserve]
    public class AspectRatioFitterRecorderModule : PolledComponentRecorderModule<
        UnityEngine.UI.AspectRatioFitter, AspectRatioFitterRecorderModule.State, AspectRatioFitterCreate,
        AspectRatioFitterDestroy, AspectRatioFitterUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public int AspectMode;
            public float AspectRatio;
        }

        protected override AspectRatioFitterCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override AspectRatioFitterDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override AspectRatioFitterUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(UnityEngine.UI.AspectRatioFitter fitter) => new()
        {
            Enabled = fitter.enabled,
            AspectMode = (int)fitter.aspectMode,
            AspectRatio = fitter.aspectRatio
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.AspectMode, c.AspectMode))
                sample.Get().AspectMode = (AspectMode)c.AspectMode;
            if (StateDiff.Take(full, ref r.AspectRatio, c.AspectRatio))
                sample.Get().AspectRatio = c.AspectRatio;
        }
    }
}
