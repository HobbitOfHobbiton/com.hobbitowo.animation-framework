using System;
using UnityEngine;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>A weight per <see cref="HumanoidRegion"/> — the coarse layer of a <see cref="WeightedAvatarMask"/>.</summary>
    [Serializable]
    public struct HumanoidRegionWeights
    {
        [Range(0, 1)] public float Spine;
        [Range(0, 1)] public float Chest;
        [Range(0, 1)] public float UpperChest;
        [Range(0, 1)] public float Neck;
        [Range(0, 1)] public float Head;
        [Range(0, 1)] public float LeftArm;
        [Range(0, 1)] public float RightArm;
        [Range(0, 1)] public float LeftFingers;
        [Range(0, 1)] public float RightFingers;
        [Range(0, 1)] public float LeftLeg;
        [Range(0, 1)] public float RightLeg;

        /// <summary>The central chain from hips to head, in order — what a gradient runs along.</summary>
        public static readonly HumanoidRegion[] Chain =
        {
            HumanoidRegion.Spine, HumanoidRegion.Chest, HumanoidRegion.UpperChest, HumanoidRegion.Neck, HumanoidRegion.Head,
        };

        public float this[HumanoidRegion region]
        {
            get => region switch
            {
                HumanoidRegion.Spine => Spine,
                HumanoidRegion.Chest => Chest,
                HumanoidRegion.UpperChest => UpperChest,
                HumanoidRegion.Neck => Neck,
                HumanoidRegion.Head => Head,
                HumanoidRegion.LeftArm => LeftArm,
                HumanoidRegion.RightArm => RightArm,
                HumanoidRegion.LeftFingers => LeftFingers,
                HumanoidRegion.RightFingers => RightFingers,
                HumanoidRegion.LeftLeg => LeftLeg,
                HumanoidRegion.RightLeg => RightLeg,
                _ => throw new ArgumentOutOfRangeException(nameof(region)),
            };
            set
            {
                value = Mathf.Clamp01(value);
                switch (region)
                {
                    case HumanoidRegion.Spine: Spine = value; break;
                    case HumanoidRegion.Chest: Chest = value; break;
                    case HumanoidRegion.UpperChest: UpperChest = value; break;
                    case HumanoidRegion.Neck: Neck = value; break;
                    case HumanoidRegion.Head: Head = value; break;
                    case HumanoidRegion.LeftArm: LeftArm = value; break;
                    case HumanoidRegion.RightArm: RightArm = value; break;
                    case HumanoidRegion.LeftFingers: LeftFingers = value; break;
                    case HumanoidRegion.RightFingers: RightFingers = value; break;
                    case HumanoidRegion.LeftLeg: LeftLeg = value; break;
                    case HumanoidRegion.RightLeg: RightLeg = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(region));
                }
            }
        }

        public static HumanoidRegionWeights All(float weight)
        {
            var weights = new HumanoidRegionWeights();
            for (int i = 0; i < HumanoidRegions.Count; i++)
                weights[(HumanoidRegion)i] = weight;
            return weights;
        }

        /// <summary>Linear ramp along <see cref="Chain"/> between two of its regions (inclusive); the rest is untouched.</summary>
        public void SetChainGradient(HumanoidRegion from, HumanoidRegion to, float fromWeight, float toWeight)
        {
            int a = Array.IndexOf(Chain, from), b = Array.IndexOf(Chain, to);
            if (a < 0 || b < 0)
                throw new ArgumentException("Both ends must be on the spine-to-head chain.");
            if (a == b)
            {
                this[from] = toWeight;
                return;
            }

            int step = b > a ? 1 : -1;
            for (int i = a; i != b + step; i += step)
                this[Chain[i]] = Mathf.Lerp(fromWeight, toWeight, (float)(i - a) / (b - a));
        }

        /// <summary>Copies one side's arm, finger and leg weights onto the other side.</summary>
        public void Mirror(bool leftToRight)
        {
            if (leftToRight)
            {
                RightArm = LeftArm;
                RightFingers = LeftFingers;
                RightLeg = LeftLeg;
            }
            else
            {
                LeftArm = RightArm;
                LeftFingers = RightFingers;
                LeftLeg = RightLeg;
            }
        }
    }
}
