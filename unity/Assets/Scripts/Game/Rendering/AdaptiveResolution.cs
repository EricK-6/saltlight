using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Saltlight
{
    /// <summary>Drops the render scale under sustained load and wins it back when there is headroom.</summary>
    public sealed class AdaptiveResolution : IDisposable
    {
        const float SlowFrame = 0.026f, FastFrame = 0.0175f, Hitch = 0.1f, Smallest = 0.6f;

        UniversalRenderPipelineAsset pipeline;
        RenderPipelineAsset original;
        float baseScale = 1f, dynamicScale = 1f, slow, fast, since;

        public float BaseScale
        {
            set
            {
                baseScale = value;
                Push();
            }
        }

        /// <summary>Render with this copy of the pipeline until disposed.</summary>
        public void Attach(UniversalRenderPipelineAsset copy)
        {
            original = QualitySettings.renderPipeline;
            QualitySettings.renderPipeline = pipeline = copy;
        }

        public void Step(float frame)
        {
            if (frame >= Hitch) return;
            since += frame;
            slow = frame > SlowFrame ? slow + frame : Mathf.Max(0f, slow - frame * 0.5f);
            fast = frame < FastFrame ? fast + frame : 0f;
            if (slow > 2.5f && dynamicScale > Smallest && since > 3f) Change(-0.1f);
            else if (fast > 10f && dynamicScale < 1f && since > 20f) Change(0.1f);
        }

        void Change(float by)
        {
            dynamicScale = Mathf.Clamp(Mathf.Round((dynamicScale + by) * 10f) / 10f, Smallest, 1f);
            slow = fast = since = 0f;
            Push();
        }

        void Push()
        {
            if (pipeline != null) pipeline.renderScale = baseScale * dynamicScale;
        }

        public void Dispose()
        {
            if (pipeline == null) return;
            QualitySettings.renderPipeline = original;
            Object.Destroy(pipeline);
        }
    }
}
