using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.ContentSizeFitter
{
    [Preserve]
    public class ContentSizeFitterRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.ContentSizeFitter,
        ContentSizeFitterRecorderModule.State, ContentSizeFitterCreate, ContentSizeFitterDestroy, ContentSizeFitterUpdate,
        Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.UI.ContentSizeFitter.FitMode HorizontalFit;
            public UnityEngine.UI.ContentSizeFitter.FitMode VerticalFit;
        }

        protected override ContentSizeFitterCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ContentSizeFitterDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ContentSizeFitterUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(UnityEngine.UI.ContentSizeFitter fitter) => new()
        {
            Enabled = fitter.enabled,
            HorizontalFit = fitter.horizontalFit,
            VerticalFit = fitter.verticalFit
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.HorizontalFit, c.HorizontalFit))
                sample.Get().HorizontalFit = c.HorizontalFit.ToPayload();
            if (StateDiff.Take(full, ref r.VerticalFit, c.VerticalFit))
                sample.Get().VerticalFit = c.VerticalFit.ToPayload();
        }
    }
}
