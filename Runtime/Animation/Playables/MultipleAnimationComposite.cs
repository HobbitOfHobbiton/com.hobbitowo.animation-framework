using System.Collections;
using System.Collections.Generic;
using Hobbitowo.Inspector;
using UnityEngine;
using UnityEngine.Serialization;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>A set of wrappers played as one choice: in order (a combo) or at random (variations).</summary>
    [CreateAssetMenu(menuName = "Hobbitowo/Animation/MultipleAnimationComposite", fileName = "MultipleAnimationComposite")]
    public class MultipleAnimationComposite : ScriptableObject, IReadOnlyList<AnimationWrapper>
    {
        [SerializeField, ExposeInspector, FormerlySerializedAs("<AnimationWrappers>k__BackingField")]
        private List<AnimationWrapper> animations = new();

        public int Count => animations.Count;
        public AnimationWrapper this[int index] => animations[index];

        /// <summary>Any one of the wrappers; null when there are none.</summary>
        public AnimationWrapper Random() => animations.Count > 0 ? animations[UnityEngine.Random.Range(0, animations.Count)] : null;

        public IEnumerator<AnimationWrapper> GetEnumerator() => animations.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
