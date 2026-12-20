using System;
using System.Collections.Generic;
using Hobbitowo.Inspector;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// When an attack wrapper can hit: spans of its progress, one per swing (a combo clip with two swings has two), each of
    /// which may hit the same target again. Only data: whoever plays the attack reads it (<c>MeleeWeaponController</c>).
    /// </summary>
    [Serializable]
    public class HitWindowsModule : AnimationWrapperModule
    {
        [SerializeField, MinMaxSlider(0f, 1f), Tooltip("Progress (0..1) the weapon hits in, one window per swing: every window may hit the same target again. Keep them apart. None = the attack never hits.")]
        private MinMaxFloat[] _windows = { new(0.2f, 0.5f) };

        public IReadOnlyList<MinMaxFloat> Windows => _windows ?? Array.Empty<MinMaxFloat>();

        /// <summary>
        /// The first of <paramref name="windows"/> open at any moment between <paramref name="fromProgress"/> and
        /// <paramref name="toProgress"/> (so a long frame can't jump over a short window); -1 = none.
        /// </summary>
        public static int IndexBetween(IReadOnlyList<MinMaxFloat> windows, float fromProgress, float toProgress)
        {
            for (int i = 0; i < windows.Count; i++)
            {
                if (windows[i].min <= toProgress && windows[i].max > fromProgress) return i;
            }
            return -1;
        }
    }
}
