using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Animations;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// Layer-mixer semantics on humanoid streams with a weight per muscle and layer. Layer 0 is the base, taken as is
    /// (not weighted, not masked). Every further connected layer with input weight w is folded on in order:
    /// <list type="bullet">
    /// <item>override: <c>pose = lerp(pose, layer, w × mask)</c> for muscles, hips, root motion, IK goals/hints and bound transforms;</item>
    /// <item>additive: <c>pose += delta × w × mask</c> for muscles only — the input is already the delta, because
    /// <see cref="WeightedLayerMixer"/> feeds additive layers through a Unity layer mixer with an empty base and the
    /// layer additive (an empty layer mixer is the all-zero muscle pose; measured in AdditiveStreamTests).</item>
    /// </list>
    /// The hips' weight is about the hips themselves, not the humanoid body frame (see <see cref="HoldHips"/>).
    /// Runs with <c>SetProcessInputs(false)</c>, so the output is exactly what is written here: animated float
    /// properties, look-at and unbound non-human transforms are not carried.
    /// </summary>
    [BurstCompile]
    public struct WeightedLayerMixerJob : IAnimationJob
    {
        public const int ConnectedFlag = 1;
        public const int AdditiveFlag = 2;

        /// <summary>Per layer: <see cref="ConnectedFlag"/> | <see cref="AdditiveFlag"/>.</summary>
        [ReadOnly] public NativeArray<int> LayerFlags;
        [ReadOnly] public NativeArray<MuscleHandle> Muscles;
        /// <summary>layer × muscle count + muscle.</summary>
        [ReadOnly] public NativeArray<float> MuscleWeights;
        [ReadOnly] public NativeArray<float> BodyWeights;
        public TransformStreamHandle Hips;
        [ReadOnly] public NativeArray<float> RootMotionWeights;
        /// <summary>Per layer, per <see cref="AvatarIKGoal"/>; the matching hint (knee/elbow) uses the same weight.</summary>
        [ReadOnly] public NativeArray<float4> GoalWeights;
        [ReadOnly] public NativeArray<TransformStreamHandle> Transforms;
        /// <summary>layer × transform count + transform.</summary>
        [ReadOnly] public NativeArray<float> TransformWeights;
        /// <summary>
        /// Per layer, 0..1: how much animation its source subtree actually carries (an empty or weight-0 mixer = 0),
        /// multiplied into the layer weight. Unity's layer mixer skips such layers natively; a job only sees an
        /// all-zero pose, which would override the body with the muscle zero pose.
        /// </summary>
        [ReadOnly] public NativeArray<float> LayerContent;

        /// <summary>Scratch, one value per muscle.</summary>
        public NativeArray<float> Pose;

        public void ProcessRootMotion(AnimationStream stream)
        {
            if (!TryGetLayer(stream, 0, out var input, out _, out _, out _))
                return;

            float3 velocity = input.velocity;
            float3 angularVelocity = input.angularVelocity;
            for (int layer = 1; layer < LayerFlags.Length; layer++)
            {
                if (!TryGetLayer(stream, layer, out input, out float w, out float c, out bool additive) || additive)
                    continue;
                float mask = RootMotionWeights[layer];
                velocity = FoldPremultiplied(velocity, input.velocity, w, c, mask);
                angularVelocity = FoldPremultiplied(angularVelocity, input.angularVelocity, w, c, mask);
            }
            stream.velocity = velocity;
            stream.angularVelocity = angularVelocity;
        }

        public void ProcessAnimation(AnimationStream stream)
        {
            if (!TryGetLayer(stream, 0, out var baseStream, out _, out _, out _))
                return;

            int muscleCount = Muscles.Length;
            int layerCount = LayerFlags.Length;
            var output = stream.AsHuman();
            var baseHuman = baseStream.AsHuman();

            // Muscles and hips: layer-outer, so each input stream is fetched once.
            for (int m = 0; m < muscleCount; m++)
                Pose[m] = baseHuman.GetMuscle(Muscles[m]);
            float3 bodyPosition = baseHuman.bodyLocalPosition;
            quaternion bodyRotation = baseHuman.bodyLocalRotation;

            for (int layer = 1; layer < layerCount; layer++)
            {
                if (!TryGetLayer(stream, layer, out var input, out float w, out float c, out bool additive))
                    continue;

                var human = input.AsHuman();
                int offset = layer * muscleCount;
                if (additive)
                {
                    // The delta already carries the content scale.
                    for (int m = 0; m < muscleCount; m++)
                        Pose[m] += human.GetMuscle(Muscles[m]) * w * MuscleWeights[offset + m];
                    continue;
                }

                for (int m = 0; m < muscleCount; m++)
                    Pose[m] = FoldPremultiplied(Pose[m], human.GetMuscle(Muscles[m]), w, c, MuscleWeights[offset + m]);

                float bodyMask = BodyWeights[layer];
                bodyPosition = FoldPremultiplied(bodyPosition, human.bodyLocalPosition, w, c, bodyMask);
                bodyRotation = math.slerp(bodyRotation, human.bodyLocalRotation, w * c * bodyMask);
            }

            for (int m = 0; m < muscleCount; m++)
                output.SetMuscle(Muscles[m], Pose[m]);
            output.bodyLocalPosition = bodyPosition;
            output.bodyLocalRotation = bodyRotation;
            HoldHips(stream, baseStream);

            // IK goals and hints: goal-outer, override layers only.
            for (int g = 0; g < 4; g++)
            {
                var goal = (AvatarIKGoal)g;
                var hint = (AvatarIKHint)g;
                float3 position = baseHuman.GetGoalLocalPosition(goal);
                quaternion rotation = baseHuman.GetGoalLocalRotation(goal);
                float positionWeight = baseHuman.GetGoalWeightPosition(goal);
                float rotationWeight = baseHuman.GetGoalWeightRotation(goal);
                float3 hintPosition = baseHuman.GetHintPosition(hint);
                float hintWeight = baseHuman.GetHintWeightPosition(hint);

                for (int layer = 1; layer < layerCount; layer++)
                {
                    if (!TryGetLayer(stream, layer, out var input, out float w, out float c, out bool additive) || additive)
                        continue;
                    float t = w * c * GoalWeights[layer][g];
                    if (t <= 0f)
                        continue;
                    var human = input.AsHuman();
                    position = math.lerp(position, human.GetGoalLocalPosition(goal), t);
                    rotation = math.slerp(rotation, human.GetGoalLocalRotation(goal), t);
                    positionWeight = math.lerp(positionWeight, human.GetGoalWeightPosition(goal), t);
                    rotationWeight = math.lerp(rotationWeight, human.GetGoalWeightRotation(goal), t);
                    hintPosition = math.lerp(hintPosition, human.GetHintPosition(hint), t);
                    hintWeight = math.lerp(hintWeight, human.GetHintWeightPosition(hint), t);
                }

                output.SetGoalLocalPosition(goal, position);
                output.SetGoalLocalRotation(goal, rotation);
                output.SetGoalWeightPosition(goal, positionWeight);
                output.SetGoalWeightRotation(goal, rotationWeight);
                output.SetHintPosition(hint, hintPosition);
                output.SetHintWeightPosition(hint, hintWeight);
            }

            // Bound non-human transforms: transform-outer, override layers only.
            int transformCount = Transforms.Length;
            for (int k = 0; k < transformCount; k++)
            {
                var handle = Transforms[k];
                handle.GetLocalTRS(baseStream, out var p, out var r, out var s);
                float3 position = p;
                quaternion rotation = r;
                float3 scale = s;

                for (int layer = 1; layer < layerCount; layer++)
                {
                    float t = TransformWeights[layer * transformCount + k];
                    if (t <= 0f || !TryGetLayer(stream, layer, out var input, out float w, out float c, out bool additive) || additive)
                        continue;
                    t *= w * c;
                    handle.GetLocalTRS(input, out var lp, out var lr, out var ls);
                    position = math.lerp(position, lp, t);
                    rotation = math.slerp(rotation, lr, t);
                    scale = math.lerp(scale, ls, t);
                }
                handle.SetLocalTRS(stream, position, rotation, scale, true);
            }
        }

        /// <summary>
        /// Puts the hips where the layers' body weights say. The humanoid body frame is an average over the whole body and the
        /// hips are solved from it and the torso muscles, so a layer bending the torso while the body frame stays (body
        /// weight 0) would tilt the pelvis, legs and all, the other way; Unity's layer mixer compensates for that too. For
        /// given muscles the hips are rigid in the body frame: blend that offset by the body weights, see where the blended
        /// muscles really put the hips, and move the body frame by the difference.
        /// </summary>
        private void HoldHips(AnimationStream stream, AnimationStream baseStream)
        {
            if (!Hips.IsValid(stream))
                return;

            // With nothing but whole-body layers the torso and the body frame come from the same place.
            bool needed = false;
            for (int layer = 1; layer < LayerFlags.Length && !needed; layer++)
                needed = TryGetLayer(stream, layer, out _, out _, out _, out bool additive) && (additive || BodyWeights[layer] < 1f);
            if (!needed)
                return;

            var offset = HipsInBody(baseStream);
            for (int layer = 1; layer < LayerFlags.Length; layer++)
            {
                if (BodyWeights[layer] <= 0f || !TryGetLayer(stream, layer, out var input, out float w, out float c, out bool additive) || additive)
                    continue;
                var layerOffset = HipsInBody(input);
                float t = w * c * BodyWeights[layer];
                offset.pos = math.lerp(offset.pos, layerOffset.pos, t);
                offset.rot = math.slerp(offset.rot, layerOffset.rot, t);
            }

            // body × actual = where the hips are, body × offset = where they belong.
            var actual = HipsInBody(stream);
            var human = stream.AsHuman();
            var body = new RigidTransform(human.bodyRotation, human.bodyPosition);
            body = math.mul(body, math.mul(offset, math.inverse(actual)));
            human.bodyPosition = body.pos;
            human.bodyRotation = math.normalize(body.rot);
        }

        private RigidTransform HipsInBody(AnimationStream stream)
        {
            var human = stream.AsHuman();
            Hips.GetGlobalTR(stream, out var position, out var rotation);
            return math.mul(math.inverse(new RigidTransform(human.bodyRotation, human.bodyPosition)), new RigidTransform(rotation, position));
        }

        /// <summary>Folds a premultiplied value on: <c>lerp(pose, value / content, w × content × mask)</c>.</summary>
        private static float FoldPremultiplied(float pose, float value, float w, float content, float mask)
            => pose * (1f - w * content * mask) + value * w * mask;

        private static float3 FoldPremultiplied(float3 pose, float3 value, float w, float content, float mask)
            => pose * (1f - w * content * mask) + value * (w * mask);

        /// <param name="weight">The layer's input weight.</param>
        /// <param name="content">How much animation the layer's subtree carries (<see cref="LayerContent"/>). Below 1,
        /// Unity's mixers hand over muscle values already scaled toward 0 by it (measured), so override folds divide it
        /// back out (<see cref="FoldPremultiplied(float,float,float,float,float)"/>) and additive deltas use it as is.</param>
        private bool TryGetLayer(AnimationStream stream, int layer, out AnimationStream input, out float weight,
            out float content, out bool additive)
        {
            input = default;
            weight = 0f;
            content = 0f;
            additive = false;
            if (!stream.isValid || layer >= stream.inputStreamCount)
                return false;

            int flags = LayerFlags[layer];
            if ((flags & ConnectedFlag) == 0)
                return false;

            weight = stream.GetInputWeight(layer);
            content = LayerContent[layer];
            if (layer > 0 && weight * content <= 0f)
                return false;

            input = stream.GetInputStream(layer);
            additive = (flags & AdditiveFlag) != 0;
            return input.isValid;
        }
    }
}
