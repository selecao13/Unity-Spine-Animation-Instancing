using System;
using System.Collections.Generic;
using UnityEngine;

namespace Spine.Instancing
{
    /// <summary>
    /// Physics baking and loop seam settings. The physics state of looping animations is hard-cut to
    /// the first frame on wrap-around, and only dissipative constraints have a stable periodic solution,
    /// so "adaptive warm-up + smooth end-of-loop closure" is required.
    /// </summary>
    [Serializable]
    public class PhysicsBakeSettings
    {
        /// <summary>Whether to smoothly close the end of looping animations (blend the last frame's physics offset back to the first frame). Runs on every bake.</summary>
        public bool enableLoopClosure = true;
        /// <summary>Minimum number of warm-up loops.</summary>
        public int minWarmupLoops = 2;
        /// <summary>Maximum number of warm-up loops; after that convergence is no longer awaited and end-of-loop closure takes over.</summary>
        public int maxWarmupLoops = 24;
        /// <summary>Convergence criterion: the maximum change of any bone's world position at phase 0 between two consecutive warm-up loops.</summary>
        public float convergenceEpsilon = 0.01f;
        /// <summary>Length of the end-of-loop closure window (seconds).</summary>
        public float seamBlendSeconds = 0.15f;
        /// <summary>Log a warning when the closure correction exceeds this value (world units).</summary>
        public float maxCorrectionDistance = 2f;
        /// <summary>Log warm-up/closure diagnostics for each animation.</summary>
        public bool logDiagnostics = true;
    }

    /// <summary>
    /// Optional per-animation override for physics bake settings. When not created, the PhysicsBakeSettings defaults are used.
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
