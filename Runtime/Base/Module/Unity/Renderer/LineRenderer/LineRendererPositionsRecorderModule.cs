using Unity.Collections;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Renderer.LineRenderer
{
    /// <summary>
    /// Records line renderer positions, decoupled from <see cref="PLUME.Sample.Unity.LineRendererUpdate"/>. Polling is
    /// required as lines such as XR Interaction Toolkit interactor rays are rewritten every frame.
    /// </summary>
    [Preserve]
    public class LineRendererPositionsRecorderModule : PositionsRecorderModule<UnityEngine.LineRenderer>
    {
        private static readonly FixedString128Bytes LineRendererPositionsTypeUrl =
            "fr.liris.plume/plume.sample.unity.LineRendererPositionsUpdate";

        protected override FixedString128Bytes TypeUrl => LineRendererPositionsTypeUrl;

        protected override int GetPositionCount(UnityEngine.LineRenderer lineRenderer) => lineRenderer.positionCount;

        protected override void GetPositions(UnityEngine.LineRenderer lineRenderer, NativeArray<Vector3> positions) =>
            lineRenderer.GetPositions(positions);
    }
}
