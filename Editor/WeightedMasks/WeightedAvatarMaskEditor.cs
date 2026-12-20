using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;

namespace Hobbitowo.WeightedMasks.Editor
{
    [CustomEditor(typeof(WeightedAvatarMask))]
    public class WeightedAvatarMaskEditor : UnityEditor.Editor
    {
        private readonly struct MuscleInfo
        {
            public readonly string Name;
            public readonly HumanoidRegion Region;
            public MuscleInfo(string name, HumanoidRegion region) { Name = name; Region = region; }
        }

        private static MuscleInfo[] s_muscles;
        private static readonly bool[] s_regionFoldouts = new bool[HumanoidRegions.Count];
        private static bool s_toolsFoldout = true;

        private static readonly HumanoidRegion[][] LimbRows =
        {
            new[] { HumanoidRegion.LeftArm, HumanoidRegion.RightArm },
            new[] { HumanoidRegion.LeftFingers, HumanoidRegion.RightFingers },
            new[] { HumanoidRegion.LeftLeg, HumanoidRegion.RightLeg },
        };

        private SerializedProperty _regions;
        private SerializedProperty _overrides;
        private SerializedProperty _transforms;

        // Tool state (not part of the asset).
        private HumanoidRegion _gradientFrom = HumanoidRegion.Spine;
        private HumanoidRegion _gradientTo = HumanoidRegion.UpperChest;
        private float _gradientFromWeight = 0.2f;
        private float _gradientToWeight = 1f;
        private AvatarMask _importMask;
        private bool _importTransforms;
        private AnimationClip _bindingClip;
        private Transform _rigRoot;

        private WeightedAvatarMask Mask => (WeightedAvatarMask)target;

        private void OnEnable()
        {
            _regions = serializedObject.FindProperty("_regions");
            _overrides = serializedObject.FindProperty("_muscleOverrides");
            _transforms = serializedObject.FindProperty("_transforms");
            s_muscles ??= CollectMuscles();
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= OnUndoRedo;

        private void OnUndoRedo()
        {
            if (Mask)
                Mask.MarkChanged();
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawTools();
            EditorGUILayout.Space();

            Header("Spine to Head");
            foreach (var region in HumanoidRegionWeights.Chain)
                DrawRegion(region);

            EditorGUILayout.Space();
            Header("Limbs");
            foreach (var row in LimbRows)
                foreach (var region in row)
                    DrawRegion(region);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Mirror Left → Right", EditorStyles.miniButtonLeft))
                    Mirror(true);
                if (GUILayout.Button("Mirror Right → Left", EditorStyles.miniButtonRight))
                    Mirror(false);
            }

            EditorGUILayout.Space();
            Header("Hips, Root Motion and IK Goals");
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_body"), new GUIContent("Hips"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_rootMotion"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_leftHandGoal"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_rightHandGoal"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_leftFootGoal"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_rightFootGoal"));

            EditorGUILayout.Space();
            DrawTransforms();

