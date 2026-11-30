using Unity.Collections;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Renderer.TrailRenderer
{
    /// <summary>
    /// Records trail points: a trail depends on its past positions and ages, which a player cannot rebuild.
    /// </summary>
    [Preserve]
    public class TrailRendererPositionsRecorderModule : PositionsRecorderModule<UnityEngine.TrailRenderer>
    {
        private static readonly FixedString128Bytes TrailRendererPositionsTypeUrl =
            "fr.liris.plume/plume.sample.unity.TrailRendererPositionsUpdate";

        protected override FixedString128Bytes TypeUrl => TrailRendererPositionsTypeUrl;

        protected override int GetPositionCount(UnityEngine.TrailRenderer trailRenderer) => trailRenderer.positionCount;

        protected override void GetPositions(UnityEngine.TrailRenderer trailRenderer, NativeArray<Vector3> positions) =>
            trailRenderer.GetPositions(positions);
    }
}
