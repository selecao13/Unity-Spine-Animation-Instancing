using System;
using System.Collections.Generic;
using UnityEngine;

namespace Spine.Instancing
{
    /// <summary>
    /// 物理烘焙 + 循环衔接参数。循环动画的物理状态在回绕处硬切到首帧，
    /// 只有耗散型约束才存在稳定周期解，因此需要「自适应预热 + 末尾平滑闭合」。
    /// </summary>
    [Serializable]
    public class PhysicsBakeSettings
    {
        /// <summary>是否对循环动画做末尾平滑闭合（把最后一帧的物理偏移过渡回首帧）。每次烘焙都会执行。</summary>
        public bool enableLoopClosure = true;
        /// <summary>最少预热循环数。</summary>
        public int minWarmupLoops = 2;
        /// <summary>最多预热循环数；超过后不再等待收敛，交给末尾闭合处理。</summary>
        public int maxWarmupLoops = 24;
        /// <summary>收敛判据：相邻两轮预热在相位 0 处任意骨骼世界坐标的最大变化。</summary>
        public float convergenceEpsilon = 0.01f;
        /// <summary>末尾闭合窗口长度（秒）。</summary>
        public float seamBlendSeconds = 0.15f;
        /// <summary>闭合修正量超过该值（世界单位）时打印告警。</summary>
        public float maxCorrectionDistance = 2f;
        /// <summary>打印每个动画的预热/闭合诊断日志。</summary>
        public bool logDiagnostics = true;
    }

    /// <summary>
    /// 可选的按动画覆盖的物理烘焙设置。不创建时使用 PhysicsBakeSettings 默认值。
    /// </summary>
    [CreateAssetMenu(menuName = "Spine/Instancing Physics Bake Settings", fileName = "InstancingPhysicsBakeSettings")]
    public class SkeletonInstancingPhysicsBakeSettings : ScriptableObject
    {
        [Serializable]
        public class Override
        {
            public string animationName;
            public PhysicsBakeSettings settings = new PhysicsBakeSettings();
        }

        public PhysicsBakeSettings defaults = new PhysicsBakeSettings();
        public List<Override> overrides = new List<Override>();

        public PhysicsBakeSettings For(string animationName)
        {
            if (overrides != null)
            {
                for (int i = 0; i < overrides.Count; i++)
                {
                    if (overrides[i] != null && overrides[i].settings != null && overrides[i].animationName == animationName)
                        return overrides[i].settings;
                }
            }
            return defaults ?? (defaults = new PhysicsBakeSettings());
        }
    }
}