            serializedObject.ApplyModifiedProperties();
        }

        // ── Tools: presets, gradient, import ─────────────────────────────────

        private void DrawTools()
        {
            s_toolsFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(s_toolsFoldout, "Tools");
            if (s_toolsFoldout)
            {
                EditorGUILayout.LabelField("Preset", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    foreach (WeightedAvatarMask.Preset preset in System.Enum.GetValues(typeof(WeightedAvatarMask.Preset)))
                    {
                        if (GUILayout.Button(ObjectNames.NicifyVariableName(preset.ToString()), EditorStyles.miniButton))
                            Modify("Apply Mask Preset", m => m.ApplyPreset(preset));
                    }
                }

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Gradient along the spine", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    _gradientFrom = ChainPopup(_gradientFrom);
                    _gradientFromWeight = EditorGUILayout.Slider(_gradientFromWeight, 0f, 1f);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _gradientTo = ChainPopup(_gradientTo);
                    _gradientToWeight = EditorGUILayout.Slider(_gradientToWeight, 0f, 1f);
                }
                if (GUILayout.Button("Apply Gradient"))
                {
                    Modify("Apply Mask Gradient", m =>
                    {
                        var regions = m.Regions;
                        regions.SetChainGradient(_gradientFrom, _gradientTo, _gradientFromWeight, _gradientToWeight);
                        m.SetRegions(regions);
                    });
                }

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("Import from Avatar Mask (0/1)", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    _importMask = (AvatarMask)EditorGUILayout.ObjectField(_importMask, typeof(AvatarMask), false);
                    _importTransforms = GUILayout.Toggle(_importTransforms, new GUIContent("Transforms",
                        "Also replace the transform list. An Avatar Mask usually lists every bone, and every listed transform becomes Animator-driven."),
                        EditorStyles.miniButton, GUILayout.Width(80));
                    using (new EditorGUI.DisabledScope(!_importMask))
                    {
                        if (GUILayout.Button("Import", GUILayout.Width(60)))
                            Modify("Import Avatar Mask", m => m.ImportFrom(_importMask, _importTransforms));
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private static HumanoidRegion ChainPopup(HumanoidRegion value)
        {
            var chain = HumanoidRegionWeights.Chain;
            int index = Mathf.Max(0, System.Array.IndexOf(chain, value));
            index = EditorGUILayout.Popup(index, chain.Select(r => ObjectNames.NicifyVariableName(r.ToString())).ToArray(), GUILayout.Width(100));
            return chain[index];
        }

        // ── Regions and muscle overrides ─────────────────────────────────────

        private void DrawRegion(HumanoidRegion region)
        {
            var property = _regions.FindPropertyRelative(region.ToString());
            int overrides = CountOverrides(region);
            string label = ObjectNames.NicifyVariableName(region.ToString());

            using (new EditorGUILayout.HorizontalScope())
            {
                var foldoutLabel = overrides > 0 ? $"{label}  ({overrides} overridden)" : label;
                s_regionFoldouts[(int)region] = EditorGUILayout.Foldout(s_regionFoldouts[(int)region], foldoutLabel, true);
                EditorGUILayout.Slider(property, 0f, 1f, GUIContent.none, GUILayout.MinWidth(120));
            }

            if (!s_regionFoldouts[(int)region])
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var muscle in s_muscles)
                {
                    if (muscle.Region == region)
                        DrawMuscle(muscle, property.floatValue);
                }
            }
        }

        private void DrawMuscle(MuscleInfo muscle, float regionWeight)
        {
            int index = FindOverride(muscle.Name);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool overridden = index >= 0;
                bool wantOverride = EditorGUILayout.ToggleLeft(new GUIContent(muscle.Name, "Override this muscle's weight"), overridden, GUILayout.MinWidth(200));
                if (wantOverride != overridden)
                {
                    if (wantOverride)
                    {
                        index = _overrides.arraySize;
                        _overrides.InsertArrayElementAtIndex(index);
                        var element = _overrides.GetArrayElementAtIndex(index);
                        element.FindPropertyRelative("Muscle").stringValue = muscle.Name;
                        element.FindPropertyRelative("Weight").floatValue = regionWeight;
                    }
                    else
                    {
                        _overrides.DeleteArrayElementAtIndex(index);
                        index = -1;
                    }
                }

                if (index >= 0)
                {
                    var weight = _overrides.GetArrayElementAtIndex(index).FindPropertyRelative("Weight");
                    EditorGUILayout.Slider(weight, 0f, 1f, GUIContent.none);
                }
                else
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.Slider(regionWeight, 0f, 1f);
                }
            }
        }

        private int FindOverride(string muscleName)
        {
            for (int i = 0; i < _overrides.arraySize; i++)
                if (_overrides.GetArrayElementAtIndex(i).FindPropertyRelative("Muscle").stringValue == muscleName)
                    return i;
            return -1;
        }

        private int CountOverrides(HumanoidRegion region)
        {
            int count = 0;
            foreach (var muscle in s_muscles)
                if (muscle.Region == region && FindOverride(muscle.Name) >= 0)
                    count++;
            return count;
        }

        private void Mirror(bool leftToRight)
        {
            Modify(leftToRight ? "Mirror Mask Left to Right" : "Mirror Mask Right to Left", m =>
            {
                var regions = m.Regions;
                regions.Mirror(leftToRight);
                m.SetRegions(regions);

                string from = leftToRight ? "Left" : "Right", to = leftToRight ? "Right" : "Left";
                foreach (var entry in m.MuscleOverrides.ToList())
                {
                    if (entry.Muscle.StartsWith(from))
                        m.SetMuscleOverride(to + entry.Muscle.Substring(from.Length), entry.Weight);
                }
                foreach (var entry in m.MuscleOverrides.ToList())
                {
                    // Overrides only on the target side are dropped, so both sides end up identical.
                    if (entry.Muscle.StartsWith(to) && !m.TryGetOverride(from + entry.Muscle.Substring(to.Length), out _))
                        m.ClearMuscleOverride(entry.Muscle);
                }

                m.SetGoalWeight(leftToRight ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand,
                    m.GetGoalWeight(leftToRight ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand));
                m.SetGoalWeight(leftToRight ? AvatarIKGoal.RightFoot : AvatarIKGoal.LeftFoot,
                    m.GetGoalWeight(leftToRight ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot));
            });
        }

        // ── Transforms ───────────────────────────────────────────────────────

        private void DrawTransforms()
        {
            Header("Non-Human Transforms");
            EditorGUILayout.HelpBox(
                "Bones outside the humanoid avatar (twist, attach, props) the clips animate, by path relative to the Animator. " +
                "Every listed transform becomes Animator-driven, so leave out anything scripts move. Human bones are ignored.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                _bindingClip = (AnimationClip)EditorGUILayout.ObjectField(_bindingClip, typeof(AnimationClip), false);
                using (new EditorGUI.DisabledScope(!_bindingClip))
                {
                    if (GUILayout.Button(new GUIContent("Add Animated Bones", "Adds every transform this clip has curves for (on a humanoid clip: the non-human bones)."), GUILayout.Width(140)))
                        AddPaths("Add Animated Bones", AnimatedPaths(_bindingClip));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _rigRoot = (Transform)EditorGUILayout.ObjectField(new GUIContent("", "The Animator's transform the paths are relative to."), _rigRoot, typeof(Transform), true);
                var selected = _rigRoot ? Selection.transforms.Where(t => t != _rigRoot && t.IsChildOf(_rigRoot)).ToArray() : System.Array.Empty<Transform>();
                using (new EditorGUI.DisabledScope(selected.Length == 0))
                {
                    if (GUILayout.Button(new GUIContent($"Add Selected ({selected.Length})", "Adds the transforms selected in the Hierarchy, relative to the rig root."), GUILayout.Width(140)))
                        AddPaths("Add Selected Transforms", selected.Select(t => AnimationUtility.CalculateTransformPath(t, _rigRoot)));
                }
            }

            EditorGUILayout.PropertyField(_transforms, true);
        }

        private void AddPaths(string undoName, IEnumerable<string> paths)
        {
            var list = paths.Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
            Modify(undoName, m =>
            {
                foreach (string path in list)
                {
                    if (m.Transforms.All(t => t.Path != path))
                        m.SetTransformWeight(path, 1f);
                }
            });
        }

        private static IEnumerable<string> AnimatedPaths(AnimationClip clip)
            => AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path);

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>Runs an API edit on the asset with undo, then re-reads the serialized state.</summary>
        private void Modify(string undoName, System.Action<WeightedAvatarMask> edit)
        {
            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(Mask, undoName);
            edit(Mask);
            EditorUtility.SetDirty(Mask);
            serializedObject.Update();
        }

        private static void Header(string text) => EditorGUILayout.LabelField(text, EditorStyles.boldLabel);

        private static MuscleInfo[] CollectMuscles()
        {
            var handles = new MuscleHandle[MuscleHandle.muscleHandleCount];
            MuscleHandle.GetMuscleHandles(handles);
            return handles.Select(h => new MuscleInfo(h.name, HumanoidRegions.Of(h))).ToArray();
        }
    }
}
